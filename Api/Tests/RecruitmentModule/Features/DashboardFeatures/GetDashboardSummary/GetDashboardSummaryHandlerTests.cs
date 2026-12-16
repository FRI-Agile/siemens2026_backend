using RecruitmentModule.Domain;
using RecruitmentModule.Domain.Entity;
using RecruitmentModule.Features.DashboardFeatures.GetDashboardSummary;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Authorization;
using Tests.RecruitmentModule.Features.JobPostFeatures;
using Tests.Shared;

namespace Tests.RecruitmentModule.Features.DashboardFeatures.GetDashboardSummary;

/// <summary>
/// The dashboard's head: only open (published) posts within the caller's reach and their candidates count, by status in
/// pipeline order; a hiring manager does not see <c>nová žiadosť</c> on the posts they only manage.
/// </summary>
public class GetDashboardSummaryHandlerTests
{
    private static Task<GetDashboardSummaryResponse> SummaryAsync(RecruitmentDbContext db, JobPostAccess access, CancellationToken ct) =>
        new GetDashboardSummaryHandler(db).HandleAsync(new GetDashboardSummaryQuery { Access = access }, ct);

    private static Dictionary<string, int> Counts(GetDashboardSummaryResponse summary) =>
        summary.CandidatesByStatus.ToDictionary(s => s.Status, s => s.Count);

    [Fact]
    public async Task An_administrator_counts_every_open_post_and_only_their_candidates()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        await DashboardSeed.AddAsync(db, JobPostSeed.Post("Product Owner"), ct,
            ("Kováč", ApplicationStatuses.Hired), ("Hudák", ApplicationStatuses.Interview), ("Mikloš", ApplicationStatuses.New));
        await DashboardSeed.AddAsync(db, JobPostSeed.Post("Backend Developer"), ct,
            ("Čech", ApplicationStatuses.Screening), ("Dubec", ApplicationStatuses.Rejected));
        await DashboardSeed.AddAsync(db, JobPostSeed.Post("Skladník", JobPostStatuses.Closed), ct, ("Sedlák", ApplicationStatuses.Interview));
        await DashboardSeed.AddAsync(db, JobPostSeed.Post("Elektrikár", JobPostStatuses.Draft), ct);

        GetDashboardSummaryResponse summary = await SummaryAsync(db, JobPostSeed.AdminAccess, ct);

        Assert.Equal((2, 5), (summary.OpenJobPostCount, summary.CandidateCount));
        Assert.Equal(ApplicationStatuses.All, summary.CandidatesByStatus.Select(s => s.Status));
        Assert.Equal([1, 1, 1, 0, 1, 1], summary.CandidatesByStatus.Select(s => s.Count));
    }

    [Fact]
    public async Task A_recruiter_counts_only_the_posts_assigned_to_them_with_new_applications()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        JobPost mine = await DashboardSeed.AddAsync(db, JobPostSeed.Post("Product Owner"), ct,
            ("Mikloš", ApplicationStatuses.New), ("Hudák", ApplicationStatuses.Interview));
        await DashboardSeed.AddAsync(db, JobPostSeed.Post("Backend Developer"), ct, ("Čech", ApplicationStatuses.Screening));

        GetDashboardSummaryResponse summary = await SummaryAsync(db, JobPostSeed.RecruiterOf(mine), ct);

        Assert.Equal((1, 2), (summary.OpenJobPostCount, summary.CandidateCount));
        Assert.Equal((1, 1), (Counts(summary)[ApplicationStatuses.New], Counts(summary)[ApplicationStatuses.Interview]));
    }

    [Fact]
    public async Task A_hiring_manager_counts_their_own_posts_without_new_applications()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        JobPost mine = await DashboardSeed.AddAsync(db, JobPostSeed.Post("Product Owner"), ct,
            ("Mikloš", ApplicationStatuses.New), ("Hudák", ApplicationStatuses.Interview), ("Čech", ApplicationStatuses.Screening));
        await DashboardSeed.AddAsync(db, JobPostSeed.Post("Backend Developer"), ct, ("Dubec", ApplicationStatuses.Screening));

        GetDashboardSummaryResponse summary = await SummaryAsync(db, JobPostSeed.ManagerOf(mine), ct);

        Assert.Equal((1, 2), (summary.OpenJobPostCount, summary.CandidateCount));
        Assert.Equal(0, Counts(summary)[ApplicationStatuses.New]);
    }

    [Fact]
    public async Task A_hiring_manager_who_also_recruits_the_post_counts_its_new_applications()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        JobPost post = JobPostSeed.Post("Product Owner");
        post.RecruiterId = post.HiringManagerId;
        await DashboardSeed.AddAsync(db, post, ct, ("Mikloš", ApplicationStatuses.New));

        GetDashboardSummaryResponse summary = await SummaryAsync(
            db, new JobPostAccess(post.HiringManagerId, All: false, Assigned: true, Managed: true), ct);

        Assert.Equal(1, Counts(summary)[ApplicationStatuses.New]);
    }

    [Fact]
    public async Task Nothing_open_answers_zeros_for_every_status()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        await DashboardSeed.AddAsync(db, JobPostSeed.Post("Skladník", JobPostStatuses.Closed), ct, ("Sedlák", ApplicationStatuses.Hired));

        GetDashboardSummaryResponse summary = await SummaryAsync(db, JobPostSeed.AdminAccess, ct);

        Assert.Equal((0, 0), (summary.OpenJobPostCount, summary.CandidateCount));
        Assert.Equal(ApplicationStatuses.All, summary.CandidatesByStatus.Select(s => s.Status));
        Assert.All(summary.CandidatesByStatus, s => Assert.Equal(0, s.Count));
    }
}
