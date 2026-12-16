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
using RecruitmentModule.Features.ApplicationFeatures.GetApplicationEvaluations;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Entra;
using Tests.ApiService.Infrastructure.Auth;
using Tests.RecruitmentModule.Features.JobPostFeatures;
using Tests.RecruitmentModule.Infrastructure;
using Tests.RecruitmentModule.Infrastructure.Entra;
using Tests.Shared;

namespace Tests.RecruitmentModule.Features.ApplicationFeatures.GetApplicationEvaluations;

/// <summary>
/// <c>GET /applications/{id}/evaluations</c> as the token decides: every staff role reads the evaluations of the
/// candidates of its own posts and an administrator any, <c>404</c> otherwise; the JSON carries the average, the author's
/// name and role, the recommendation and the comment, and marks the caller's own.
/// </summary>
public class GetApplicationEvaluationsEndpointTests
{
    private static readonly Guid Me = Guid.Parse(StaffTokens.ObjectId);

    private static async Task<(WebApplication App, Application Application)> StartHostAsync(
        JobPost post, CancellationToken ct, params short[] ratings)
    {
        string connectionString = TestDb.NewDatabase();

        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.AddTestStaffAuthentication();
        builder.Services.AddValidation();
        builder.Services.AddProblemDetails();
        builder.Services.AddExceptionHandler<AppExceptionHandler>();
        builder.Services.AddDbContext<RecruitmentDbContext>(o => o.UseNpgsql(connectionString));
        builder.Services.AddCqrsHandlers(typeof(GetApplicationEvaluationsHandler).Assembly);
        builder.Services.AddCqrsDecorators();
        builder.Services.AddSingleton<IStaffDirectory>(new FakeStaffDirectory());

        WebApplication app = builder.Build();
        app.UseExceptionHandler();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGroup("").MapEndpoints(typeof(GetApplicationEvaluationsHandler).Assembly);
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync(ct);

        using IServiceScope scope = app.Services.CreateScope();
        RecruitmentDbContext db = scope.ServiceProvider.GetRequiredService<RecruitmentDbContext>();
        await JobPostSeed.AddAsync(db, ct, post);
        Application application = ApplicationSeed.Application(post);
        application.Status = ApplicationStatuses.Interview;
        db.Applications.Add(application);
        db.ApplicationEvaluations.AddRange(ratings.Select(r => ApplicationSeed.Evaluation(application, r)));
        await db.SaveChangesAsync(ct);
        return (app, application);
    }

    private static HttpClient As(WebApplication app, string role) =>
        StaffTokens.Client(app, StaffTokens.Token(StaffTokens.Claims(role)));

    [Theory]
    [InlineData(StaffRoles.Recruiter)]
    [InlineData(StaffRoles.HiringManager)]
    [InlineData(StaffRoles.Admin)]
    public async Task Every_role_reads_the_evaluations_of_its_own_posts_candidate(string role)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        JobPost post = JobPostSeed.Post("Product Owner");
        post.RecruiterId = Me;
        post.HiringManagerId = Me;
        (WebApplication app, Application application) = await StartHostAsync(post, ct, 4, 5);
        await using WebApplication _app = app;
        using HttpClient client = As(app, role);

        using HttpResponseMessage response = await client.GetAsync($"/applications/{application.Id}/evaluations", ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonElement body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct)).RootElement;
        Assert.Equal((4.5m, 2), (body.GetProperty("averageRating").GetDecimal(), body.GetProperty("count").GetInt32()));
        JsonElement first = body.GetProperty("items")[0];
        Assert.Equal(
            ("Peter Horváth", "HiringManager", EvaluationRecommendations.Continue, "Jasne vysvetlil svoje skúsenosti.", false),
            (first.GetProperty("createdByName").GetString(), first.GetProperty("createdByRole").GetString(),
                first.GetProperty("recommendation").GetString(), first.GetProperty("comment").GetString(),
                first.GetProperty("isMine").GetBoolean()));
        Assert.Equal((1, JsonValueKind.Null),
            (first.GetProperty("version").GetInt32(), first.GetProperty("updatedAt").ValueKind));
    }

    [Fact]
    public async Task A_candidate_without_evaluations_answers_an_empty_list_and_a_null_average()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        (WebApplication app, Application application) = await StartHostAsync(JobPostSeed.Post("Product Owner"), ct);
        await using WebApplication _app = app;
        using HttpClient client = As(app, StaffRoles.Admin);

        using HttpResponseMessage response = await client.GetAsync($"/applications/{application.Id}/evaluations", ct);

        JsonElement body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct)).RootElement;
        Assert.Equal((JsonValueKind.Null, 0, 0),
            (body.GetProperty("averageRating").ValueKind, body.GetProperty("count").GetInt32(),
                body.GetProperty("items").GetArrayLength()));
    }

    [Theory]
    [InlineData(StaffRoles.Recruiter)]
    [InlineData(StaffRoles.HiringManager)]
    public async Task Another_posts_candidate_is_404(string role)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        (WebApplication app, Application application) = await StartHostAsync(JobPostSeed.Post("Product Owner"), ct, 3);
        await using WebApplication _app = app;
        using HttpClient client = As(app, role);

        using HttpResponseMessage response = await client.GetAsync($"/applications/{application.Id}/evaluations", ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Without_a_token_it_is_401()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        (WebApplication app, Application application) = await StartHostAsync(JobPostSeed.Post("Product Owner"), ct);
        await using WebApplication _app = app;
        using HttpClient client = StaffTokens.Client(app);

        using HttpResponseMessage response = await client.GetAsync($"/applications/{application.Id}/evaluations", ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
