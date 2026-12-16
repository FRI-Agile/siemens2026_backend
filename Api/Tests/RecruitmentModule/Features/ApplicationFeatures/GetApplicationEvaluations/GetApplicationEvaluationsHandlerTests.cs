using Kernel.Auth;
using Kernel.Exceptions;
using RecruitmentModule.Domain;
using RecruitmentModule.Domain.Entity;
using RecruitmentModule.Features.ApplicationFeatures.GetApplicationEvaluations;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Authorization;
using Tests.RecruitmentModule.Features.JobPostFeatures;
using Tests.RecruitmentModule.Infrastructure;
using Tests.Shared;

namespace Tests.RecruitmentModule.Features.ApplicationFeatures.GetApplicationEvaluations;

/// <summary>
/// A candidate's evaluations: every one, whoever wrote it, oldest first, with its author's name and role, the
/// recommendation and the comment, and the average of the marks rounded to one decimal; none and no average for a
/// candidate not evaluated yet. The reach is the candidate detail's.
/// </summary>
public class GetApplicationEvaluationsHandlerTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    private static async Task<(JobPost Post, Application Application)> SeedAsync(
        RecruitmentDbContext db, CancellationToken ct, string status = ApplicationStatuses.Screening)
    {
        JobPost post = JobPostSeed.Post("Product Owner");
        await JobPostSeed.AddAsync(db, ct, post);
        Application application = ApplicationSeed.Application(post);
        application.Status = status;
        db.Applications.Add(application);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        return (post, application);
    }

    private static async Task EvaluateAsync(
        RecruitmentDbContext db, CancellationToken ct, params ApplicationEvaluation[] evaluations)
    {
        for (int i = 0; i < evaluations.Length; i++)
            evaluations[i].CreatedAt = Start.AddHours(i);
        db.ApplicationEvaluations.AddRange(evaluations);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
    }

    private static Task<GetApplicationEvaluationsResponse> ReadAsync(
        RecruitmentDbContext db, Application application, JobPostAccess access, CancellationToken ct) =>
        new GetApplicationEvaluationsHandler(db).HandleAsync(
            new GetApplicationEvaluationsQuery { ApplicationId = application.Id, Access = access }, ct);

    [Fact]
    public async Task Lists_every_evaluation_oldest_first_with_the_rounded_average()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application) = await SeedAsync(db, ct);
        await EvaluateAsync(db, ct,
            ApplicationSeed.Evaluation(application, 4, post.RecruiterId, StaffRoles.Recruiter, "Eva Nováková",
                EvaluationRecommendations.Continue, "Má skúsenosť s prioritizáciou backlogu."),
            ApplicationSeed.Evaluation(application, 5, post.HiringManagerId, StaffRoles.HiringManager, "Peter Horváth",
                EvaluationRecommendations.DoNotContinue, "Jasne vysvetlil, ako prepája potreby."));

        GetApplicationEvaluationsResponse response = await ReadAsync(db, application, JobPostSeed.RecruiterOf(post), ct);

        Assert.Equal((application.Id, (decimal?)4.5m, 2), (response.ApplicationId, response.AverageRating, response.Count));
        Assert.Equal(
            [
                ("Eva Nováková", StaffRoles.Recruiter, (short)4, EvaluationRecommendations.Continue,
                    "Má skúsenosť s prioritizáciou backlogu.", Start, true),
                ("Peter Horváth", StaffRoles.HiringManager, (short)5, EvaluationRecommendations.DoNotContinue,
                    "Jasne vysvetlil, ako prepája potreby.", Start.AddHours(1), false),
            ],
            response.Items.Select(i =>
                (i.CreatedByName, i.CreatedByRole, i.Rating, i.Recommendation, i.Comment, i.CreatedAt, i.IsMine)));
    }

    [Theory]
    [InlineData(new short[] { 4, 5, 4, 4 }, 4.3)] // 4.25: a half rounds up
    [InlineData(new short[] { 3, 4, 4 }, 3.7)] // 3.666…
    [InlineData(new short[] { 1, 2 }, 1.5)]
    [InlineData(new short[] { 5 }, 5.0)]
    public async Task The_average_is_rounded_to_one_decimal(short[] ratings, double expected)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (_, Application application) = await SeedAsync(db, ct);
        await EvaluateAsync(db, ct, [.. ratings.Select(r => ApplicationSeed.Evaluation(application, r))]);

        GetApplicationEvaluationsResponse response = await ReadAsync(db, application, JobPostSeed.AdminAccess, ct);

        Assert.Equal((decimal)expected, response.AverageRating);
    }

    [Fact]
    public async Task A_candidate_not_evaluated_yet_has_no_evaluations_and_no_average()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application) = await SeedAsync(db, ct);

        GetApplicationEvaluationsResponse response = await ReadAsync(db, application, JobPostSeed.ManagerOf(post), ct);

        Assert.Equal(((decimal?)null, 0), (response.AverageRating, response.Count));
        Assert.Empty(response.Items);
    }

    [Fact]
    public async Task Only_the_evaluations_of_this_candidate()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (_, Application application) = await SeedAsync(db, ct);
        (_, Application other) = await SeedAsync(db, ct);
        await EvaluateAsync(db, ct, ApplicationSeed.Evaluation(application, 2), ApplicationSeed.Evaluation(other, 5));

        GetApplicationEvaluationsResponse response = await ReadAsync(db, application, JobPostSeed.AdminAccess, ct);

        Assert.Equal(((decimal?)2.0m, 1), (response.AverageRating, response.Count));
    }

    [Fact]
    public async Task Another_recruiters_or_hiring_managers_candidate_is_not_found()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (_, Application application) = await SeedAsync(db, ct);

        await Assert.ThrowsAsync<NotFoundException>(() => ReadAsync(
            db, application, new JobPostAccess(Guid.NewGuid(), All: false, Assigned: true, Managed: false), ct));
        await Assert.ThrowsAsync<NotFoundException>(() => ReadAsync(
            db, application, new JobPostAccess(Guid.NewGuid(), All: false, Assigned: false, Managed: true), ct));
    }

    [Fact]
    public async Task A_new_candidate_is_not_found_for_the_hiring_manager()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application) = await SeedAsync(db, ct, ApplicationStatuses.New);

        await Assert.ThrowsAsync<NotFoundException>(() => ReadAsync(db, application, JobPostSeed.ManagerOf(post), ct));
        Assert.Empty((await ReadAsync(db, application, JobPostSeed.RecruiterOf(post), ct)).Items);
    }
}
