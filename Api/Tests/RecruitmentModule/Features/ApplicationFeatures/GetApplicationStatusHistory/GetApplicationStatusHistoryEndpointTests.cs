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
using RecruitmentModule.Features.ApplicationFeatures.GetApplicationStatusHistory;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Entra;
using Tests.ApiService.Infrastructure.Auth;
using Tests.RecruitmentModule.Features.JobPostFeatures;
using Tests.RecruitmentModule.Infrastructure;
using Tests.RecruitmentModule.Infrastructure.Entra;
using Tests.Shared;

namespace Tests.RecruitmentModule.Features.ApplicationFeatures.GetApplicationStatusHistory;

/// <summary>
/// <c>GET /applications/{id}/status-history</c> as the token decides: the post's hiring manager and an administrator
/// read it, a recruiter is <c>403</c> even on their own post, another manager <c>404</c>, a caller without a token
/// <c>401</c>. A move made through <c>PUT /applications/{id}/status</c> shows up in it.
/// </summary>
public class GetApplicationStatusHistoryEndpointTests
{
    private static readonly Guid Me = Guid.Parse(StaffTokens.ObjectId);

    private static async Task<(WebApplication App, Application Application)> StartHostAsync(JobPost post, CancellationToken ct)
    {
        string connectionString = TestDb.NewDatabase();

        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.AddTestStaffAuthentication();
        builder.Services.AddValidation();
        builder.Services.AddProblemDetails();
        builder.Services.AddExceptionHandler<AppExceptionHandler>();
        builder.Services.AddDbContext<RecruitmentDbContext>(o => o.UseNpgsql(connectionString));
        builder.Services.AddCqrsHandlers(typeof(GetApplicationStatusHistoryHandler).Assembly);
        builder.Services.AddCqrsDecorators();
        builder.Services.AddSingleton<IStaffDirectory>(new FakeStaffDirectory());

        WebApplication app = builder.Build();
        app.UseExceptionHandler();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGroup("").MapEndpoints(typeof(GetApplicationStatusHistoryHandler).Assembly);
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync(ct);

        using IServiceScope scope = app.Services.CreateScope();
        RecruitmentDbContext db = scope.ServiceProvider.GetRequiredService<RecruitmentDbContext>();
        await JobPostSeed.AddAsync(db, ct, post);
        Application application = ApplicationSeed.Application(post);
        application.Status = ApplicationStatuses.Screening;
        db.Applications.Add(application);
        await db.SaveChangesAsync(ct);
        return (app, application);
    }

    private static HttpClient As(WebApplication app, string role) =>
        StaffTokens.Client(app, StaffTokens.Token(StaffTokens.Claims(role)));

    public static TheoryData<string, bool, HttpStatusCode> Callers => new()
    {
        // role, whether the caller is the post's recruiter and hiring manager, the answer
        { StaffRoles.Admin, false, HttpStatusCode.OK },
        { StaffRoles.HiringManager, true, HttpStatusCode.OK },
        { StaffRoles.HiringManager, false, HttpStatusCode.NotFound },
        { StaffRoles.Recruiter, true, HttpStatusCode.OK },
        { StaffRoles.Recruiter, false, HttpStatusCode.NotFound },
    };

    [Theory]
    [MemberData(nameof(Callers))]
    public async Task The_token_decides_who_reads_the_history(string role, bool own, HttpStatusCode expected)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        JobPost post = JobPostSeed.Post("Product Owner");
        if (own)
            (post.RecruiterId, post.HiringManagerId) = (Me, Me);
        (WebApplication app, Application application) = await StartHostAsync(post, ct);
        await using WebApplication _app = app;
        using HttpClient client = As(app, role);

        using HttpResponseMessage response = await client.GetAsync($"/applications/{application.Id}/status-history", ct);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task A_move_shows_up_in_the_history()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        JobPost post = JobPostSeed.Post("Product Owner");
        post.HiringManagerId = Me;
        (WebApplication app, Application application) = await StartHostAsync(post, ct);
        await using WebApplication _app = app;
        using HttpClient client = As(app, StaffRoles.HiringManager);
        using HttpResponseMessage moved = await client.PutAsJsonAsync(
            $"/applications/{application.Id}/status", new { status = ApplicationStatuses.Interview, version = 1 }, ct);
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);

        using HttpResponseMessage response = await client.GetAsync($"/applications/{application.Id}/status-history", ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonElement body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct)).RootElement;
        Assert.Equal(ApplicationStatuses.Interview, body.GetProperty("status").GetString());
        JsonElement item = Assert.Single(body.GetProperty("items").EnumerateArray());
        Assert.Equal(
            (ApplicationStatuses.Screening, ApplicationStatuses.Interview, "Jana Nováková", StaffRoles.HiringManager, Me),
            (item.GetProperty("fromStatus").GetString(), item.GetProperty("toStatus").GetString(),
                item.GetProperty("changedByName").GetString(), item.GetProperty("changedByRole").GetString(),
                item.GetProperty("changedBy").GetGuid()));
        Assert.True(item.TryGetProperty("changedAt", out _));
    }

    [Fact]
    public async Task Without_a_token_it_is_401()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        (WebApplication app, Application application) = await StartHostAsync(JobPostSeed.Post("Product Owner"), ct);
        await using WebApplication _app = app;
        using HttpClient client = StaffTokens.Client(app);

        using HttpResponseMessage response = await client.GetAsync($"/applications/{application.Id}/status-history", ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
