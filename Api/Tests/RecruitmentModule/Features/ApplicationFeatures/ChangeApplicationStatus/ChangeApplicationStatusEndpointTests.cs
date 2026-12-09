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
using RecruitmentModule.Features.ApplicationFeatures.ChangeApplicationStatus;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Entra;
using Tests.ApiService.Infrastructure.Auth;
using Tests.RecruitmentModule.Features.JobPostFeatures;
using Tests.RecruitmentModule.Infrastructure;
using Tests.RecruitmentModule.Infrastructure.Entra;
using Tests.Shared;

namespace Tests.RecruitmentModule.Features.ApplicationFeatures.ChangeApplicationStatus;

/// <summary>
/// <c>PUT /applications/{id}/status</c> as the token decides: every staff role passes the policy, then the state machine
/// gives each its moves on the post — <c>403</c> for a move that is not the caller's, <c>404</c> for a candidate they do
/// not see, <c>409</c> for a move that does not exist or a stale version, <c>400</c> for an unknown status. The move is
/// recorded with the token's name.
/// </summary>
public class ChangeApplicationStatusEndpointTests
{
    private static readonly Guid Me = Guid.Parse(StaffTokens.ObjectId);

    private static async Task<(WebApplication App, Application Application, string ConnectionString)> StartHostAsync(
        JobPost post, string status, CancellationToken ct)
    {
        string connectionString = TestDb.NewDatabase();

        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.AddTestStaffAuthentication();
        builder.Services.AddValidation();
        builder.Services.AddProblemDetails();
        builder.Services.AddExceptionHandler<AppExceptionHandler>();
        builder.Services.AddDbContext<RecruitmentDbContext>(o => o.UseNpgsql(connectionString));
        builder.Services.AddCqrsHandlers(typeof(ChangeApplicationStatusHandler).Assembly);
        builder.Services.AddCqrsDecorators();
        builder.Services.AddSingleton<IStaffDirectory>(new FakeStaffDirectory());

        WebApplication app = builder.Build();
        app.UseExceptionHandler();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGroup("").MapEndpoints(typeof(ChangeApplicationStatusHandler).Assembly);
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

    public static TheoryData<string, string, string, HttpStatusCode> Moves => new()
    {
        // the caller's only role (the post names them its recruiter and its hiring manager), from, to, the answer
        { StaffRoles.Recruiter, ApplicationStatuses.New, ApplicationStatuses.Screening, HttpStatusCode.OK },
        { StaffRoles.Recruiter, ApplicationStatuses.New, ApplicationStatuses.Rejected, HttpStatusCode.OK },
        { StaffRoles.Recruiter, ApplicationStatuses.Screening, ApplicationStatuses.Interview, HttpStatusCode.Forbidden },
        { StaffRoles.Recruiter, ApplicationStatuses.Screening, ApplicationStatuses.Rejected, HttpStatusCode.Forbidden },
        { StaffRoles.HiringManager, ApplicationStatuses.New, ApplicationStatuses.Screening, HttpStatusCode.NotFound },
        { StaffRoles.HiringManager, ApplicationStatuses.Screening, ApplicationStatuses.Interview, HttpStatusCode.OK },
        { StaffRoles.HiringManager, ApplicationStatuses.Interview, ApplicationStatuses.Offer, HttpStatusCode.OK },
        { StaffRoles.HiringManager, ApplicationStatuses.Offer, ApplicationStatuses.Hired, HttpStatusCode.OK },
        { StaffRoles.HiringManager, ApplicationStatuses.Offer, ApplicationStatuses.Rejected, HttpStatusCode.OK },
        { StaffRoles.HiringManager, ApplicationStatuses.Screening, ApplicationStatuses.Offer, HttpStatusCode.Conflict },
        { StaffRoles.Admin, ApplicationStatuses.New, ApplicationStatuses.Screening, HttpStatusCode.OK },
        { StaffRoles.Admin, ApplicationStatuses.Screening, ApplicationStatuses.Interview, HttpStatusCode.OK },
        { StaffRoles.Admin, ApplicationStatuses.Rejected, ApplicationStatuses.Screening, HttpStatusCode.Conflict },
    };

    [Theory]
    [MemberData(nameof(Moves))]
    public async Task The_token_and_the_state_machine_decide_the_move(
        string role, string from, string to, HttpStatusCode expected)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        JobPost post = JobPostSeed.Post("Product Owner");
        post.RecruiterId = Me;
        post.HiringManagerId = Me;
        (WebApplication app, Application application, string connectionString) = await StartHostAsync(post, from, ct);
        await using WebApplication _app = app;
        using HttpClient client = As(app, role);

        using HttpResponseMessage response = await client.PutAsJsonAsync(
            $"/applications/{application.Id}/status", new { status = to, version = 1 }, ct);

        Assert.Equal(expected, response.StatusCode);
        await using RecruitmentDbContext read = TestDb.NewRecruitmentContextOn(connectionString);
        Application stored = await read.Applications.SingleAsync(ct);
        List<ApplicationStatusChange> history = await read.ApplicationStatusHistory.ToListAsync(ct);
        if (expected == HttpStatusCode.OK)
        {
            JsonElement body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct)).RootElement;
            Assert.Equal((to, 2), (body.GetProperty("status").GetString(), body.GetProperty("version").GetInt32()));
            Assert.Equal((to, (Guid?)Me), (stored.Status, stored.UpdatedBy));
            ApplicationStatusChange change = Assert.Single(history);
            Assert.Equal((from, to, Me, "Jana Nováková", role),
                (change.FromStatus, change.ToStatus, change.CreatedBy, change.CreatedByName, change.CreatedByRole));
        }
        else
        {
            Assert.Equal(from, stored.Status);
            Assert.Empty(history);
        }
    }

    [Fact]
    public async Task A_recruiter_does_not_reach_another_recruiters_candidate()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        (WebApplication app, Application application, _) =
            await StartHostAsync(JobPostSeed.Post("Product Owner"), ApplicationStatuses.New, ct);
        await using WebApplication _app = app;
        using HttpClient client = As(app, StaffRoles.Recruiter);

        using HttpResponseMessage response = await client.PutAsJsonAsync(
            $"/applications/{application.Id}/status", new { status = ApplicationStatuses.Screening, version = 1 }, ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task An_unknown_status_is_400()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        (WebApplication app, Application application, _) =
            await StartHostAsync(JobPostSeed.Post("Product Owner"), ApplicationStatuses.New, ct);
        await using WebApplication _app = app;
        using HttpClient client = As(app, StaffRoles.Admin);

        using HttpResponseMessage response = await client.PutAsJsonAsync(
            $"/applications/{application.Id}/status", new { status = "zamestnaný", version = 1 }, ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        JsonElement errors = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct)).RootElement.GetProperty("errors");
        Assert.Equal(["Status"], errors.EnumerateObject().Select(e => e.Name));
    }

    [Fact]
    public async Task A_stale_version_is_409()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        (WebApplication app, Application application, string connectionString) =
            await StartHostAsync(JobPostSeed.Post("Product Owner"), ApplicationStatuses.Screening, ct);
        await using WebApplication _app = app;
        using HttpClient client = As(app, StaffRoles.Admin);
        using HttpResponseMessage first = await client.PutAsJsonAsync(
            $"/applications/{application.Id}/status", new { status = ApplicationStatuses.Interview, version = 1 }, ct);

        using HttpResponseMessage second = await client.PutAsJsonAsync(
            $"/applications/{application.Id}/status", new { status = ApplicationStatuses.Rejected, version = 1 }, ct);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.Conflict), (first.StatusCode, second.StatusCode));
        await using RecruitmentDbContext read = TestDb.NewRecruitmentContextOn(connectionString);
        Assert.Equal(ApplicationStatuses.Interview, (await read.Applications.SingleAsync(ct)).Status);
        Assert.Single(await read.ApplicationStatusHistory.ToListAsync(ct));
    }

    [Fact]
    public async Task Without_a_token_it_is_401()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        (WebApplication app, Application application, _) =
            await StartHostAsync(JobPostSeed.Post("Product Owner"), ApplicationStatuses.New, ct);
        await using WebApplication _app = app;
        using HttpClient client = StaffTokens.Client(app);

        using HttpResponseMessage response = await client.PutAsJsonAsync(
            $"/applications/{application.Id}/status", new { status = ApplicationStatuses.Screening, version = 1 }, ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
