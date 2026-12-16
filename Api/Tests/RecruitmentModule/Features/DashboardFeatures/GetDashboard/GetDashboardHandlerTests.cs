using RecruitmentModule.Domain;
using RecruitmentModule.Domain.Entity;
using RecruitmentModule.Features.DashboardFeatures.GetDashboard;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Authorization;
using Tests.RecruitmentModule.Features.JobPostFeatures;
using Tests.RecruitmentModule.Infrastructure;
using Tests.Shared;

namespace Tests.RecruitmentModule.Features.DashboardFeatures.GetDashboard;

/// <summary>
/// The staff dashboard: only open (published) posts within the caller's reach and their candidates count, by status in
/// pipeline order; only candidates in <c>prijatý</c> fill a post's places, not <c>ponuka</c>; a hiring manager does not see
/// <c>nová žiadosť</c> on the posts they only manage.
/// </summary>
public class GetDashboardHandlerTests
{
    private static readonly string[] Pipeline =
    [
        ApplicationStatuses.New, ApplicationStatuses.Screening, ApplicationStatuses.Interview, ApplicationStatuses.Offer,
        ApplicationStatuses.Hired, ApplicationStatuses.Rejected,
    ];

    private static async Task<JobPost> SeedAsync(
        RecruitmentDbContext db, JobPost post, CancellationToken ct, params (string Last, string Status)[] candidates)
    {
        await JobPostSeed.AddAsync(db, ct, post);
        foreach ((string last, string status) in candidates)
        {
            Application application = ApplicationSeed.Application(post, "Ján", last, $"{Guid.NewGuid():N}@example.com");
            application.Status = status;
            db.Applications.Add(application);
        }
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        return post;
    }

    private static Task<GetDashboardResponse> DashboardAsync(RecruitmentDbContext db, JobPostAccess access, CancellationToken ct) =>
        new GetDashboardHandler(db).HandleAsync(new GetDashboardQuery { Access = access }, ct);

    private static Dictionary<string, int> Counts(GetDashboardResponse dashboard) =>
        dashboard.CandidatesByStatus.ToDictionary(s => s.Status, s => s.Count);

    [Fact]
    public async Task An_administrator_sees_every_open_post_and_only_their_candidates()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        JobPost owner = await SeedAsync(db, JobPostSeed.Post("Product Owner"), ct,
            ("Kováč", ApplicationStatuses.Hired), ("Hudák", ApplicationStatuses.Interview), ("Mikloš", ApplicationStatuses.New));
        JobPost backend = await SeedAsync(db, JobPostSeed.Post("Backend Developer", location: "Žilina"), ct,
            ("Čech", ApplicationStatuses.Screening), ("Dubec", ApplicationStatuses.Rejected));
        await SeedAsync(db, JobPostSeed.Post("Skladník", JobPostStatuses.Closed), ct, ("Sedlák", ApplicationStatuses.Interview));
        await SeedAsync(db, JobPostSeed.Post("Elektrikár", JobPostStatuses.Draft), ct);

        GetDashboardResponse dashboard = await DashboardAsync(db, JobPostSeed.AdminAccess, ct);

        Assert.Equal((2, 5), (dashboard.OpenJobPostCount, dashboard.CandidateCount));
        Assert.Equal([backend.Id, owner.Id], dashboard.OpenJobPosts.Select(p => p.Id)); // newest first
        Assert.Equal(Pipeline, dashboard.CandidatesByStatus.Select(s => s.Status));
        Assert.Equal([1, 1, 1, 0, 1, 1], dashboard.CandidatesByStatus.Select(s => s.Count));
        DashboardJobPost item = dashboard.OpenJobPosts[0];
        Assert.Equal(("Backend Developer", "Žilina", EmploymentTypes.FullTime), (item.Title, item.Location, item.EmploymentType));
    }

    [Fact]
    public async Task A_recruiter_sees_only_the_posts_assigned_to_them_with_new_applications()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        JobPost mine = await SeedAsync(db, JobPostSeed.Post("Product Owner"), ct,
            ("Mikloš", ApplicationStatuses.New), ("Hudák", ApplicationStatuses.Interview));
        await SeedAsync(db, JobPostSeed.Post("Backend Developer"), ct, ("Čech", ApplicationStatuses.Screening));

        GetDashboardResponse dashboard = await DashboardAsync(db, JobPostSeed.RecruiterOf(mine), ct);

        Assert.Equal((1, 2), (dashboard.OpenJobPostCount, dashboard.CandidateCount));
        Assert.Equal([mine.Id], dashboard.OpenJobPosts.Select(p => p.Id));
        Assert.Equal((1, 1), (Counts(dashboard)[ApplicationStatuses.New], Counts(dashboard)[ApplicationStatuses.Interview]));
    }

    [Fact]
    public async Task A_hiring_manager_sees_their_own_posts_without_new_applications()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        JobPost mine = await SeedAsync(db, JobPostSeed.Post("Product Owner"), ct,
            ("Mikloš", ApplicationStatuses.New), ("Hudák", ApplicationStatuses.Interview), ("Čech", ApplicationStatuses.Screening));
        await SeedAsync(db, JobPostSeed.Post("Backend Developer"), ct, ("Dubec", ApplicationStatuses.Screening));

        GetDashboardResponse dashboard = await DashboardAsync(db, JobPostSeed.ManagerOf(mine), ct);

        Assert.Equal((1, 2), (dashboard.OpenJobPostCount, dashboard.CandidateCount));
        Assert.Equal([mine.Id], dashboard.OpenJobPosts.Select(p => p.Id));
        Assert.Equal(0, Counts(dashboard)[ApplicationStatuses.New]);
    }

    [Fact]
    public async Task A_hiring_manager_who_also_recruits_the_post_sees_its_new_applications()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        JobPost post = JobPostSeed.Post("Product Owner");
        post.RecruiterId = post.HiringManagerId;
        await SeedAsync(db, post, ct, ("Mikloš", ApplicationStatuses.New));

        GetDashboardResponse dashboard = await DashboardAsync(
            db, new JobPostAccess(post.HiringManagerId, All: false, Assigned: true, Managed: true), ct);

        Assert.Equal(1, Counts(dashboard)[ApplicationStatuses.New]);
    }

    [Fact]
    public async Task Only_hires_fill_the_places_by_last_name()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        JobPost post = JobPostSeed.Post("Backend Developer");
        post.OpenPositions = 3;
        await SeedAsync(db, post, ct,
            ("Štefániková", ApplicationStatuses.Hired), ("Čech", ApplicationStatuses.Hired),
            ("Mikloš", ApplicationStatuses.Offer), ("Dubec", ApplicationStatuses.Rejected), ("Hudák", ApplicationStatuses.Interview));

        DashboardJobPost item = Assert.Single((await DashboardAsync(db, JobPostSeed.AdminAccess, ct)).OpenJobPosts);

        Assert.Equal((3, 2, 1), (item.OpenPositions, item.FilledPositions, item.RemainingPositions));
        Assert.Equal(
            ["Čech", "Štefániková"],
            item.Hires.Select(h => h.LastName));
    }

    [Fact]
    public async Task A_post_filled_beyond_its_capacity_has_no_places_left()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        await SeedAsync(db, JobPostSeed.Post("Product Owner"), ct, // one place
            ("Kováč", ApplicationStatuses.Hired), ("Hudák", ApplicationStatuses.Hired));
        await SeedAsync(db, JobPostSeed.Post("QA Automation Engineer"), ct, ("Čech", ApplicationStatuses.Screening));

        GetDashboardResponse dashboard = await DashboardAsync(db, JobPostSeed.AdminAccess, ct);

        DashboardJobPost qa = dashboard.OpenJobPosts[0], owner = dashboard.OpenJobPosts[1];
        Assert.Equal((1, 2, 0), (owner.OpenPositions, owner.FilledPositions, owner.RemainingPositions));
        Assert.Equal((1, 0, 1), (qa.OpenPositions, qa.FilledPositions, qa.RemainingPositions));
        Assert.Empty(qa.Hires);
    }

    [Fact]
    public async Task Nothing_open_answers_zeros_for_every_status()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        await SeedAsync(db, JobPostSeed.Post("Skladník", JobPostStatuses.Closed), ct, ("Sedlák", ApplicationStatuses.Hired));

        GetDashboardResponse dashboard = await DashboardAsync(db, JobPostSeed.AdminAccess, ct);

        Assert.Equal((0, 0), (dashboard.OpenJobPostCount, dashboard.CandidateCount));
        Assert.Empty(dashboard.OpenJobPosts);
        Assert.Equal(Pipeline, dashboard.CandidatesByStatus.Select(s => s.Status));
        Assert.All(dashboard.CandidatesByStatus, s => Assert.Equal(0, s.Count));
    }
}
