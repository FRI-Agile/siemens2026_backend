using System.ComponentModel.DataAnnotations;
using Kernel.CQRS;
using Microsoft.EntityFrameworkCore;
using RecruitmentModule.Domain;
using RecruitmentModule.Domain.Entity;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Authorization;

namespace RecruitmentModule.Features.DashboardFeatures.ListDashboardJobPosts;

/// <summary>
/// One page of the open job posts on the staff dashboard (<i>obsadzovanie otvorených pozícií</i>), newest first, each with
/// how far it is filled and who was hired. The same reach and the same open posts as <c>GetDashboardSummary</c>
/// (<see cref="JobPostAccess"/>, <see cref="JobPostQueryExtensions.Open"/>).
/// The attributes are the rules, which the query validation decorator enforces.
/// </summary>
public sealed record ListDashboardJobPostsQuery
{
    /// <summary>The page size when the caller names none.</summary>
    public const int DefaultLimit = 20;

    /// <summary>The largest page size.</summary>
    public const int MaxLimit = 100;

    /// <summary>Which posts the caller may see, from their token.</summary>
    public required JobPostAccess Access { get; init; }

    /// <summary>How many open posts to skip.</summary>
    [Range(0, int.MaxValue, ErrorMessage = "Hodnota musí byť aspoň 0.")]
    public int Offset { get; init; }

    /// <summary>How many open posts to return, 1 to <see cref="MaxLimit"/>.</summary>
    [Range(1, MaxLimit)]
    public int Limit { get; init; } = DefaultLimit;
}

/// <summary>A page of the open posts and how many there are in total.</summary>
/// <param name="Total">How many open posts are within the caller's reach, across all pages.</param>
public sealed record ListDashboardJobPostsResponse(
    IReadOnlyList<DashboardJobPost> Items, int Total, int Offset, int Limit);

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

internal sealed class ListDashboardJobPostsHandler(RecruitmentDbContext db)
    : IQueryHandler<ListDashboardJobPostsQuery, ListDashboardJobPostsResponse>
{
    public async Task<ListDashboardJobPostsResponse> HandleAsync(ListDashboardJobPostsQuery query, CancellationToken ct = default)
    {
        IQueryable<JobPost> open = db.JobPosts.AsNoTracking().Open();
        IQueryable<JobPost> reached = query.Access.Filter(open);

        int total = await reached.CountAsync(ct);

        // A v7 id is only ordered to the millisecond, so it breaks ties; being unique, it keeps the order total, which
        // offset pages need to neither repeat nor skip a post.
        var posts = await reached
            .OrderByDescending(p => p.CreatedAt)
            .ThenByDescending(p => p.Id)
            .Skip(query.Offset)
            .Take(query.Limit)
            .Select(p => new { p.Id, p.Title, p.Location, p.EmploymentType, p.OpenPositions })
            .ToListAsync(ct);
        List<Guid> pageIds = [.. posts.Select(p => p.Id)];

        // Only the page's posts; a hire is never in nová žiadosť, so a hiring manager sees every one of their posts'.
        var hires = await query.Access.Visible(db.Applications.AsNoTracking(), open)
            .Where(a => a.Status == ApplicationStatuses.Hired && pageIds.Contains(a.JobPostId))
            .SortedBy(ApplicationSorts.LastName)
            .Select(a => new { a.JobPostId, Hire = new DashboardHire(a.Id, a.FirstName, a.LastName) })
            .ToListAsync(ct);
        ILookup<Guid, DashboardHire> hiresByPost = hires.ToLookup(h => h.JobPostId, h => h.Hire);

        List<DashboardJobPost> items = [.. posts.Select(p =>
        {
            List<DashboardHire> postHires = [.. hiresByPost[p.Id]];
            return new DashboardJobPost(
                p.Id, p.Title, p.Location, p.EmploymentType, p.OpenPositions, postHires.Count,
                Math.Max(0, p.OpenPositions - postHires.Count), postHires);
        })];

        return new ListDashboardJobPostsResponse(items, total, query.Offset, query.Limit);
    }
}
