using Kernel.Auth;
using Kernel.Exceptions;
using Microsoft.EntityFrameworkCore;
using RecruitmentModule.Domain;
using RecruitmentModule.Domain.Entity;
using RecruitmentModule.Features.ApplicationFeatures.GetApplicationEvaluations;
using RecruitmentModule.Features.ApplicationFeatures.UpdateApplicationEvaluation;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Authorization;
using Tests.RecruitmentModule.Features.JobPostFeatures;
using Tests.RecruitmentModule.Infrastructure;
using Tests.Shared;

namespace Tests.RecruitmentModule.Features.ApplicationFeatures.UpdateApplicationEvaluation;

/// <summary>
/// Changing an evaluation: only its author changes it, on a candidate they still reach and on the version they read; the
/// new mark, recommendation and comment are stored, the author's name and role stay, and the audit trigger stamps it.
/// </summary>
public class UpdateApplicationEvaluationHandlerTests
{
    private static async Task<(JobPost Post, Application Application, ApplicationEvaluation Recruiters, ApplicationEvaluation Managers)>
        SeedAsync(RecruitmentDbContext db, CancellationToken ct)
    {
        JobPost post = JobPostSeed.Post("Product Owner");
        await JobPostSeed.AddAsync(db, ct, post);
        Application application = ApplicationSeed.Application(post);
        application.Status = ApplicationStatuses.Interview;
        db.Applications.Add(application);
        ApplicationEvaluation recruiters = ApplicationSeed.Evaluation(
            application, 4, post.RecruiterId, StaffRoles.Recruiter, "Eva Nováková");
        ApplicationEvaluation managers = ApplicationSeed.Evaluation(
            application, 5, post.HiringManagerId, StaffRoles.HiringManager, "Peter Horváth");
        db.ApplicationEvaluations.AddRange(recruiters, managers);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        return (post, application, recruiters, managers);
    }

    private static UpdateApplicationEvaluationCommand Update(
        ApplicationEvaluation evaluation, JobPostAccess access, short rating = 2, short version = 1,
        string comment = "  Na druhom pohovore nepotvrdil prácu s metrikami.  ") => new()
    {
        ApplicationId = evaluation.ApplicationId,
        EvaluationId = evaluation.Id,
        Access = access,
        Rating = rating,
        Recommendation = EvaluationRecommendations.DoNotContinue,
        Comment = comment,
        Version = version,
    };

    private static Task<ApplicationEvaluationItem> HandleAsync(
        RecruitmentDbContext db, UpdateApplicationEvaluationCommand command, CancellationToken ct) =>
        new UpdateApplicationEvaluationHandler(db).HandleAsync(command, ct);

    [Fact]
    public void Carries_its_event_name() =>
        Assert.Equal(ModuleEvents.ApplicationEvaluationUpdated, UpdateApplicationEvaluationCommand.EventName);

    [Fact]
    public async Task The_author_changes_their_evaluation()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, _, ApplicationEvaluation recruiters, _) = await SeedAsync(db, ct);

        ApplicationEvaluationItem response = await HandleAsync(db, Update(recruiters, JobPostSeed.RecruiterOf(post)), ct);

        await using RecruitmentDbContext read = TestDb.NewContextOnSameDb<RecruitmentDbContext>(db);
        ApplicationEvaluation stored = await read.ApplicationEvaluations.SingleAsync(e => e.Id == recruiters.Id, ct);
        Assert.Equal(
            ((short)2, EvaluationRecommendations.DoNotContinue, "Na druhom pohovore nepotvrdil prácu s metrikami.",
                (short)2, "Eva Nováková", StaffRoles.Recruiter, post.RecruiterId),
            (stored.Rating, stored.Recommendation, stored.Comment, stored.Version, stored.CreatedByName,
                stored.CreatedByRole, stored.CreatedBy));
        Assert.NotNull(stored.UpdatedAt);
        Assert.Equal(((short)2, (short)2, stored.UpdatedAt, true),
            (response.Rating, response.Version, response.UpdatedAt, response.IsMine));
    }

    [Fact]
    public async Task Someone_elses_evaluation_is_forbidden_and_unchanged()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, _, ApplicationEvaluation recruiters, ApplicationEvaluation managers) = await SeedAsync(db, ct);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            HandleAsync(db, Update(managers, JobPostSeed.RecruiterOf(post)), ct));
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            HandleAsync(db, Update(recruiters, JobPostSeed.AdminAccess), ct));

        await using RecruitmentDbContext read = TestDb.NewContextOnSameDb<RecruitmentDbContext>(db);
        Assert.Equal([((short)4, (short)1), ((short)5, (short)1)],
            (await read.ApplicationEvaluations.OrderBy(e => e.Rating).ToListAsync(ct)).Select(e => (e.Rating, e.Version)));
    }

    [Fact]
    public async Task A_candidate_out_of_reach_is_not_found()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (_, _, ApplicationEvaluation recruiters, _) = await SeedAsync(db, ct);
        // The author, since moved off the post: the evaluation stays, but is no longer theirs to change.
        JobPostAccess movedOff = new(recruiters.CreatedBy, All: false, Assigned: false, Managed: false);

        await Assert.ThrowsAsync<NotFoundException>(() => HandleAsync(db, Update(recruiters, movedOff), ct));
    }

    [Fact]
    public async Task An_evaluation_of_another_candidate_is_not_found()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, _, ApplicationEvaluation recruiters, _) = await SeedAsync(db, ct);
        (_, Application other, _, _) = await SeedAsync(db, ct);

        await Assert.ThrowsAsync<NotFoundException>(() => HandleAsync(db,
            Update(recruiters, JobPostSeed.AdminAccess) with { ApplicationId = other.Id }, ct));
        await Assert.ThrowsAsync<NotFoundException>(() => HandleAsync(db,
            Update(recruiters, JobPostSeed.RecruiterOf(post)) with { EvaluationId = Guid.NewGuid() }, ct));
    }

    [Fact]
    public async Task A_stale_version_changes_nothing_even_with_the_same_values()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, _, ApplicationEvaluation recruiters, _) = await SeedAsync(db, ct);
        await HandleAsync(db, Update(recruiters, JobPostSeed.RecruiterOf(post)), ct);
        db.ChangeTracker.Clear();

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
            HandleAsync(db, Update(recruiters, JobPostSeed.RecruiterOf(post), version: 1), ct));

        await using RecruitmentDbContext read = TestDb.NewContextOnSameDb<RecruitmentDbContext>(db);
        Assert.Equal((short)2, (await read.ApplicationEvaluations.SingleAsync(e => e.Id == recruiters.Id, ct)).Version);
    }
}
