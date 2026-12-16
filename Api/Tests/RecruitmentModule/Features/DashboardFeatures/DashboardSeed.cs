using RecruitmentModule.Domain.Entity;
using RecruitmentModule.Infrastructure;
using Tests.RecruitmentModule.Features.JobPostFeatures;
using Tests.RecruitmentModule.Infrastructure;

namespace Tests.RecruitmentModule.Features.DashboardFeatures;

/// <summary>Job posts with candidates in given statuses, for the dashboard features' tests.</summary>
internal static class DashboardSeed
{
    /// <summary>Stores <paramref name="post"/> and one candidate per entry of <paramref name="candidates"/>.</summary>
    public static async Task<JobPost> AddAsync(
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
}
