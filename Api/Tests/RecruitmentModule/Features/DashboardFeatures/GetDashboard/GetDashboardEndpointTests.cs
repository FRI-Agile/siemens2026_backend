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
using RecruitmentModule.Features.DashboardFeatures.GetDashboard;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Entra;
using Tests.ApiService.Infrastructure.Auth;
using Tests.RecruitmentModule.Features.JobPostFeatures;
using Tests.RecruitmentModule.Infrastructure;
using Tests.RecruitmentModule.Infrastructure.Entra;
using Tests.Shared;

namespace Tests.RecruitmentModule.Features.DashboardFeatures.GetDashboard;

/// <summary>
/// <c>GET /dashboard</c> as the token decides: every staff role reads the dashboard of the posts in its reach, an
/// administrator of every post; the JSON carries the counts, the status breakdown and each post's hires; <c>401</c>
/// without a token.
/// </summary>
public class GetDashboardEndpointTests
{
    private static readonly Guid Me = Guid.Parse(StaffTokens.ObjectId);

    private static async Task<WebApplication> StartHostAsync(CancellationToken ct, params JobPost[] posts)
    {
        string connectionString = TestDb.NewDatabase();

        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.AddTestStaffAuthentication();
        builder.Services.AddValidation();
        builder.Services.AddProblemDetails();
        builder.Services.AddExceptionHandler<AppExceptionHandler>();
        builder.Services.AddDbContext<RecruitmentDbContext>(o => o.UseNpgsql(connectionString));
        builder.Services.AddCqrsHandlers(typeof(GetDashboardHandler).Assembly);
        builder.Services.AddCqrsDecorators();
        builder.Services.AddSingleton<IStaffDirectory>(new FakeStaffDirectory());

        WebApplication app = builder.Build();
        app.UseExceptionHandler();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGroup("").MapEndpoints(typeof(GetDashboardHandler).Assembly);
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync(ct);

        using IServiceScope scope = app.Services.CreateScope();
        RecruitmentDbContext db = scope.ServiceProvider.GetRequiredService<RecruitmentDbContext>();
        await JobPostSeed.AddAsync(db, ct, posts);
        foreach (JobPost post in posts)
        {
            Application hired = ApplicationSeed.Application(post, "Andrej", "Kováč", $"{Guid.NewGuid():N}@example.com");
            hired.Status = ApplicationStatuses.Hired;
            Application interview = ApplicationSeed.Application(post, "Peter", "Hudák", $"{Guid.NewGuid():N}@example.com");
            interview.Status = ApplicationStatuses.Interview;
            db.Applications.AddRange(hired, interview);
        }
        await db.SaveChangesAsync(ct);
        return app;
    }

    private static JobPost Mine(string title)
    {
        JobPost post = JobPostSeed.Post(title);
        post.RecruiterId = Me;
        post.HiringManagerId = Me;
        return post;
    }

    [Theory]
    [InlineData(StaffRoles.Recruiter, 1)]
    [InlineData(StaffRoles.HiringManager, 1)]
    [InlineData(StaffRoles.Admin, 2)]
    public async Task Every_role_reads_the_dashboard_of_its_reach(string role, int openPosts)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        JobPost mine = Mine("Product Owner");
        await using WebApplication app = await StartHostAsync(ct, mine, JobPostSeed.Post("Backend Developer"));
        using HttpClient client = StaffTokens.Client(app, StaffTokens.Token(StaffTokens.Claims(role)));

        using HttpResponseMessage response = await client.GetAsync("/dashboard", ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonElement body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct)).RootElement;
        Assert.Equal((openPosts, openPosts * 2),
            (body.GetProperty("openJobPostCount").GetInt32(), body.GetProperty("candidateCount").GetInt32()));
        JsonElement interview = body.GetProperty("candidatesByStatus")[2];
        Assert.Equal((ApplicationStatuses.Interview, openPosts),
            (interview.GetProperty("status").GetString(), interview.GetProperty("count").GetInt32()));
        JsonElement post = body.GetProperty("openJobPosts")[openPosts - 1]; // newest first: mine is the oldest
        Assert.Equal((mine.Id, "Product Owner", "Bratislava", EmploymentTypes.FullTime),
            (post.GetProperty("id").GetGuid(), post.GetProperty("title").GetString(), post.GetProperty("location").GetString(),
                post.GetProperty("employmentType").GetString()));
        Assert.Equal((1, 1, 0),
            (post.GetProperty("openPositions").GetInt32(), post.GetProperty("filledPositions").GetInt32(),
                post.GetProperty("remainingPositions").GetInt32()));
        JsonElement hire = post.GetProperty("hires")[0];
        Assert.Equal(("Andrej", "Kováč"), (hire.GetProperty("firstName").GetString(), hire.GetProperty("lastName").GetString()));
    }

    [Fact]
    public async Task Without_a_token_is_401()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using WebApplication app = await StartHostAsync(ct, Mine("Product Owner"));
        using HttpClient client = StaffTokens.Client(app);

        using HttpResponseMessage response = await client.GetAsync("/dashboard", ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
