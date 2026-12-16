using System.Net.Http.Json;
using System.Text.Json;
using ApiService.Infrastructure.ExceptionHandlers;
using Kernel.Auth;
using Kernel.CQRS;
using Kernel.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RecruitmentModule.Domain;
using RecruitmentModule.Domain.Entity;
using RecruitmentModule.Features.ApplicationFeatures.EvaluateApplication;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Entra;
using Tests.ApiService.Infrastructure.Auth;
using Tests.RecruitmentModule.Features.JobPostFeatures;
using Tests.RecruitmentModule.Infrastructure;
using Tests.RecruitmentModule.Infrastructure.Entra;
using Tests.Shared;

namespace Tests.RecruitmentModule.Features.ApplicationFeatures.EvaluateApplication;

/// <summary>
/// <c>POST /applications/{id}/evaluations</c> as the token decides: every staff role evaluates the candidates of its own
/// posts and an administrator any — <c>404</c> for a candidate the caller does not reach, <c>400</c> for a mark outside
/// 1 to 5, a mark that is not a whole number, an unknown recommendation or an empty comment, <c>409</c> for a second
/// evaluation of the same candidate by the same staff member. The evaluation is recorded
/// with the token's name and role.
/// </summary>
public class EvaluateApplicationEndpointTests
{
    private static readonly Guid Me = Guid.Parse(StaffTokens.ObjectId);

    private static async Task<(WebApplication App, Application Application, string ConnectionString)> StartHostAsync(
        JobPost post, CancellationToken ct, string status = ApplicationStatuses.Screening)
    {
        string connectionString = TestDb.NewDatabase();

        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.AddTestStaffAuthentication();
        builder.Services.AddValidation();
        builder.Services.AddProblemDetails();
        builder.Services.AddExceptionHandler<AppExceptionHandler>();
        builder.Services.AddDbContext<RecruitmentDbContext>(o => o.UseNpgsql(connectionString));
        builder.Services.AddCqrsHandlers(typeof(EvaluateApplicationHandler).Assembly);
        builder.Services.AddCqrsDecorators();
        builder.Services.AddSingleton<IStaffDirectory>(new FakeStaffDirectory());

        WebApplication app = builder.Build();
        app.UseExceptionHandler();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGroup("").MapEndpoints(typeof(EvaluateApplicationHandler).Assembly);
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync(ct);

        using IServiceScope scope = app.Services.CreateScope();
        RecruitmentDbContext db = scope.ServiceProvider.GetRequiredService<RecruitmentDbContext>();
        await JobPostSeed.AddAsync(db, ct, post);
        Application application = ApplicationSeed.Application(post);
        application.Status = status;
        db.Applications.Add(application);
        await db.SaveChangesAsync(ct);
        return (app, application, connectionString);
    }

    private static HttpClient As(WebApplication app, string role) =>
        StaffTokens.Client(app, StaffTokens.Token(StaffTokens.Claims(role)));

    private static object Body(object? rating = null, string? recommendation = null, string? comment = null) => new
    {
        rating = rating ?? 4,
        recommendation = recommendation ?? EvaluationRecommendations.Continue,
        comment = comment ?? "Silné technické znalosti, na pohovore pôsobil pripravene.",
    };

    [Theory]
    [InlineData(StaffRoles.Recruiter)]
    [InlineData(StaffRoles.HiringManager)]
    [InlineData(StaffRoles.Admin)]
    public async Task Every_role_evaluates_a_candidate_of_its_own_post(string role)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        JobPost post = JobPostSeed.Post("Product Owner");
        post.RecruiterId = Me;
        post.HiringManagerId = Me;
        (WebApplication app, Application application, string connectionString) = await StartHostAsync(post, ct);
        await using WebApplication _app = app;
        using HttpClient client = As(app, role);

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            $"/applications/{application.Id}/evaluations",
            Body(5, EvaluationRecommendations.DoNotContinue, "Chýba prax s PLC."), ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        JsonElement body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct)).RootElement;
        Assert.Equal((5, EvaluationRecommendations.DoNotContinue, "Jana Nováková", role),
            (body.GetProperty("rating").GetInt32(), body.GetProperty("recommendation").GetString(),
                body.GetProperty("createdByName").GetString(), body.GetProperty("createdByRole").GetString()));
        await using RecruitmentDbContext read = TestDb.NewRecruitmentContextOn(connectionString);
        ApplicationEvaluation stored = await read.ApplicationEvaluations.SingleAsync(ct);
        Assert.Equal((application.Id, (short)5, "Chýba prax s PLC.", Me, role),
            (stored.ApplicationId, stored.Rating, stored.Comment, stored.CreatedBy, stored.CreatedByRole));
    }

    [Theory]
    [InlineData(StaffRoles.Recruiter)]
    [InlineData(StaffRoles.HiringManager)]
    public async Task A_recruiter_or_a_hiring_manager_does_not_reach_another_posts_candidate(string role)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        (WebApplication app, Application application, string connectionString) =
            await StartHostAsync(JobPostSeed.Post("Product Owner"), ct);
        await using WebApplication _app = app;
        using HttpClient client = As(app, role);

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            $"/applications/{application.Id}/evaluations", Body(), ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        await using RecruitmentDbContext read = TestDb.NewRecruitmentContextOn(connectionString);
        Assert.Empty(await read.ApplicationEvaluations.ToListAsync(ct));
    }

    [Fact]
    public async Task An_administrator_evaluates_a_candidate_on_any_post()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        (WebApplication app, Application application, _) =
            await StartHostAsync(JobPostSeed.Post("Product Owner"), ct, ApplicationStatuses.New);
        await using WebApplication _app = app;
        using HttpClient client = As(app, StaffRoles.Admin);

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            $"/applications/{application.Id}/evaluations", Body(), ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task A_new_candidate_is_404_for_the_hiring_manager()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        JobPost post = JobPostSeed.Post("Product Owner");
        post.HiringManagerId = Me;
        (WebApplication app, Application application, _) = await StartHostAsync(post, ct, ApplicationStatuses.New);
        await using WebApplication _app = app;
        using HttpClient client = As(app, StaffRoles.HiringManager);

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            $"/applications/{application.Id}/evaluations", Body(), ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    public static TheoryData<object, string> InvalidBodies => new()
    {
        { Body(rating: 0), "Rating" },
        { Body(rating: 6), "Rating" },
        { Body(recommendation: "možno"), "Recommendation" },
        { Body(recommendation: ""), "Recommendation" },
        { Body(comment: "   "), "Comment" },
        { Body(comment: new string('a', 2001)), "Comment" },
    };

    [Theory]
    [MemberData(nameof(InvalidBodies))]
    public async Task An_invalid_evaluation_is_400_on_its_field(object body, string field)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        (WebApplication app, Application application, string connectionString) =
            await StartHostAsync(JobPostSeed.Post("Product Owner"), ct);
        await using WebApplication _app = app;
        using HttpClient client = As(app, StaffRoles.Admin);

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            $"/applications/{application.Id}/evaluations", body, ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        JsonElement errors = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct)).RootElement.GetProperty("errors");
        Assert.Equal([field], errors.EnumerateObject().Select(e => e.Name));
        await using RecruitmentDbContext read = TestDb.NewRecruitmentContextOn(connectionString);
        Assert.Empty(await read.ApplicationEvaluations.ToListAsync(ct));
    }

    [Fact]
    public async Task A_mark_that_is_not_a_whole_number_is_400()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        (WebApplication app, Application application, _) =
            await StartHostAsync(JobPostSeed.Post("Product Owner"), ct);
        await using WebApplication _app = app;
        using HttpClient client = As(app, StaffRoles.Admin);

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            $"/applications/{application.Id}/evaluations", Body(rating: 3.5), ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_second_evaluation_by_the_same_staff_member_is_409()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        (WebApplication app, Application application, string connectionString) =
            await StartHostAsync(JobPostSeed.Post("Product Owner"), ct);
        await using WebApplication _app = app;
        using HttpClient client = As(app, StaffRoles.Admin);
        using HttpResponseMessage first = await client.PostAsJsonAsync(
            $"/applications/{application.Id}/evaluations", Body(rating: 3), ct);

        using HttpResponseMessage second = await client.PostAsJsonAsync(
            $"/applications/{application.Id}/evaluations", Body(rating: 5), ct);

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.Conflict), (first.StatusCode, second.StatusCode));
        await using RecruitmentDbContext read = TestDb.NewRecruitmentContextOn(connectionString);
        Assert.Equal((short)3, (await read.ApplicationEvaluations.SingleAsync(ct)).Rating);
    }

    [Fact]
    public async Task Without_a_token_it_is_401()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        (WebApplication app, Application application, _) =
            await StartHostAsync(JobPostSeed.Post("Product Owner"), ct);
        await using WebApplication _app = app;
        using HttpClient client = StaffTokens.Client(app);

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            $"/applications/{application.Id}/evaluations", Body(), ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
