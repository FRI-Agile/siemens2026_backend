using Kernel.Auth;
using Kernel.Exceptions;
using RecruitmentModule.Domain;
using RecruitmentModule.Domain.Entity;
using RecruitmentModule.Features.ApplicationFeatures.GetApplicationStatusHistory;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Authorization;
using Tests.RecruitmentModule.Features.JobPostFeatures;
using Tests.RecruitmentModule.Infrastructure;
using Tests.Shared;

namespace Tests.RecruitmentModule.Features.ApplicationFeatures.GetApplicationStatusHistory;

/// <summary>
/// Reading a candidate's status history: every move oldest first with who made it, for the post's recruiter, its hiring
/// manager or an administrator; another recruiter, another manager and a manager looking at a new candidate find
/// nothing.
/// </summary>
public class GetApplicationStatusHistoryHandlerTests
{
    private static async Task<(JobPost Post, Application Application)> SeedAsync(
        RecruitmentDbContext db, string status, (string From, string To, string Role)[] moves, CancellationToken ct)
    {
        JobPost post = JobPostSeed.Post("Elektrotechnik údržby");
        await JobPostSeed.AddAsync(db, ct, post);
        Application application = ApplicationSeed.Application(post);
        application.Status = status;
        db.Applications.Add(application);
        await db.SaveChangesAsync(ct);
        // One save per move, so each gets its own created_at, in order.
        foreach ((string from, string to, string role) in moves)
        {
            db.ApplicationStatusHistory.Add(new ApplicationStatusChange
            {
                Id = Guid.CreateVersion7(),
                ApplicationId = application.Id,
                FromStatus = from,
                ToStatus = to,
                CreatedBy = role == StaffRoles.Recruiter ? post.RecruiterId : post.HiringManagerId,
                CreatedByName = role == StaffRoles.Recruiter ? "Eva Nováková" : "Peter Kováč",
                CreatedByRole = role,
            });
            await db.SaveChangesAsync(ct);
        }
        db.ChangeTracker.Clear();
        return (post, application);
    }

    private static Task<GetApplicationStatusHistoryResponse> ReadAsync(
        RecruitmentDbContext db, Application application, JobPostAccess access, CancellationToken ct) =>
        new GetApplicationStatusHistoryHandler(db).HandleAsync(
            new GetApplicationStatusHistoryQuery { ApplicationId = application.Id, Access = access }, ct);

    [Fact]
    public async Task The_hiring_manager_reads_every_move_oldest_first()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application) = await SeedAsync(db, ApplicationStatuses.Offer,
        [
            (ApplicationStatuses.New, ApplicationStatuses.Screening, StaffRoles.Recruiter),
            (ApplicationStatuses.Screening, ApplicationStatuses.Interview, StaffRoles.HiringManager),
            (ApplicationStatuses.Interview, ApplicationStatuses.Offer, StaffRoles.HiringManager),
        ], ct);

        GetApplicationStatusHistoryResponse history = await ReadAsync(db, application, JobPostSeed.ManagerOf(post), ct);

        Assert.Equal((application.Id, ApplicationStatuses.Offer), (history.ApplicationId, history.Status));
        Assert.Equal(
            [
                (ApplicationStatuses.New, ApplicationStatuses.Screening, "Eva Nováková", StaffRoles.Recruiter),
                (ApplicationStatuses.Screening, ApplicationStatuses.Interview, "Peter Kováč", StaffRoles.HiringManager),
                (ApplicationStatuses.Interview, ApplicationStatuses.Offer, "Peter Kováč", StaffRoles.HiringManager),
            ],
            history.Items.Select(i => (i.FromStatus, i.ToStatus, i.ChangedByName, i.ChangedByRole)));
        Assert.True(history.Items[0].ChangedAt < history.Items[2].ChangedAt);
        Assert.Equal(post.RecruiterId, history.Items[0].ChangedBy);
    }

    [Fact]
    public async Task A_candidate_who_has_not_moved_has_an_empty_history()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (_, Application application) = await SeedAsync(db, ApplicationStatuses.New, [], ct);

        GetApplicationStatusHistoryResponse history = await ReadAsync(db, application, JobPostSeed.AdminAccess, ct);

        Assert.Empty(history.Items);
    }

    [Fact]
    public async Task A_new_candidate_is_not_found_for_the_hiring_manager()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application) = await SeedAsync(db, ApplicationStatuses.New, [], ct);

        await Assert.ThrowsAsync<NotFoundException>(() => ReadAsync(db, application, JobPostSeed.ManagerOf(post), ct));
    }

    [Fact]
    public async Task The_posts_recruiter_reads_it()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application) = await SeedAsync(db, ApplicationStatuses.Interview,
        [
            (ApplicationStatuses.New, ApplicationStatuses.Screening, StaffRoles.Recruiter),
            (ApplicationStatuses.Screening, ApplicationStatuses.Interview, StaffRoles.HiringManager),
        ], ct);

        GetApplicationStatusHistoryResponse history = await ReadAsync(db, application, JobPostSeed.RecruiterOf(post), ct);

        Assert.Equal(
            [
                (ApplicationStatuses.New, ApplicationStatuses.Screening, StaffRoles.Recruiter),
                (ApplicationStatuses.Screening, ApplicationStatuses.Interview, StaffRoles.HiringManager),
            ],
            history.Items.Select(i => (i.FromStatus, i.ToStatus, i.ChangedByRole)));
    }

    [Fact]
    public async Task The_posts_recruiter_reads_a_new_candidates_empty_history()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application) = await SeedAsync(db, ApplicationStatuses.New, [], ct);

        GetApplicationStatusHistoryResponse history = await ReadAsync(db, application, JobPostSeed.RecruiterOf(post), ct);

        Assert.Equal((ApplicationStatuses.New, 0), (history.Status, history.Items.Count));
    }

    [Fact]
    public async Task Neither_another_recruiter_nor_another_manager_reaches_it()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (_, Application application) = await SeedAsync(db, ApplicationStatuses.Screening,
            [(ApplicationStatuses.New, ApplicationStatuses.Screening, StaffRoles.Recruiter)], ct);
        JobPostAccess otherRecruiter = new(Guid.NewGuid(), All: false, Assigned: true, Managed: false);
        JobPostAccess otherManager = new(Guid.NewGuid(), All: false, Assigned: false, Managed: true);

        await Assert.ThrowsAsync<NotFoundException>(() => ReadAsync(db, application, otherRecruiter, ct));
        await Assert.ThrowsAsync<NotFoundException>(() => ReadAsync(db, application, otherManager, ct));
    }

    [Fact]
    public async Task An_administrators_correction_is_marked_as_one()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application) = await SeedAsync(db, ApplicationStatuses.Interview,
            [(ApplicationStatuses.New, ApplicationStatuses.Screening, StaffRoles.Recruiter)], ct);
        db.ApplicationStatusHistory.Add(new ApplicationStatusChange
        {
            Id = Guid.CreateVersion7(),
            ApplicationId = application.Id,
            FromStatus = ApplicationStatuses.Rejected,
            ToStatus = ApplicationStatuses.Interview,
            CreatedBy = JobPostSeed.AdminAccess.StaffId,
            CreatedByName = "Admin Správca",
            CreatedByRole = StaffRoles.Admin,
            IsCorrection = true,
        });
        await db.SaveChangesAsync(ct);

        GetApplicationStatusHistoryResponse history = await ReadAsync(db, application, JobPostSeed.ManagerOf(post), ct);

        Assert.Equal([false, true], history.Items.Select(i => i.IsCorrection));
    }
}
