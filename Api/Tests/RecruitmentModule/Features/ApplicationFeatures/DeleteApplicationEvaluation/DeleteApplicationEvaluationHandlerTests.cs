using Kernel.Auth;
using Kernel.Exceptions;
using Microsoft.EntityFrameworkCore;
using RecruitmentModule.Domain;
using RecruitmentModule.Domain.Entity;
using RecruitmentModule.Features.ApplicationFeatures.DeleteApplicationEvaluation;
using RecruitmentModule.Features.ApplicationFeatures.EvaluateApplication;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Authorization;
using Tests.RecruitmentModule.Features.JobPostFeatures;
using Tests.RecruitmentModule.Infrastructure;
using Tests.Shared;
using Tests.Shared.Auth;

namespace Tests.RecruitmentModule.Features.ApplicationFeatures.DeleteApplicationEvaluation;

/// <summary>
/// Deleting an evaluation: only its author deletes it, on a candidate they still reach; the others' stay, and the author
/// may then evaluate the candidate again.
/// </summary>
public class DeleteApplicationEvaluationHandlerTests
{
    private static async Task<(JobPost Post, Application Application, ApplicationEvaluation Recruiters, ApplicationEvaluation Managers)>
        SeedAsync(RecruitmentDbContext db, CancellationToken ct)
    {
        JobPost post = JobPostSeed.Post("Product Owner");
        await JobPostSeed.AddAsync(db, ct, post);
        Application application = ApplicationSeed.Application(post);
        application.Status = ApplicationStatuses.Interview;
        db.Applications.Add(application);
        ApplicationEvaluation recruiters = ApplicationSeed.Evaluation(application, 4, post.RecruiterId, StaffRoles.Recruiter);
        ApplicationEvaluation managers = ApplicationSeed.Evaluation(application, 5, post.HiringManagerId);
        db.ApplicationEvaluations.AddRange(recruiters, managers);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        return (post, application, recruiters, managers);
    }

    private static Task DeleteAsync(
        RecruitmentDbContext db, ApplicationEvaluation evaluation, JobPostAccess access, CancellationToken ct) =>
        new DeleteApplicationEvaluationHandler(db).HandleAsync(new DeleteApplicationEvaluationCommand
        {
            ApplicationId = evaluation.ApplicationId,
            EvaluationId = evaluation.Id,
            Access = access,
        }, ct);

    [Fact]
    public void Carries_its_event_name() =>
        Assert.Equal(ModuleEvents.ApplicationEvaluationDeleted, DeleteApplicationEvaluationCommand.EventName);

    [Fact]
    public async Task The_author_deletes_their_evaluation_and_may_evaluate_again()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application, ApplicationEvaluation recruiters, ApplicationEvaluation managers) =
            await SeedAsync(db, ct);

        await DeleteAsync(db, recruiters, JobPostSeed.RecruiterOf(post), ct);

        await using RecruitmentDbContext read = TestDb.NewContextOnSameDb<RecruitmentDbContext>(db);
        Assert.Equal([managers.Id], await read.ApplicationEvaluations.Select(e => e.Id).ToListAsync(ct));
        await new EvaluateApplicationHandler(db, new StubCurrentUser(post.RecruiterId)).HandleAsync(new EvaluateApplicationCommand
        {
            ApplicationId = application.Id,
            Access = JobPostSeed.RecruiterOf(post),
            ActorName = "Eva Nováková",
            Rating = 3,
            Recommendation = EvaluationRecommendations.Continue,
            Comment = "Nové hodnotenie.",
        }, ct);
        Assert.Equal(2, await read.ApplicationEvaluations.CountAsync(ct));
    }

    [Fact]
    public async Task Someone_elses_evaluation_is_forbidden_and_stays()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, _, ApplicationEvaluation recruiters, ApplicationEvaluation managers) = await SeedAsync(db, ct);

        await Assert.ThrowsAsync<ForbiddenException>(() => DeleteAsync(db, managers, JobPostSeed.RecruiterOf(post), ct));
        await Assert.ThrowsAsync<ForbiddenException>(() => DeleteAsync(db, recruiters, JobPostSeed.AdminAccess, ct));

        await using RecruitmentDbContext read = TestDb.NewContextOnSameDb<RecruitmentDbContext>(db);
        Assert.Equal(2, await read.ApplicationEvaluations.CountAsync(ct));
    }

    [Fact]
    public async Task A_candidate_out_of_reach_or_an_unknown_evaluation_is_not_found()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, _, ApplicationEvaluation recruiters, _) = await SeedAsync(db, ct);
        JobPostAccess movedOff = new(recruiters.CreatedBy, All: false, Assigned: false, Managed: false);

        await Assert.ThrowsAsync<NotFoundException>(() => DeleteAsync(db, recruiters, movedOff, ct));
        recruiters.Id = Guid.NewGuid();
        await Assert.ThrowsAsync<NotFoundException>(() => DeleteAsync(db, recruiters, JobPostSeed.RecruiterOf(post), ct));
    }
}
