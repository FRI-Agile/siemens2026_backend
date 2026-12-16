using Kernel.Exceptions;
using Microsoft.EntityFrameworkCore;
using RecruitmentModule.Domain;

namespace RecruitmentModule.Infrastructure.Authorization;

/// <summary>The post of a candidate the caller reaches: its recruiter and hiring manager, for the roles on it.</summary>
/// <param name="RecruiterId">The post's recruiter.</param>
/// <param name="HiringManagerId">The post's hiring manager.</param>
internal sealed record ReachedApplication(Guid RecruiterId, Guid HiringManagerId);

/// <summary>Whether a staff member reaches one candidate, as the candidate detail decides it.</summary>
internal static class ApplicationReach
{
    /// <summary>
    /// The post of candidate <paramref name="applicationId"/>, if <paramref name="access"/> reaches it
    /// (<see cref="JobPostAccess.Filter"/>): an administrator on any post, a recruiter on the posts assigned to them, a
    /// hiring manager on the posts they are the hiring manager of, and not in <c>nová žiadosť</c>, which a hiring manager
    /// does not see yet.
    /// </summary>
    /// <exception cref="NotFoundException">
    /// Any other candidate, answered like one that does not exist, so its existence is not disclosed.
    /// </exception>
    public static async Task<ReachedApplication> RequireReachableApplicationAsync(
        this RecruitmentDbContext db, Guid applicationId, JobPostAccess access, CancellationToken ct)
    {
        var found = await db.Applications.AsNoTracking()
            .Where(a => a.Id == applicationId)
            .Join(access.Filter(db.JobPosts), a => a.JobPostId, p => p.Id,
                (a, p) => new { a.Status, p.RecruiterId, p.HiringManagerId })
            .SingleOrDefaultAsync(ct);

        if (found is null
            || (found.Status == ApplicationStatuses.New && !access.SeesNewApplicationsOf(found.RecruiterId)))
            throw new NotFoundException("Kandidát neexistuje.");

        return new ReachedApplication(found.RecruiterId, found.HiringManagerId);
    }
}
