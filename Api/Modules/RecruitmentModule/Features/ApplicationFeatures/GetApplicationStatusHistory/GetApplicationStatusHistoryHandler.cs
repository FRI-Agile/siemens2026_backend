using Kernel.CQRS;
using Kernel.Exceptions;
using Microsoft.EntityFrameworkCore;
using RecruitmentModule.Domain;
using RecruitmentModule.Domain.Entity;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Authorization;

namespace RecruitmentModule.Features.ApplicationFeatures.GetApplicationStatusHistory;

/// <summary>
/// A recruiter, a hiring manager or an administrator reads a candidate's status history (<i>história stavu</i>): from which state to
/// which the candidate moved, when, and who moved them, by name and role; an administrator's corrections included.
/// </summary>
public sealed record GetApplicationStatusHistoryQuery
{
    /// <summary>From the route.</summary>
    public Guid ApplicationId { get; init; }

    /// <summary>Which posts' candidates the caller reaches, from their token; any other candidate answers <c>404</c>.</summary>
    public required JobPostAccess Access { get; init; }
}

/// <summary>A candidate's status history.</summary>
/// <param name="ApplicationId">The candidate.</param>
/// <param name="Status">The state the candidate is in now.</param>
/// <param name="Items">Every move, oldest first; empty when the candidate has not moved yet (<i>Zatiaľ bez zmien stavu</i>).</param>
public sealed record GetApplicationStatusHistoryResponse(
    Guid ApplicationId, string Status, IReadOnlyList<ApplicationStatusChangeItem> Items);

/// <summary>One move of a candidate.</summary>
/// <param name="FromStatus">The state left, e.g. <c>predvýber</c>.</param>
/// <param name="ToStatus">The state entered, e.g. <c>pohovor</c>.</param>
/// <param name="ChangedAt">When the move was made.</param>
/// <param name="ChangedBy">The Entra object id of the staff member who made it.</param>
/// <param name="ChangedByName">Their name at the time, e.g. <c>Peter Kováč</c>.</param>
/// <param name="ChangedByRole">
/// The role (<i>pozícia</i>) they made it in: <c>Admin</c>, <c>HiringManager</c> or <c>Recruiter</c>.
/// </param>
/// <param name="IsCorrection">
/// <c>true</c> when an administrator corrected a wrongly recorded status rather than moved the candidate along the
/// process; such a change need not be a move the process has.
/// </param>
public sealed record ApplicationStatusChangeItem(
    Guid Id,
    string FromStatus,
    string ToStatus,
    DateTimeOffset ChangedAt,
    Guid ChangedBy,
    string ChangedByName,
    string ChangedByRole,
    bool IsCorrection)
{
    internal static ApplicationStatusChangeItem Of(ApplicationStatusChange c) =>
        new(c.Id, c.FromStatus, c.ToStatus, c.CreatedAt, c.CreatedBy, c.CreatedByName, c.CreatedByRole, c.IsCorrection);
}

internal sealed class GetApplicationStatusHistoryHandler(RecruitmentDbContext db)
    : IQueryHandler<GetApplicationStatusHistoryQuery, GetApplicationStatusHistoryResponse>
{
    public async Task<GetApplicationStatusHistoryResponse> HandleAsync(
        GetApplicationStatusHistoryQuery query, CancellationToken ct = default)
    {
        // Only through a post in the caller's reach, as the candidate detail: any other candidate answers like one that
        // does not exist.
        var found = await db.Applications.AsNoTracking()
            .Where(a => a.Id == query.ApplicationId)
            .Join(query.Access.Filter(db.JobPosts), a => a.JobPostId, p => p.Id,
                (a, p) => new { a.Status, p.RecruiterId })
            .SingleOrDefaultAsync(ct);

        // A hiring manager does not see a candidate the recruiter has not screened yet, so it answers the same 404.
        if (found is null
            || (found.Status == ApplicationStatuses.New && !query.Access.SeesNewApplicationsOf(found.RecruiterId)))
            throw new NotFoundException("Kandidát neexistuje.");

        List<ApplicationStatusChangeItem> items = await db.ApplicationStatusHistory.AsNoTracking()
            .Where(c => c.ApplicationId == query.ApplicationId)
            .OrderBy(c => c.CreatedAt)
            .ThenBy(c => c.Id)
            .Select(c => new ApplicationStatusChangeItem(
                c.Id, c.FromStatus, c.ToStatus, c.CreatedAt, c.CreatedBy, c.CreatedByName, c.CreatedByRole, c.IsCorrection))
            .ToListAsync(ct);

        return new GetApplicationStatusHistoryResponse(query.ApplicationId, found.Status, items);
    }
}
