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
using RecruitmentModule.Features.ApplicationFeatures.UpdateApplicationEvaluation;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Entra;
using Tests.ApiService.Infrastructure.Auth;
using Tests.RecruitmentModule.Features.JobPostFeatures;
using Tests.RecruitmentModule.Infrastructure;
using Tests.RecruitmentModule.Infrastructure.Entra;
using Tests.Shared;

namespace Tests.RecruitmentModule.Features.ApplicationFeatures.UpdateApplicationEvaluation;

/// <summary>
/// <c>PUT</c> and <c>DELETE /applications/{id}/evaluations/{evaluationId}</c> as the token decides: the author changes
/// or deletes their own evaluation (<c>200</c>, <c>204</c>); someone else's is <c>403</c> for every role, an
/// administrator included; a candidate out of reach <c>404</c>; a stale version <c>409</c>; an invalid body <c>400</c>.
/// </summary>
public class ApplicationEvaluationChangeEndpointTests
{
    private static readonly Guid Me = Guid.Parse(StaffTokens.ObjectId);

    private sealed record Host(
        WebApplication App, string ConnectionString, ApplicationEvaluation Mine, ApplicationEvaluation Theirs);

    /// <summary>A candidate on a post whose recruiter and hiring manager are the caller, evaluated by them and another.</summary>
    private static async Task<Host> StartHostAsync(CancellationToken ct, bool myPost = true)
    {
        string connectionString = TestDb.NewDatabase();

        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.AddTestStaffAuthentication();
        builder.Services.AddValidation();
        builder.Services.AddProblemDetails();
        builder.Services.AddExceptionHandler<AppExceptionHandler>();
        builder.Services.AddDbContext<RecruitmentDbContext>(o => o.UseNpgsql(connectionString));
        builder.Services.AddCqrsHandlers(typeof(UpdateApplicationEvaluationHandler).Assembly);
        builder.Services.AddCqrsDecorators();
        builder.Services.AddSingleton<IStaffDirectory>(new FakeStaffDirectory());

        WebApplication app = builder.Build();
        app.UseExceptionHandler();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGroup("").MapEndpoints(typeof(UpdateApplicationEvaluationHandler).Assembly);
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync(ct);

        using IServiceScope scope = app.Services.CreateScope();
        RecruitmentDbContext db = scope.ServiceProvider.GetRequiredService<RecruitmentDbContext>();
        JobPost post = JobPostSeed.Post("Product Owner");
        if (myPost)
        {
            post.RecruiterId = Me;
            post.HiringManagerId = Me;
        }
        await JobPostSeed.AddAsync(db, ct, post);
        Application application = ApplicationSeed.Application(post);
        application.Status = ApplicationStatuses.Interview;
        db.Applications.Add(application);
        ApplicationEvaluation mine = ApplicationSeed.Evaluation(application, 4, Me, StaffRoles.Recruiter, "Jana Nováková");
        ApplicationEvaluation theirs = ApplicationSeed.Evaluation(application, 5);
        db.ApplicationEvaluations.AddRange(mine, theirs);
        await db.SaveChangesAsync(ct);
        return new Host(app, connectionString, mine, theirs);
    }

    private static HttpClient As(WebApplication app, string role) =>
        StaffTokens.Client(app, StaffTokens.Token(StaffTokens.Claims(role)));

    private static string Url(ApplicationEvaluation e) => $"/applications/{e.ApplicationId}/evaluations/{e.Id}";

    private static object Body(short rating = 2, string comment = "Zmenil som názor.", short version = 1) => new
    {
        rating, recommendation = EvaluationRecommendations.DoNotContinue, comment, version,
    };

    private static async Task<List<ApplicationEvaluation>> StoredAsync(Host host, CancellationToken ct)
    {
        await using RecruitmentDbContext read = TestDb.NewRecruitmentContextOn(host.ConnectionString);
        return await read.ApplicationEvaluations.OrderBy(e => e.Id).ToListAsync(ct);
    }

    [Theory]
    [InlineData(StaffRoles.Recruiter)]
    [InlineData(StaffRoles.HiringManager)]
    [InlineData(StaffRoles.Admin)]
    public async Task The_author_changes_their_evaluation(string role)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        Host host = await StartHostAsync(ct);
        await using WebApplication _app = host.App;
        using HttpClient client = As(host.App, role);

        using HttpResponseMessage response = await client.PutAsJsonAsync(Url(host.Mine), Body(), ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonElement body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct)).RootElement;
        Assert.Equal((2, EvaluationRecommendations.DoNotContinue, "Zmenil som názor.", 2),
            (body.GetProperty("rating").GetInt32(), body.GetProperty("recommendation").GetString(),
                body.GetProperty("comment").GetString(), body.GetProperty("version").GetInt32()));
        ApplicationEvaluation stored = (await StoredAsync(host, ct)).Single(e => e.Id == host.Mine.Id);
        Assert.Equal(((short)2, (short)2), (stored.Rating, stored.Version));
    }

    [Theory]
    [InlineData(StaffRoles.Recruiter)]
    [InlineData(StaffRoles.HiringManager)]
    [InlineData(StaffRoles.Admin)]
    public async Task Nobody_changes_or_deletes_someone_elses_evaluation(string role)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        Host host = await StartHostAsync(ct);
        await using WebApplication _app = host.App;
        using HttpClient client = As(host.App, role);

        using HttpResponseMessage put = await client.PutAsJsonAsync(Url(host.Theirs), Body(), ct);
        using HttpResponseMessage delete = await client.DeleteAsync(Url(host.Theirs), ct);

        Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.Forbidden), (put.StatusCode, delete.StatusCode));
        ApplicationEvaluation stored = (await StoredAsync(host, ct)).Single(e => e.Id == host.Theirs.Id);
        Assert.Equal(((short)5, (short)1), (stored.Rating, stored.Version));
    }

    [Theory]
    [InlineData(StaffRoles.Recruiter)]
    [InlineData(StaffRoles.HiringManager)]
    [InlineData(StaffRoles.Admin)]
    public async Task The_author_deletes_their_evaluation(string role)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        Host host = await StartHostAsync(ct);
        await using WebApplication _app = host.App;
        using HttpClient client = As(host.App, role);

        using HttpResponseMessage response = await client.DeleteAsync(Url(host.Mine), ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal([host.Theirs.Id], (await StoredAsync(host, ct)).Select(e => e.Id));
    }

    [Theory]
    [InlineData(StaffRoles.Recruiter)]
    [InlineData(StaffRoles.HiringManager)]
    public async Task On_a_post_no_longer_theirs_the_author_gets_404(string role)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        Host host = await StartHostAsync(ct, myPost: false);
        await using WebApplication _app = host.App;
        using HttpClient client = As(host.App, role);

        using HttpResponseMessage put = await client.PutAsJsonAsync(Url(host.Mine), Body(), ct);
        using HttpResponseMessage delete = await client.DeleteAsync(Url(host.Mine), ct);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (put.StatusCode, delete.StatusCode));
        Assert.Equal(2, (await StoredAsync(host, ct)).Count);
    }

    [Fact]
    public async Task A_stale_version_is_409()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        Host host = await StartHostAsync(ct);
        await using WebApplication _app = host.App;
        using HttpClient client = As(host.App, StaffRoles.Recruiter);
        using HttpResponseMessage first = await client.PutAsJsonAsync(Url(host.Mine), Body(rating: 3), ct);

        using HttpResponseMessage second = await client.PutAsJsonAsync(Url(host.Mine), Body(rating: 1), ct);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.Conflict), (first.StatusCode, second.StatusCode));
        Assert.Equal((short)3, (await StoredAsync(host, ct)).Single(e => e.Id == host.Mine.Id).Rating);
    }

    [Theory]
    [InlineData(0, "Ok.", "Rating")]
    [InlineData(6, "Ok.", "Rating")]
    [InlineData(3, "  ", "Comment")]
    public async Task An_invalid_change_is_400_on_its_field(short rating, string comment, string field)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        Host host = await StartHostAsync(ct);
        await using WebApplication _app = host.App;
        using HttpClient client = As(host.App, StaffRoles.Recruiter);

        using HttpResponseMessage response = await client.PutAsJsonAsync(Url(host.Mine), Body(rating, comment), ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        JsonElement errors = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct)).RootElement.GetProperty("errors");
        Assert.Equal([field], errors.EnumerateObject().Select(e => e.Name));
    }

    [Fact]
    public async Task Without_a_token_it_is_401()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        Host host = await StartHostAsync(ct);
        await using WebApplication _app = host.App;
        using HttpClient client = StaffTokens.Client(host.App);

        using HttpResponseMessage put = await client.PutAsJsonAsync(Url(host.Mine), Body(), ct);
        using HttpResponseMessage delete = await client.DeleteAsync(Url(host.Mine), ct);

        Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized), (put.StatusCode, delete.StatusCode));
    }
}
