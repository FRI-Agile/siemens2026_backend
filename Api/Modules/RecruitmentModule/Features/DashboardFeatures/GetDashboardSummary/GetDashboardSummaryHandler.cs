using Kernel.CQRS;
using Microsoft.EntityFrameworkCore;
using RecruitmentModule.Domain;
using RecruitmentModule.Domain.Entity;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Authorization;

namespace RecruitmentModule.Features.DashboardFeatures.GetDashboardSummary;

/// <summary>
/// The head of the staff dashboard (<i>hlavný prehľad</i>): how many open job posts are within the caller's reach and
/// how many candidates they have, by status. An administrator sees the whole system, a recruiter the posts assigned to
/// them, a hiring manager the posts they are the hiring manager of (<see cref="JobPostAccess"/>).
/// </summary>
/// <remarks>
/// An open post is a published one (<see cref="JobPostQueryExtensions.Open"/>): neither drafts nor closed posts count,
/// nor their candidates. A hiring manager's counts leave out the candidates in <c>nová žiadosť</c> on the posts they
/// only manage (<see cref="JobPostAccess.SeesNewApplicationsOf"/>). The posts themselves come a page at a time from
/// <c>ListDashboardJobPosts</c>, so paging them does not count these again.
/// </remarks>
public sealed record GetDashboardSummaryQuery
{
    /// <summary>Which posts the caller may see, from their token.</summary>
    public required JobPostAccess Access { get; init; }
}

/// <summary>The counts at the head of the dashboard.</summary>
/// <param name="OpenJobPostCount">How many open posts are within the caller's reach (<i>otvorené pracovné pozície</i>).</param>
/// <param name="CandidateCount">
/// How many candidates those posts have, in any status (<i>kandidáti na otvorených pozíciách</i>); the sum of
/// <paramref name="CandidatesByStatus"/>.
/// </param>
/// <param name="CandidatesByStatus">
/// How many of them are in each status (<i>rozpis stavov</i>): every status, in the order of the hiring pipeline,
/// those with no candidate at <c>0</c>.
/// </param>
public sealed record GetDashboardSummaryResponse(
    int OpenJobPostCount, int CandidateCount, IReadOnlyList<DashboardStatusCount> CandidatesByStatus);

/// <summary>How many candidates on the open posts are in one status.</summary>
/// <param name="Status">One of the application statuses, e.g. <c>pohovor</c>.</param>
/// <param name="Count">How many candidates are in it.</param>
public sealed record DashboardStatusCount(string Status, int Count);

internal sealed class GetDashboardSummaryHandler(RecruitmentDbContext db)
    : IQueryHandler<GetDashboardSummaryQuery, GetDashboardSummaryResponse>
{
    public async Task<GetDashboardSummaryResponse> HandleAsync(GetDashboardSummaryQuery query, CancellationToken ct = default)
    {
        IQueryable<JobPost> open = db.JobPosts.AsNoTracking().Open();

        int openCount = await query.Access.Filter(open).CountAsync(ct);

        Dictionary<string, int> byStatus = await query.Access.Visible(db.Applications.AsNoTracking(), open)
            .GroupBy(a => a.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Status, g => g.Count, ct);

        // Every status in pipeline order, those with no candidate at 0, so the client colours a fixed set.
        List<DashboardStatusCount> breakdown =
            [.. ApplicationStatuses.All.Select(s => new DashboardStatusCount(s, byStatus.GetValueOrDefault(s)))];
        return new GetDashboardSummaryResponse(openCount, breakdown.Sum(s => s.Count), breakdown);
    }
}
