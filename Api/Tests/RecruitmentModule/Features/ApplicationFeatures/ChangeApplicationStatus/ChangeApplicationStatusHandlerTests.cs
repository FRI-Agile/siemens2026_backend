using Kernel.Auth;
using Kernel.Exceptions;
using Microsoft.EntityFrameworkCore;
using RecruitmentModule.Domain;
using RecruitmentModule.Domain.Entity;
using RecruitmentModule.Features.ApplicationFeatures.ChangeApplicationStatus;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Authorization;
using Tests.RecruitmentModule.Features.JobPostFeatures;
using Tests.RecruitmentModule.Infrastructure;
using Tests.Shared;
using Tests.Shared.Auth;

namespace Tests.RecruitmentModule.Features.ApplicationFeatures.ChangeApplicationStatus;

/// <summary>
/// Moving a candidate: the status changes, who changed it is recorded, and the move lands in the status history with the
/// actor's name and role. Only the moves the state machine gives the caller's role on this post, on the version they read.
/// </summary>
public class ChangeApplicationStatusHandlerTests
{
    private static ChangeApplicationStatusHandler Handler(RecruitmentDbContext db, Guid caller) =>
        new(db, new StubCurrentUser(caller));

    private static async Task<(JobPost Post, Application Application)> SeedAsync(
        RecruitmentDbContext db, CancellationToken ct, string status = ApplicationStatuses.New)
    {
        JobPost post = JobPostSeed.Post("Elektrotechnik údržby");
        await JobPostSeed.AddAsync(db, ct, post);
        Application application = ApplicationSeed.Application(post);
        application.Status = status;
        db.Applications.Add(application);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        return (post, application);
    }

    private static ChangeApplicationStatusCommand Move(
        Application application, JobPostAccess access, string to, short version = 1) => new()
    {
        ApplicationId = application.Id,
        Access = access,
        ActorName = "Eva Nováková",
        Status = to,
        Version = version,
    };

    [Fact]
    public void Carries_its_event_name() =>
        Assert.Equal(ModuleEvents.ApplicationStatusChanged, ChangeApplicationStatusCommand.EventName);

    [Fact]
    public async Task The_recruiter_screens_a_new_candidate_and_the_move_is_recorded()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application) = await SeedAsync(db, ct);

        ChangeApplicationStatusResponse response = await Handler(db, post.RecruiterId)
            .HandleAsync(Move(application, JobPostSeed.RecruiterOf(post), ApplicationStatuses.Screening), ct);

        await using RecruitmentDbContext read = TestDb.NewContextOnSameDb<RecruitmentDbContext>(db);
        Application stored = await read.Applications.SingleAsync(ct);
        Assert.Equal((ApplicationStatuses.Screening, (Guid?)post.RecruiterId, (short)2),
            (stored.Status, stored.UpdatedBy, stored.Version));
        ApplicationStatusChange change = await read.ApplicationStatusHistory.SingleAsync(ct);
        Assert.Equal(
            (application.Id, ApplicationStatuses.New, ApplicationStatuses.Screening, post.RecruiterId, "Eva Nováková", StaffRoles.Recruiter),
            (change.ApplicationId, change.FromStatus, change.ToStatus, change.CreatedBy, change.CreatedByName, change.CreatedByRole));
        Assert.Equal(stored.UpdatedAt, change.CreatedAt); // one transaction, one now()
        Assert.Equal((ApplicationStatuses.Screening, (short)2, change.Id, StaffRoles.Recruiter, change.CreatedAt),
            (response.Status, response.Version, response.Change.Id, response.Change.ChangedByRole, response.Change.ChangedAt));
    }

    [Fact]
    public async Task The_hiring_manager_moves_a_screened_candidate_to_an_interview()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application) = await SeedAsync(db, ct, ApplicationStatuses.Screening);

        await Handler(db, post.HiringManagerId)
            .HandleAsync(Move(application, JobPostSeed.ManagerOf(post), ApplicationStatuses.Interview), ct);

        await using RecruitmentDbContext read = TestDb.NewContextOnSameDb<RecruitmentDbContext>(db);
        Assert.Equal(ApplicationStatuses.Interview, (await read.Applications.SingleAsync(ct)).Status);
        ApplicationStatusChange change = await read.ApplicationStatusHistory.SingleAsync(ct);
        Assert.Equal((ApplicationStatuses.Screening, ApplicationStatuses.Interview, StaffRoles.HiringManager),
            (change.FromStatus, change.ToStatus, change.CreatedByRole));
    }

    [Fact]
    public async Task The_recruiter_cannot_move_a_screened_candidate_to_an_interview()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application) = await SeedAsync(db, ct, ApplicationStatuses.Screening);

        await Assert.ThrowsAsync<ForbiddenException>(() => Handler(db, post.RecruiterId)
            .HandleAsync(Move(application, JobPostSeed.RecruiterOf(post), ApplicationStatuses.Interview), ct));

        await using RecruitmentDbContext read = TestDb.NewContextOnSameDb<RecruitmentDbContext>(db);
        Assert.Equal(ApplicationStatuses.Screening, (await read.Applications.SingleAsync(ct)).Status);
        Assert.Empty(await read.ApplicationStatusHistory.ToListAsync(ct));
    }

    [Fact]
    public async Task The_recruiter_cannot_reject_a_screened_candidate()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application) = await SeedAsync(db, ct, ApplicationStatuses.Interview);

        await Assert.ThrowsAsync<ForbiddenException>(() => Handler(db, post.RecruiterId)
            .HandleAsync(Move(application, JobPostSeed.RecruiterOf(post), ApplicationStatuses.Rejected), ct));
    }

    [Fact]
    public async Task A_new_candidate_is_not_found_for_the_hiring_manager()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application) = await SeedAsync(db, ct);

        await Assert.ThrowsAsync<NotFoundException>(() => Handler(db, post.HiringManagerId)
            .HandleAsync(Move(application, JobPostSeed.ManagerOf(post), ApplicationStatuses.Rejected), ct));
    }

    [Fact]
    public async Task Another_recruiters_candidate_is_not_found()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (_, Application application) = await SeedAsync(db, ct);
        JobPostAccess stranger = new(Guid.NewGuid(), All: false, Assigned: true, Managed: false);

        await Assert.ThrowsAsync<NotFoundException>(() => Handler(db, stranger.StaffId)
            .HandleAsync(Move(application, stranger, ApplicationStatuses.Screening), ct));
    }

    [Fact]
    public async Task An_administrator_makes_any_move_as_admin()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (_, Application application) = await SeedAsync(db, ct, ApplicationStatuses.Offer);

        ChangeApplicationStatusResponse response = await Handler(db, JobPostSeed.AdminAccess.StaffId)
            .HandleAsync(Move(application, JobPostSeed.AdminAccess, ApplicationStatuses.Hired), ct);

        Assert.Equal((ApplicationStatuses.Hired, StaffRoles.Admin), (response.Status, response.Change.ChangedByRole));
    }

    [Theory]
    [InlineData(ApplicationStatuses.New, ApplicationStatuses.Interview)]
    [InlineData(ApplicationStatuses.Interview, ApplicationStatuses.Screening)]
    [InlineData(ApplicationStatuses.Rejected, ApplicationStatuses.Screening)]
    [InlineData(ApplicationStatuses.Hired, ApplicationStatuses.Rejected)]
    public async Task A_move_that_does_not_exist_is_409_and_changes_nothing(string from, string to)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (_, Application application) = await SeedAsync(db, ct, from);

        await Assert.ThrowsAsync<ConflictException>(() => Handler(db, JobPostSeed.AdminAccess.StaffId)
            .HandleAsync(Move(application, JobPostSeed.AdminAccess, to), ct));

        await using RecruitmentDbContext read = TestDb.NewContextOnSameDb<RecruitmentDbContext>(db);
        Assert.Equal(from, (await read.Applications.SingleAsync(ct)).Status);
        Assert.Empty(await read.ApplicationStatusHistory.ToListAsync(ct));
    }

    [Fact]
    public async Task A_stale_version_writes_neither_the_status_nor_the_history()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application) = await SeedAsync(db, ct);

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => Handler(db, post.RecruiterId)
            .HandleAsync(Move(application, JobPostSeed.RecruiterOf(post), ApplicationStatuses.Screening, version: 2), ct));

        await using RecruitmentDbContext read = TestDb.NewContextOnSameDb<RecruitmentDbContext>(db);
        Assert.Equal(ApplicationStatuses.New, (await read.Applications.SingleAsync(ct)).Status);
        Assert.Empty(await read.ApplicationStatusHistory.ToListAsync(ct));
    }
}
