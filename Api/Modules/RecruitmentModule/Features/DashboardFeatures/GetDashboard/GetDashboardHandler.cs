using Kernel.CQRS;
using Microsoft.EntityFrameworkCore;
using RecruitmentModule.Domain;
using RecruitmentModule.Domain.Entity;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Authorization;

namespace RecruitmentModule.Features.DashboardFeatures.GetDashboard;

/// <summary>
/// The staff dashboard (<i>hlavný prehľad</i>): the open job posts within the caller's reach, the candidates on them by
/// status, and how far each post is filled. An administrator sees the whole system, a recruiter the posts assigned to
/// them, a hiring manager the posts they are the hiring manager of (<see cref="JobPostAccess"/>).
/// </summary>
/// <remarks>
/// An open post is a <c>published</c> one: drafts are not open yet and closed posts no longer are, so neither they nor
/// their candidates count. A hiring manager's counts leave out the candidates in <c>nová žiadosť</c> on the posts they
/// only manage (<see cref="JobPostAccess.SeesNewApplicationsOf"/>).
/// </remarks>
public sealed record GetDashboardQuery
{
    /// <summary>Which posts the caller may see, from their token.</summary>
    public required JobPostAccess Access { get; init; }
}

/// <summary>The dashboard of the caller's open job posts.</summary>
/// <param name="OpenJobPostCount">How many open posts are within the caller's reach (<i>otvorené pracovné pozície</i>).</param>
/// <param name="CandidateCount">
/// How many candidates those posts have, in any status (<i>kandidáti na otvorených pozíciách</i>); the sum of
/// <paramref name="CandidatesByStatus"/>.
/// </param>
/// <param name="CandidatesByStatus">
/// How many of them are in each status (<i>rozpis stavov</i>): every status, in the order of the hiring pipeline,
/// those with no candidate at <c>0</c>.
/// </param>
/// <param name="OpenJobPosts">Every open post, newest first, with how far it is filled.</param>
public sealed record GetDashboardResponse(
    int OpenJobPostCount,
    int CandidateCount,
    IReadOnlyList<DashboardStatusCount> CandidatesByStatus,
    IReadOnlyList<DashboardJobPost> OpenJobPosts);

/// <summary>How many candidates on the open posts are in one status.</summary>
/// <param name="Status">One of the application statuses, e.g. <c>pohovor</c>.</param>
/// <param name="Count">How many candidates are in it.</param>
public sealed record DashboardStatusCount(string Status, int Count);

/// <summary>An open job post and how far it is filled (<i>obsadenie</i>).</summary>
/// <param name="Id">The post, for its detail.</param>
/// <param name="EmploymentType">The form of employment, e.g. <c>full_time</c> (TPP).</param>
/// <param name="OpenPositions">How many people the post hires (<i>kapacita</i>).</param>
/// <param name="FilledPositions">
/// How many places are taken: the candidates in <c>prijatý</c>, as many as <paramref name="Hires"/>. A candidate in
/// <c>ponuka</c> does not count until they accept. It may exceed <paramref name="OpenPositions"/>.
/// </param>
/// <param name="RemainingPositions">
/// How many places are left to fill (<i>zostáva obsadiť</i>): <paramref name="OpenPositions"/> less
/// <paramref name="FilledPositions"/>, never below <c>0</c>; <c>0</c> means the capacity is filled.
/// </param>
/// <param name="Hires">The candidates who fill it (<i>prijatí kandidáti</i>), by last name from A to Z; empty when none.</param>
public sealed record DashboardJobPost(
    Guid Id,
    string Title,
    string Location,
    string EmploymentType,
    int OpenPositions,
    int FilledPositions,
    int RemainingPositions,
    IReadOnlyList<DashboardHire> Hires);

/// <summary>A candidate hired (<c>prijatý</c>) on an open post, filling one of its places.</summary>
/// <param name="Id">The application, for the candidate detail.</param>
public sealed record DashboardHire(Guid Id, string FirstName, string LastName);

internal sealed class GetDashboardHandler(RecruitmentDbContext db) : IQueryHandler<GetDashboardQuery, GetDashboardResponse>
{
    /// <summary>Every application status, in the order of the hiring pipeline, which the breakdown keeps.</summary>
    private static readonly IReadOnlyList<string> Pipeline =
    [
        ApplicationStatuses.New, ApplicationStatuses.Screening, ApplicationStatuses.Interview, ApplicationStatuses.Offer,
        ApplicationStatuses.Hired, ApplicationStatuses.Rejected,
    ];

    public async Task<GetDashboardResponse> HandleAsync(GetDashboardQuery query, CancellationToken ct = default)
    {
        IQueryable<JobPost> open = db.JobPosts.AsNoTracking().Where(p => p.Status == JobPostStatuses.Published);

        var posts = await query.Access.Filter(open)
            .OrderByDescending(p => p.CreatedAt)
            .ThenByDescending(p => p.Id)
            .Select(p => new { p.Id, p.Title, p.Location, p.EmploymentType, p.OpenPositions })
            .ToListAsync(ct);

        IQueryable<Application> candidates = query.Access.Visible(db.Applications.AsNoTracking(), open);

        Dictionary<string, int> byStatus = await candidates
            .GroupBy(a => a.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Status, g => g.Count, ct);

        var hires = await candidates
            .Where(a => a.Status == ApplicationStatuses.Hired)
            .SortedBy(ApplicationSorts.LastName)
            .Select(a => new { a.JobPostId, Hire = new DashboardHire(a.Id, a.FirstName, a.LastName) })
            .ToListAsync(ct);
        ILookup<Guid, DashboardHire> hiresByPost = hires.ToLookup(h => h.JobPostId, h => h.Hire);

        List<DashboardStatusCount> breakdown = [.. Pipeline.Select(s => new DashboardStatusCount(s, byStatus.GetValueOrDefault(s)))];

        List<DashboardJobPost> items = [.. posts.Select(p =>
        {
            List<DashboardHire> postHires = [.. hiresByPost[p.Id]];
            return new DashboardJobPost(
                p.Id, p.Title, p.Location, p.EmploymentType, p.OpenPositions, postHires.Count,
                Math.Max(0, p.OpenPositions - postHires.Count), postHires);
        })];

        return new GetDashboardResponse(posts.Count, breakdown.Sum(s => s.Count), breakdown, items);
    }
}
