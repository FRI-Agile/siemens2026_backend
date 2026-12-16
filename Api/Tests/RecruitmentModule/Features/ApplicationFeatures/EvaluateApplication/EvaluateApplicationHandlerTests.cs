using Kernel.Auth;
using Kernel.Exceptions;
using Microsoft.EntityFrameworkCore;
using RecruitmentModule.Domain;
using RecruitmentModule.Domain.Entity;
using RecruitmentModule.Features.ApplicationFeatures.EvaluateApplication;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Authorization;
using Tests.RecruitmentModule.Features.JobPostFeatures;
using Tests.RecruitmentModule.Infrastructure;
using Tests.Shared;
using Tests.Shared.Auth;

namespace Tests.RecruitmentModule.Features.ApplicationFeatures.EvaluateApplication;

/// <summary>
/// Evaluating a candidate: the mark, the recommendation and the written evaluation are stored with the author's id, name
/// and role and the time. An administrator evaluates on any post, a recruiter or a hiring manager only on their own;
/// each of them a candidate at most once.
/// </summary>
public class EvaluateApplicationHandlerTests
{
    private static EvaluateApplicationHandler Handler(RecruitmentDbContext db, Guid caller) =>
        new(db, new StubCurrentUser(caller));

    private static async Task<(JobPost Post, Application Application)> SeedAsync(
        RecruitmentDbContext db, CancellationToken ct, string status = ApplicationStatuses.Screening)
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

    private static EvaluateApplicationCommand Evaluate(
        Application application, JobPostAccess access, short rating = 4,
        string recommendation = EvaluationRecommendations.Continue, string comment = "Silné technické znalosti.") => new()
    {
        ApplicationId = application.Id,
        Access = access,
        ActorName = "Eva Nováková",
        Rating = rating,
        Recommendation = recommendation,
        Comment = comment,
    };

    [Fact]
    public void Carries_its_event_name() =>
        Assert.Equal(ModuleEvents.ApplicationEvaluated, EvaluateApplicationCommand.EventName);

    [Fact]
    public async Task The_hiring_manager_evaluates_a_candidate_and_the_author_and_time_are_recorded()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application) = await SeedAsync(db, ct);
        DateTimeOffset before = DateTimeOffset.UtcNow.AddMinutes(-1);

        EvaluateApplicationResponse response = await Handler(db, post.HiringManagerId).HandleAsync(
            Evaluate(application, JobPostSeed.ManagerOf(post), 5, EvaluationRecommendations.Continue, "  Výborný.  "), ct);

        await using RecruitmentDbContext read = TestDb.NewContextOnSameDb<RecruitmentDbContext>(db);
        ApplicationEvaluation stored = await read.ApplicationEvaluations.SingleAsync(ct);
        Assert.Equal(
            (application.Id, (short)5, EvaluationRecommendations.Continue, "Výborný.", post.HiringManagerId, "Eva Nováková",
                StaffRoles.HiringManager),
            (stored.ApplicationId, stored.Rating, stored.Recommendation, stored.Comment, stored.CreatedBy,
                stored.CreatedByName, stored.CreatedByRole));
        Assert.True(stored.CreatedAt > before);
        Assert.Equal((stored.Id, stored.CreatedAt, StaffRoles.HiringManager, "Výborný."),
            (response.Id, response.CreatedAt, response.CreatedByRole, response.Comment));
        Assert.Equal(((DateTimeOffset?)null, (short)1), (stored.UpdatedAt, stored.Version));
        Assert.Equal(((DateTimeOffset?)null, (short)1), (response.UpdatedAt, response.Version));
    }

    [Fact]
    public async Task The_audit_trigger_stamps_an_update_and_a_stale_version_is_refused()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application) = await SeedAsync(db, ct);
        await Handler(db, post.HiringManagerId).HandleAsync(Evaluate(application, JobPostSeed.ManagerOf(post), 3), ct);
        db.ChangeTracker.Clear();
        await using RecruitmentDbContext stale = TestDb.NewContextOnSameDb<RecruitmentDbContext>(db);
        ApplicationEvaluation staleCopy = await stale.ApplicationEvaluations.SingleAsync(ct);

        ApplicationEvaluation evaluation = await db.ApplicationEvaluations.SingleAsync(ct);
        evaluation.Rating = 4;
        await db.SaveChangesAsync(ct);

        Assert.Equal((short)2, evaluation.Version);
        Assert.NotNull(evaluation.UpdatedAt);
        Assert.True(evaluation.UpdatedAt >= evaluation.CreatedAt);
        staleCopy.Rating = 5;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => stale.SaveChangesAsync(ct));
    }

    [Fact]
    public async Task The_recruiter_evaluates_a_candidate_on_their_post_as_recruiter()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application) = await SeedAsync(db, ct, ApplicationStatuses.New);

        EvaluateApplicationResponse response = await Handler(db, post.RecruiterId).HandleAsync(
            Evaluate(application, JobPostSeed.RecruiterOf(post), 2, EvaluationRecommendations.DoNotContinue), ct);

        Assert.Equal((StaffRoles.Recruiter, (short)2, EvaluationRecommendations.DoNotContinue),
            (response.CreatedByRole, response.Rating, response.Recommendation));
    }

    [Fact]
    public async Task An_administrator_evaluates_on_any_post_as_admin()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (_, Application application) = await SeedAsync(db, ct, ApplicationStatuses.New);

        EvaluateApplicationResponse response = await Handler(db, JobPostSeed.AdminAccess.StaffId)
            .HandleAsync(Evaluate(application, JobPostSeed.AdminAccess), ct);

        Assert.Equal((StaffRoles.Admin, JobPostSeed.AdminAccess.StaffId), (response.CreatedByRole, response.CreatedBy));
    }

    [Fact]
    public async Task Each_staff_member_evaluates_a_candidate_once()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application) = await SeedAsync(db, ct);

        await Handler(db, post.HiringManagerId).HandleAsync(Evaluate(application, JobPostSeed.ManagerOf(post), 3), ct);
        await Handler(db, post.RecruiterId).HandleAsync(Evaluate(application, JobPostSeed.RecruiterOf(post), 4), ct);
        await Assert.ThrowsAsync<ConflictException>(() => Handler(db, post.HiringManagerId)
            .HandleAsync(Evaluate(application, JobPostSeed.ManagerOf(post), 5), ct));

        await using RecruitmentDbContext read = TestDb.NewContextOnSameDb<RecruitmentDbContext>(db);
        List<ApplicationEvaluation> stored = await read.ApplicationEvaluations.OrderBy(e => e.Rating).ToListAsync(ct);
        Assert.Equal([(post.HiringManagerId, (short)3), (post.RecruiterId, (short)4)],
            stored.Select(e => (e.CreatedBy, e.Rating)));
    }

    [Fact]
    public async Task The_same_staff_member_may_evaluate_another_candidate()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application first) = await SeedAsync(db, ct);
        Application second = ApplicationSeed.Application(post, email: "druhy@example.sk");
        second.Status = ApplicationStatuses.Screening;
        db.Applications.Add(second);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        await Handler(db, post.HiringManagerId).HandleAsync(Evaluate(first, JobPostSeed.ManagerOf(post)), ct);
        await Handler(db, post.HiringManagerId).HandleAsync(Evaluate(second, JobPostSeed.ManagerOf(post)), ct);

        await using RecruitmentDbContext read = TestDb.NewContextOnSameDb<RecruitmentDbContext>(db);
        Assert.Equal(2, await read.ApplicationEvaluations.CountAsync(ct));
    }

    [Fact]
    public async Task The_table_refuses_a_second_evaluation_by_the_same_staff_member()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application) = await SeedAsync(db, ct);
        ApplicationEvaluation Row() => new()
        {
            Id = Guid.CreateVersion7(),
            ApplicationId = application.Id,
            Rating = 3,
            Recommendation = EvaluationRecommendations.Continue,
            Comment = "Ok.",
            CreatedBy = post.HiringManagerId,
            CreatedByName = "Eva Nováková",
            CreatedByRole = StaffRoles.HiringManager,
        };
        db.ApplicationEvaluations.Add(Row());
        await db.SaveChangesAsync(ct);

        // Past the handler's read: the unique index is what settles two requests racing each other.
        db.ApplicationEvaluations.Add(Row());
        DbUpdateException e = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(ct));
        Assert.Equal("uq_application_evaluation_application_id_created_by",
            Assert.IsType<Npgsql.PostgresException>(e.InnerException).ConstraintName);
    }

    [Fact]
    public async Task Another_recruiters_candidate_is_not_found()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (_, Application application) = await SeedAsync(db, ct);
        JobPostAccess stranger = new(Guid.NewGuid(), All: false, Assigned: true, Managed: false);

        await Assert.ThrowsAsync<NotFoundException>(() => Handler(db, stranger.StaffId)
            .HandleAsync(Evaluate(application, stranger), ct));

        await using RecruitmentDbContext read = TestDb.NewContextOnSameDb<RecruitmentDbContext>(db);
        Assert.Empty(await read.ApplicationEvaluations.ToListAsync(ct));
    }

    [Fact]
    public async Task Another_hiring_managers_candidate_is_not_found()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (_, Application application) = await SeedAsync(db, ct);
        JobPostAccess stranger = new(Guid.NewGuid(), All: false, Assigned: false, Managed: true);

        await Assert.ThrowsAsync<NotFoundException>(() => Handler(db, stranger.StaffId)
            .HandleAsync(Evaluate(application, stranger), ct));
    }

    [Fact]
    public async Task A_new_candidate_is_not_found_for_the_hiring_manager()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application) = await SeedAsync(db, ct, ApplicationStatuses.New);

        await Assert.ThrowsAsync<NotFoundException>(() => Handler(db, post.HiringManagerId)
            .HandleAsync(Evaluate(application, JobPostSeed.ManagerOf(post)), ct));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public async Task The_table_refuses_a_mark_outside_1_to_5(short rating)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (_, Application application) = await SeedAsync(db, ct);

        // The handler is called directly, past the validation decorator: the CHECK is the last guard.
        await Assert.ThrowsAsync<DbUpdateException>(() => Handler(db, JobPostSeed.AdminAccess.StaffId)
            .HandleAsync(Evaluate(application, JobPostSeed.AdminAccess, rating), ct));
    }
}
