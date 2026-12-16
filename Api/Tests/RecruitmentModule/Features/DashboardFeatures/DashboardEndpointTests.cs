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
using RecruitmentModule.Features.DashboardFeatures.GetDashboardSummary;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Entra;
using Tests.ApiService.Infrastructure.Auth;
using Tests.RecruitmentModule.Features.JobPostFeatures;
using Tests.RecruitmentModule.Infrastructure.Entra;
using Tests.Shared;

namespace Tests.RecruitmentModule.Features.DashboardFeatures;

/// <summary>
/// <c>GET /dashboard/summary</c> and <c>GET /dashboard/job-posts</c> as the token decides: every staff role reads the
/// dashboard of the posts in its reach, an administrator of every post; the JSON carries the counts and status breakdown,
/// and a page of posts with their hires; a page out of range is <c>400</c>, no token <c>401</c>.
/// </summary>
public class DashboardEndpointTests
{
    private static readonly Guid Me = Guid.Parse(StaffTokens.ObjectId);

    /// <summary>A host with <paramref name="posts"/>, each with one hired candidate and one in an interview.</summary>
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
        builder.Services.AddCqrsHandlers(typeof(GetDashboardSummaryHandler).Assembly);
        builder.Services.AddCqrsDecorators();
        builder.Services.AddSingleton<IStaffDirectory>(new FakeStaffDirectory());

        WebApplication app = builder.Build();
        app.UseExceptionHandler();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGroup("").MapEndpoints(typeof(GetDashboardSummaryHandler).Assembly);
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync(ct);

        using IServiceScope scope = app.Services.CreateScope();
        RecruitmentDbContext db = scope.ServiceProvider.GetRequiredService<RecruitmentDbContext>();
        foreach (JobPost post in posts)
            await DashboardSeed.AddAsync(db, post, ct, ("Kováč", ApplicationStatuses.Hired), ("Hudák", ApplicationStatuses.Interview));
        return app;
    }

    private static JobPost Mine(string title)
    {
        JobPost post = JobPostSeed.Post(title);
        post.RecruiterId = Me;
        post.HiringManagerId = Me;
        return post;
    }

    private static HttpClient As(WebApplication app, string role) =>
        StaffTokens.Client(app, StaffTokens.Token(StaffTokens.Claims(role)));

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response, CancellationToken ct)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct)).RootElement;
    }

    [Theory]
    [InlineData(StaffRoles.Recruiter, 1)]
    [InlineData(StaffRoles.HiringManager, 1)]
    [InlineData(StaffRoles.Admin, 2)]
    public async Task Every_role_reads_the_summary_of_its_reach(string role, int openPosts)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using WebApplication app = await StartHostAsync(ct, Mine("Product Owner"), JobPostSeed.Post("Backend Developer"));
        using HttpClient client = As(app, role);

        using HttpResponseMessage response = await client.GetAsync("/dashboard/summary", ct);

        JsonElement body = await ReadAsync(response, ct);
        Assert.Equal((openPosts, openPosts * 2),
            (body.GetProperty("openJobPostCount").GetInt32(), body.GetProperty("candidateCount").GetInt32()));
        JsonElement interview = body.GetProperty("candidatesByStatus")[2];
        Assert.Equal((ApplicationStatuses.Interview, openPosts),
            (interview.GetProperty("status").GetString(), interview.GetProperty("count").GetInt32()));
    }

    [Theory]
    [InlineData(StaffRoles.Recruiter, 1)]
    [InlineData(StaffRoles.HiringManager, 1)]
    [InlineData(StaffRoles.Admin, 2)]
    public async Task Every_role_reads_the_open_posts_of_its_reach(string role, int openPosts)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        JobPost mine = Mine("Product Owner");
        await using WebApplication app = await StartHostAsync(ct, mine, JobPostSeed.Post("Backend Developer"));
        using HttpClient client = As(app, role);

        using HttpResponseMessage response = await client.GetAsync("/dashboard/job-posts", ct);

        JsonElement body = await ReadAsync(response, ct);
        Assert.Equal((openPosts, 0, 20),
            (body.GetProperty("total").GetInt32(), body.GetProperty("offset").GetInt32(), body.GetProperty("limit").GetInt32()));
        JsonElement post = body.GetProperty("items")[openPosts - 1]; // newest first: mine is the oldest
        Assert.Equal((mine.Id, "Product Owner", "Bratislava", EmploymentTypes.FullTime),
            (post.GetProperty("id").GetGuid(), post.GetProperty("title").GetString(), post.GetProperty("location").GetString(),
                post.GetProperty("employmentType").GetString()));
        Assert.Equal((1, 1, 0),
            (post.GetProperty("openPositions").GetInt32(), post.GetProperty("filledPositions").GetInt32(),
                post.GetProperty("remainingPositions").GetInt32()));
        JsonElement hire = Assert.Single(post.GetProperty("hires").EnumerateArray());
        Assert.Equal(("Ján", "Kováč"), (hire.GetProperty("firstName").GetString(), hire.GetProperty("lastName").GetString()));
    }

    [Fact]
    public async Task Pages_the_open_posts_by_offset_and_limit()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        JobPost oldest = Mine("Product Owner");
        await using WebApplication app = await StartHostAsync(ct, oldest, Mine("Backend Developer"));
        using HttpClient client = As(app, StaffRoles.Admin);

        using HttpResponseMessage response = await client.GetAsync("/dashboard/job-posts?offset=1&limit=1", ct);

        JsonElement body = await ReadAsync(response, ct);
        Assert.Equal((2, 1, 1),
            (body.GetProperty("total").GetInt32(), body.GetProperty("offset").GetInt32(), body.GetProperty("limit").GetInt32()));
        Assert.Equal(oldest.Id, Assert.Single(body.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
    }

    [Theory]
    [InlineData("limit=0")]
    [InlineData("limit=101")]
    [InlineData("offset=-1")]
    public async Task A_page_out_of_range_is_400(string page)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using WebApplication app = await StartHostAsync(ct, Mine("Product Owner"));
        using HttpClient client = As(app, StaffRoles.Admin);

        using HttpResponseMessage response = await client.GetAsync($"/dashboard/job-posts?{page}", ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("/dashboard/summary")]
    [InlineData("/dashboard/job-posts")]
    public async Task Without_a_token_is_401(string path)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using WebApplication app = await StartHostAsync(ct, Mine("Product Owner"));
        using HttpClient client = StaffTokens.Client(app);

        using HttpResponseMessage response = await client.GetAsync(path, ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
