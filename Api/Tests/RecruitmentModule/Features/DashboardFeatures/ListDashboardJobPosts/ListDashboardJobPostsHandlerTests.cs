using RecruitmentModule.Domain;
using RecruitmentModule.Domain.Entity;
using RecruitmentModule.Features.DashboardFeatures.ListDashboardJobPosts;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Authorization;
using Tests.RecruitmentModule.Features.JobPostFeatures;
using Tests.Shared;

namespace Tests.RecruitmentModule.Features.DashboardFeatures.ListDashboardJobPosts;

/// <summary>
/// The dashboard's open posts: only published posts within the caller's reach, newest first, a page at a time with the
/// total; only candidates in <c>prijatý</c> fill a post's places, not <c>ponuka</c>.
/// </summary>
public class ListDashboardJobPostsHandlerTests
{
    private static Task<ListDashboardJobPostsResponse> PageAsync(
        RecruitmentDbContext db, JobPostAccess access, CancellationToken ct,
        int offset = 0, int limit = ListDashboardJobPostsQuery.DefaultLimit) =>
        new ListDashboardJobPostsHandler(db).HandleAsync(
            new ListDashboardJobPostsQuery { Access = access, Offset = offset, Limit = limit }, ct);

    [Fact]
    public async Task An_administrator_sees_every_open_post_newest_first()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        JobPost owner = await DashboardSeed.AddAsync(db, JobPostSeed.Post("Product Owner"), ct);
        JobPost backend = await DashboardSeed.AddAsync(db, JobPostSeed.Post("Backend Developer", location: "Žilina"), ct);
        await DashboardSeed.AddAsync(db, JobPostSeed.Post("Skladník", JobPostStatuses.Closed), ct);
        await DashboardSeed.AddAsync(db, JobPostSeed.Post("Elektrikár", JobPostStatuses.Draft), ct);

        ListDashboardJobPostsResponse page = await PageAsync(db, JobPostSeed.AdminAccess, ct);

        Assert.Equal((2, 0, ListDashboardJobPostsQuery.DefaultLimit), (page.Total, page.Offset, page.Limit));
        Assert.Equal([backend.Id, owner.Id], page.Items.Select(p => p.Id));
        DashboardJobPost item = page.Items[0];
        Assert.Equal(("Backend Developer", "Žilina", EmploymentTypes.FullTime), (item.Title, item.Location, item.EmploymentType));
    }

    [Fact]
    public async Task A_recruiter_and_a_hiring_manager_see_only_their_own_posts()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        JobPost assigned = await DashboardSeed.AddAsync(db, JobPostSeed.Post("Product Owner"), ct);
        JobPost managed = await DashboardSeed.AddAsync(db, JobPostSeed.Post("Backend Developer"), ct, ("Kováč", ApplicationStatuses.Hired));
        await DashboardSeed.AddAsync(db, JobPostSeed.Post("QA Automation Engineer"), ct);

        ListDashboardJobPostsResponse recruiter = await PageAsync(db, JobPostSeed.RecruiterOf(assigned), ct);
        ListDashboardJobPostsResponse manager = await PageAsync(db, JobPostSeed.ManagerOf(managed), ct);

        Assert.Equal((1, assigned.Id), (recruiter.Total, Assert.Single(recruiter.Items).Id));
        DashboardJobPost mine = Assert.Single(manager.Items);
        Assert.Equal((1, managed.Id), (manager.Total, mine.Id));
        Assert.Equal(["Kováč"], mine.Hires.Select(h => h.LastName));
    }

    [Fact]
    public async Task Only_hires_fill_the_places_by_last_name()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        JobPost post = JobPostSeed.Post("Backend Developer");
        post.OpenPositions = 3;
        await DashboardSeed.AddAsync(db, post, ct,
            ("Štefániková", ApplicationStatuses.Hired), ("Čech", ApplicationStatuses.Hired),
            ("Mikloš", ApplicationStatuses.Offer), ("Dubec", ApplicationStatuses.Rejected), ("Hudák", ApplicationStatuses.Interview));

        DashboardJobPost item = Assert.Single((await PageAsync(db, JobPostSeed.AdminAccess, ct)).Items);

        Assert.Equal((3, 2, 1), (item.OpenPositions, item.FilledPositions, item.RemainingPositions));
        Assert.Equal(["Čech", "Štefániková"], item.Hires.Select(h => h.LastName));
    }

    [Fact]
    public async Task A_post_filled_beyond_its_capacity_has_no_places_left()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        await DashboardSeed.AddAsync(db, JobPostSeed.Post("Product Owner"), ct, // one place
            ("Kováč", ApplicationStatuses.Hired), ("Hudák", ApplicationStatuses.Hired));
        await DashboardSeed.AddAsync(db, JobPostSeed.Post("QA Automation Engineer"), ct, ("Čech", ApplicationStatuses.Screening));

        ListDashboardJobPostsResponse page = await PageAsync(db, JobPostSeed.AdminAccess, ct);

        DashboardJobPost qa = page.Items[0], owner = page.Items[1];
        Assert.Equal((1, 2, 0), (owner.OpenPositions, owner.FilledPositions, owner.RemainingPositions));
        Assert.Equal((1, 0, 1), (qa.OpenPositions, qa.FilledPositions, qa.RemainingPositions));
        Assert.Empty(qa.Hires);
    }

    [Fact]
    public async Task Pages_by_offset_with_each_posts_own_hires()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        await DashboardSeed.AddAsync(db, JobPostSeed.Post("Product Owner"), ct, ("Kováč", ApplicationStatuses.Hired));
        JobPost backend = await DashboardSeed.AddAsync(db, JobPostSeed.Post("Backend Developer"), ct, ("Čech", ApplicationStatuses.Hired));
        await DashboardSeed.AddAsync(db, JobPostSeed.Post("QA Automation Engineer"), ct, ("Dubec", ApplicationStatuses.Hired));

        ListDashboardJobPostsResponse page = await PageAsync(db, JobPostSeed.AdminAccess, ct, offset: 1, limit: 1);

        Assert.Equal((3, 1, 1), (page.Total, page.Offset, page.Limit));
        DashboardJobPost item = Assert.Single(page.Items);
        Assert.Equal(backend.Id, item.Id);
        Assert.Equal(["Čech"], item.Hires.Select(h => h.LastName));
        Assert.Empty((await PageAsync(db, JobPostSeed.AdminAccess, ct, offset: 3)).Items);
    }
}
