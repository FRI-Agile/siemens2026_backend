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
using RecruitmentModule.Features.ApplicationFeatures.CorrectApplicationStatus;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Entra;
using Tests.ApiService.Infrastructure.Auth;
using Tests.RecruitmentModule.Features.JobPostFeatures;
using Tests.RecruitmentModule.Infrastructure;
using Tests.RecruitmentModule.Infrastructure.Entra;
using Tests.Shared;

namespace Tests.RecruitmentModule.Features.ApplicationFeatures.CorrectApplicationStatus;

/// <summary>
/// <c>PUT /applications/{id}/status/correction</c> as the token decides: an administrator corrects to any other state and
/// the correction is recorded with the token's name; the post's own recruiter and hiring manager are turned away with
/// <c>403</c> by the policy.
/// </summary>
public class CorrectApplicationStatusEndpointTests
{
    private static readonly Guid Me = Guid.Parse(StaffTokens.ObjectId);

    private static async Task<(WebApplication App, Application Application, string ConnectionString)> StartHostAsync(
        string status, CancellationToken ct)
    {
        string connectionString = TestDb.NewDatabase();

        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.AddTestStaffAuthentication();
        builder.Services.AddValidation();
        builder.Services.AddProblemDetails();
        builder.Services.AddExceptionHandler<AppExceptionHandler>();
        builder.Services.AddDbContext<RecruitmentDbContext>(o => o.UseNpgsql(connectionString));
        builder.Services.AddCqrsHandlers(typeof(CorrectApplicationStatusHandler).Assembly);
        builder.Services.AddCqrsDecorators();
        builder.Services.AddSingleton<IStaffDirectory>(new FakeStaffDirectory());

        WebApplication app = builder.Build();
        app.UseExceptionHandler();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGroup("").MapEndpoints(typeof(CorrectApplicationStatusHandler).Assembly);
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync(ct);

        using IServiceScope scope = app.Services.CreateScope();
        RecruitmentDbContext db = scope.ServiceProvider.GetRequiredService<RecruitmentDbContext>();
        // The caller is both the post's recruiter and its hiring manager, so only the role in the token decides.
        JobPost post = JobPostSeed.Post("Product Owner");
        post.RecruiterId = Me;
        post.HiringManagerId = Me;
        await JobPostSeed.AddAsync(db, ct, post);
        Application application = ApplicationSeed.Application(post);
        application.Status = status;
        db.Applications.Add(application);
        await db.SaveChangesAsync(ct);
        return (app, application, connectionString);
    }

    private static HttpClient As(WebApplication app, string role) =>
        StaffTokens.Client(app, StaffTokens.Token(StaffTokens.Claims(role)));

    [Fact]
    public async Task An_administrator_corrects_a_final_state_and_it_is_recorded()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        (WebApplication app, Application application, string connectionString) =
            await StartHostAsync(ApplicationStatuses.Rejected, ct);
        await using WebApplication _app = app;
        using HttpClient client = As(app, StaffRoles.Admin);

        using HttpResponseMessage response = await client.PutAsJsonAsync(
            $"/applications/{application.Id}/status/correction",
            new { status = ApplicationStatuses.Interview, version = 1 }, ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonElement body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct)).RootElement;
        Assert.Equal((ApplicationStatuses.Interview, 2, true),
            (body.GetProperty("status").GetString(), body.GetProperty("version").GetInt32(),
             body.GetProperty("change").GetProperty("isCorrection").GetBoolean()));
        await using RecruitmentDbContext read = TestDb.NewRecruitmentContextOn(connectionString);
        Assert.Equal(ApplicationStatuses.Interview, (await read.Applications.SingleAsync(ct)).Status);
        ApplicationStatusChange change = await read.ApplicationStatusHistory.SingleAsync(ct);
        Assert.Equal(
            (ApplicationStatuses.Rejected, ApplicationStatuses.Interview, Me, "Jana Nováková", StaffRoles.Admin, true),
            (change.FromStatus, change.ToStatus, change.CreatedBy, change.CreatedByName, change.CreatedByRole, change.IsCorrection));
    }

    [Theory]
    [InlineData(StaffRoles.Recruiter)]
    [InlineData(StaffRoles.HiringManager)]
    public async Task Anyone_but_an_administrator_is_403(string role)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        (WebApplication app, Application application, string connectionString) =
            await StartHostAsync(ApplicationStatuses.Interview, ct);
        await using WebApplication _app = app;
        using HttpClient client = As(app, role);

        using HttpResponseMessage response = await client.PutAsJsonAsync(
            $"/applications/{application.Id}/status/correction",
            new { status = ApplicationStatuses.Screening, version = 1 }, ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await using RecruitmentDbContext read = TestDb.NewRecruitmentContextOn(connectionString);
        Assert.Equal(ApplicationStatuses.Interview, (await read.Applications.SingleAsync(ct)).Status);
        Assert.Empty(await read.ApplicationStatusHistory.ToListAsync(ct));
    }

    [Fact]
    public async Task The_same_state_is_409()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        (WebApplication app, Application application, _) = await StartHostAsync(ApplicationStatuses.Offer, ct);
        await using WebApplication _app = app;
        using HttpClient client = As(app, StaffRoles.Admin);

        using HttpResponseMessage response = await client.PutAsJsonAsync(
            $"/applications/{application.Id}/status/correction",
            new { status = ApplicationStatuses.Offer, version = 1 }, ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task An_unknown_status_is_400()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        (WebApplication app, Application application, _) = await StartHostAsync(ApplicationStatuses.Offer, ct);
        await using WebApplication _app = app;
        using HttpClient client = As(app, StaffRoles.Admin);

        using HttpResponseMessage response = await client.PutAsJsonAsync(
            $"/applications/{application.Id}/status/correction", new { status = "zamestnaný", version = 1 }, ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task An_unknown_candidate_is_404()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        (WebApplication app, _, _) = await StartHostAsync(ApplicationStatuses.Offer, ct);
        await using WebApplication _app = app;
        using HttpClient client = As(app, StaffRoles.Admin);

        using HttpResponseMessage response = await client.PutAsJsonAsync(
            $"/applications/{Guid.NewGuid()}/status/correction",
            new { status = ApplicationStatuses.Screening, version = 1 }, ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Without_a_token_it_is_401()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        (WebApplication app, Application application, _) = await StartHostAsync(ApplicationStatuses.Offer, ct);
        await using WebApplication _app = app;
        using HttpClient client = StaffTokens.Client(app);

        using HttpResponseMessage response = await client.PutAsJsonAsync(
            $"/applications/{application.Id}/status/correction",
            new { status = ApplicationStatuses.Screening, version = 1 }, ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
