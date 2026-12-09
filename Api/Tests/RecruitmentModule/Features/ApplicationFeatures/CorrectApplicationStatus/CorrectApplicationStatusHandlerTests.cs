using Kernel.Auth;
using Kernel.Exceptions;
using Microsoft.EntityFrameworkCore;
using RecruitmentModule.Domain;
using RecruitmentModule.Domain.Entity;
using RecruitmentModule.Features.ApplicationFeatures.CorrectApplicationStatus;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Authorization;
using Tests.RecruitmentModule.Features.JobPostFeatures;
using Tests.RecruitmentModule.Infrastructure;
using Tests.Shared;
using Tests.Shared.Auth;

namespace Tests.RecruitmentModule.Features.ApplicationFeatures.CorrectApplicationStatus;

/// <summary>
/// Correcting a wrongly recorded status: an administrator sets any other state, outside the process and out of final
/// states too, and the correction lands in the status history marked as one. Nobody else corrects.
/// </summary>
public class CorrectApplicationStatusHandlerTests
{
    private static CorrectApplicationStatusHandler Handler(RecruitmentDbContext db, Guid caller) =>
        new(db, new StubCurrentUser(caller));

    private static async Task<(JobPost Post, Application Application)> SeedAsync(
        RecruitmentDbContext db, string status, CancellationToken ct)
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

    private static CorrectApplicationStatusCommand Correct(
        Application application, JobPostAccess access, string to, short version = 1) => new()
    {
        ApplicationId = application.Id,
        Access = access,
        ActorName = "Admin Správca",
        Status = to,
        Version = version,
    };

    [Fact]
    public void Carries_its_event_name() =>
        Assert.Equal(ModuleEvents.ApplicationStatusCorrected, CorrectApplicationStatusCommand.EventName);

    [Theory]
    [InlineData(ApplicationStatuses.Interview, ApplicationStatuses.Screening)] // back
    [InlineData(ApplicationStatuses.New, ApplicationStatuses.Offer)] // a skipped step
    [InlineData(ApplicationStatuses.Rejected, ApplicationStatuses.Interview)] // out of a final state
    [InlineData(ApplicationStatuses.Hired, ApplicationStatuses.New)]
    public async Task An_administrator_corrects_to_any_other_state_and_it_is_recorded(string from, string to)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (_, Application application) = await SeedAsync(db, from, ct);
        Guid admin = JobPostSeed.AdminAccess.StaffId;

        CorrectApplicationStatusResponse response = await Handler(db, admin)
            .HandleAsync(Correct(application, JobPostSeed.AdminAccess, to), ct);

        await using RecruitmentDbContext read = TestDb.NewContextOnSameDb<RecruitmentDbContext>(db);
        Application stored = await read.Applications.SingleAsync(ct);
        Assert.Equal((to, (Guid?)admin, (short)2), (stored.Status, stored.UpdatedBy, stored.Version));
        ApplicationStatusChange change = await read.ApplicationStatusHistory.SingleAsync(ct);
        Assert.Equal((from, to, admin, "Admin Správca", StaffRoles.Admin, true),
            (change.FromStatus, change.ToStatus, change.CreatedBy, change.CreatedByName, change.CreatedByRole, change.IsCorrection));
        Assert.Equal((to, (short)2, change.Id, true),
            (response.Status, response.Version, response.Change.Id, response.Change.IsCorrection));
    }

    [Fact]
    public async Task The_posts_hiring_manager_cannot_correct()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application) = await SeedAsync(db, ApplicationStatuses.Interview, ct);

        await Assert.ThrowsAsync<ForbiddenException>(() => Handler(db, post.HiringManagerId)
            .HandleAsync(Correct(application, JobPostSeed.ManagerOf(post), ApplicationStatuses.Screening), ct));

        await using RecruitmentDbContext read = TestDb.NewContextOnSameDb<RecruitmentDbContext>(db);
        Assert.Equal(ApplicationStatuses.Interview, (await read.Applications.SingleAsync(ct)).Status);
        Assert.Empty(await read.ApplicationStatusHistory.ToListAsync(ct));
    }

    [Fact]
    public async Task The_posts_recruiter_cannot_correct()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application) = await SeedAsync(db, ApplicationStatuses.Rejected, ct);

        await Assert.ThrowsAsync<ForbiddenException>(() => Handler(db, post.RecruiterId)
            .HandleAsync(Correct(application, JobPostSeed.RecruiterOf(post), ApplicationStatuses.New), ct));
    }

    [Fact]
    public async Task The_state_the_candidate_already_is_in_is_409()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (_, Application application) = await SeedAsync(db, ApplicationStatuses.Offer, ct);

        await Assert.ThrowsAsync<ConflictException>(() => Handler(db, JobPostSeed.AdminAccess.StaffId)
            .HandleAsync(Correct(application, JobPostSeed.AdminAccess, ApplicationStatuses.Offer), ct));

        await using RecruitmentDbContext read = TestDb.NewContextOnSameDb<RecruitmentDbContext>(db);
        Assert.Empty(await read.ApplicationStatusHistory.ToListAsync(ct));
    }

    [Fact]
    public async Task An_unknown_candidate_is_not_found()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        CorrectApplicationStatusCommand command = new()
        {
            ApplicationId = Guid.NewGuid(),
            Access = JobPostSeed.AdminAccess,
            ActorName = "Admin Správca",
            Status = ApplicationStatuses.Screening,
            Version = 1,
        };

        await Assert.ThrowsAsync<NotFoundException>(
            () => Handler(db, JobPostSeed.AdminAccess.StaffId).HandleAsync(command, ct));
    }

    [Fact]
    public async Task A_stale_version_writes_neither_the_status_nor_the_history()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (_, Application application) = await SeedAsync(db, ApplicationStatuses.Rejected, ct);

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => Handler(db, JobPostSeed.AdminAccess.StaffId)
            .HandleAsync(Correct(application, JobPostSeed.AdminAccess, ApplicationStatuses.Interview, version: 2), ct));

        await using RecruitmentDbContext read = TestDb.NewContextOnSameDb<RecruitmentDbContext>(db);
        Assert.Equal(ApplicationStatuses.Rejected, (await read.Applications.SingleAsync(ct)).Status);
        Assert.Empty(await read.ApplicationStatusHistory.ToListAsync(ct));
    }
}
