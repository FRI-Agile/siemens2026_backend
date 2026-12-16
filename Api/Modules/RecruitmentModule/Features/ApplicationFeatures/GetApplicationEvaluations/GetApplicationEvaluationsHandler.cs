using Kernel.CQRS;
using Kernel.Exceptions;
using Microsoft.EntityFrameworkCore;
using RecruitmentModule.Domain;
using RecruitmentModule.Domain.Entity;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Authorization;

namespace RecruitmentModule.Features.ApplicationFeatures.GetApplicationEvaluations;

/// <summary>
/// A recruiter, a hiring manager or an administrator reads a candidate's evaluations (<i>hodnotenia kandidáta</i>):
/// every one, whoever wrote it, with its mark, recommendation and written evaluation and its author's name and role, and
/// the average of the marks.
/// </summary>
public sealed record GetApplicationEvaluationsQuery
{
    /// <summary>From the route.</summary>
    public Guid ApplicationId { get; init; }

    /// <summary>Which posts' candidates the caller reaches, from their token; any other candidate answers <c>404</c>.</summary>
    public required JobPostAccess Access { get; init; }
}

/// <summary>A candidate's evaluations.</summary>
/// <param name="ApplicationId">The candidate.</param>
/// <param name="AverageRating">
/// The average of every evaluator's mark, rounded to one decimal place (a half up, e.g. <c>4.5</c>); <c>null</c> when the
/// candidate has not been evaluated yet (<i>Kandidát zatiaľ nebol hodnotený</i>).
/// </param>
/// <param name="Count">How many evaluations there are.</param>
/// <param name="Items">Every evaluation, oldest first; empty when there is none.</param>
public sealed record GetApplicationEvaluationsResponse(
    Guid ApplicationId, decimal? AverageRating, int Count, IReadOnlyList<ApplicationEvaluationItem> Items);

/// <summary>One evaluation of a candidate.</summary>
/// <param name="Rating">The mark, 1 (lowest) to 5 (highest).</param>
/// <param name="Recommendation"><c>odporúčam pokračovať</c> or <c>neodporúčam pokračovať</c>.</param>
/// <param name="Comment">The written evaluation (<i>slovné hodnotenie</i>).</param>
/// <param name="CreatedAt">When it was written.</param>
/// <param name="CreatedBy">The Entra object id of its author.</param>
/// <param name="CreatedByName">Their name at the time, e.g. <c>Peter Horváth</c>.</param>
/// <param name="CreatedByRole">
/// The role (<i>pozícia</i>) they wrote it in: <c>Admin</c>, <c>HiringManager</c> or <c>Recruiter</c>.
/// </param>
/// <param name="UpdatedAt">When its author last changed it; <c>null</c> when never.</param>
/// <param name="Version">The optimistic-locking version a change must carry.</param>
/// <param name="IsMine">Whether the caller wrote it, so the client can mark it (<i>vy</i>).</param>
public sealed record ApplicationEvaluationItem(
    Guid Id,
    short Rating,
    string Recommendation,
    string Comment,
    DateTimeOffset CreatedAt,
    Guid CreatedBy,
    string CreatedByName,
    string CreatedByRole,
    DateTimeOffset? UpdatedAt,
    short Version,
    bool IsMine)
{
    internal static ApplicationEvaluationItem Of(ApplicationEvaluation e, Guid caller) =>
        new(e.Id, e.Rating, e.Recommendation, e.Comment, e.CreatedAt, e.CreatedBy, e.CreatedByName, e.CreatedByRole,
            e.UpdatedAt, e.Version, e.CreatedBy == caller);
}

internal sealed class GetApplicationEvaluationsHandler(RecruitmentDbContext db)
    : IQueryHandler<GetApplicationEvaluationsQuery, GetApplicationEvaluationsResponse>
{
    public async Task<GetApplicationEvaluationsResponse> HandleAsync(
        GetApplicationEvaluationsQuery query, CancellationToken ct = default)
    {
        // Only a candidate in the caller's reach, as the candidate detail: any other answers 404.
        await db.RequireReachableApplicationAsync(query.ApplicationId, query.Access, ct);

        Guid me = query.Access.StaffId;
        List<ApplicationEvaluationItem> items = await db.ApplicationEvaluations.AsNoTracking()
            .Where(e => e.ApplicationId == query.ApplicationId)
            .OrderBy(e => e.CreatedAt)
            .ThenBy(e => e.Id)
            .Select(e => new ApplicationEvaluationItem(
                e.Id, e.Rating, e.Recommendation, e.Comment, e.CreatedAt, e.CreatedBy, e.CreatedByName,
                e.CreatedByRole, e.UpdatedAt, e.Version, e.CreatedBy == me))
            .ToListAsync(ct);

        decimal? average = items.Count > 0 ? items.Average(i => (decimal)i.Rating) : null;
        return new GetApplicationEvaluationsResponse(
            query.ApplicationId, EvaluationRatings.RoundAverage(average), items.Count, items);
    }
}
