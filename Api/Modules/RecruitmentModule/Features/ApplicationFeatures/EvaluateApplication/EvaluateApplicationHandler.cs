using System.ComponentModel.DataAnnotations;
using Kernel.Auth;
using Kernel.CQRS;
using Kernel.Exceptions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using RecruitmentModule.Domain;
using RecruitmentModule.Domain.Entity;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Authorization;

namespace RecruitmentModule.Features.ApplicationFeatures.EvaluateApplication;

/// <summary>
/// A staff member evaluates a candidate (<i>pridať hodnotenie</i>): a mark from 1 (lowest) to 5 (highest), whether they
/// recommend the candidate for the next round, and a written evaluation. An administrator evaluates on any post, a
/// recruiter or a hiring manager only on the posts that are theirs. Each staff member evaluates a candidate at most once.
/// The evaluation is stored with its author, by name and role, and when it was written.
/// </summary>
public sealed record EvaluateApplicationCommand : ICommand
{
    /// <inheritdoc />
    public static string EventName => ModuleEvents.ApplicationEvaluated;

    /// <summary>The candidate to evaluate, from the route.</summary>
    public Guid ApplicationId { get; init; }

    /// <summary>Which posts the caller reaches and in which roles, from their token.</summary>
    public required JobPostAccess Access { get; init; }

    /// <summary>The caller's display name from their token, copied into the evaluation.</summary>
    public required string ActorName { get; init; }

    /// <summary>The mark: a whole number from 1 (lowest) to 5 (highest), nothing in between or outside.</summary>
    [Range(1, 5)]
    public short Rating { get; init; }

    /// <summary>Whether to take the candidate to the next round.</summary>
    [Required]
    [AllowedValues(EvaluationRecommendations.Continue, EvaluationRecommendations.DoNotContinue)]
    public string Recommendation { get; init; } = string.Empty;

    /// <summary>The written evaluation.</summary>
    [Required, StringLength(2000)]
    public string Comment { get; init; } = string.Empty;
}

/// <summary>The stored evaluation.</summary>
/// <param name="ApplicationId">The evaluated candidate.</param>
/// <param name="Rating">The mark, 1 (lowest) to 5 (highest).</param>
/// <param name="Recommendation"><c>odporúčam pokračovať</c> or <c>neodporúčam pokračovať</c>.</param>
/// <param name="Comment">The written evaluation, trimmed.</param>
/// <param name="CreatedAt">When it was written.</param>
/// <param name="CreatedBy">The Entra object id of its author.</param>
/// <param name="CreatedByName">Their name at the time, e.g. <c>Peter Kováč</c>.</param>
/// <param name="CreatedByRole">
/// The role (<i>pozícia</i>) they wrote it in: <c>Admin</c>, <c>HiringManager</c> or <c>Recruiter</c>.
/// </param>
/// <param name="UpdatedAt">When it was last changed; <c>null</c> for a new one.</param>
/// <param name="Version">The optimistic-locking version a later change must carry; <c>1</c> for a new one.</param>
public sealed record EvaluateApplicationResponse(
    Guid Id,
    Guid ApplicationId,
    short Rating,
    string Recommendation,
    string Comment,
    DateTimeOffset CreatedAt,
    Guid CreatedBy,
    string CreatedByName,
    string CreatedByRole,
    DateTimeOffset? UpdatedAt,
    short Version);

internal sealed class EvaluateApplicationHandler(RecruitmentDbContext db, ICurrentUser currentUser)
    : ICommandHandler<EvaluateApplicationCommand, EvaluateApplicationResponse>
{
    private const string UniqueViolation = "23505";

    public async Task<EvaluateApplicationResponse> HandleAsync(
        EvaluateApplicationCommand command, CancellationToken ct = default)
    {
        // Only a candidate in the caller's reach, as the candidate detail: any other answers 404.
        ReachedApplication found = await db.RequireReachableApplicationAsync(command.ApplicationId, command.Access, ct);

        // The role the caller evaluates in on this post; the filter above leaves at least one. Each staff member holds
        // one role, so the order only matters for a token with several: Admin, then Recruiter, then HiringManager.
        string role = command.Access.RolesOn(found.RecruiterId, found.HiringManagerId).First();

        // One evaluation per staff member and candidate: read first for a clean 409; the unique index settles a race.
        Guid caller = currentUser.RequireId();
        if (await db.ApplicationEvaluations.AnyAsync(
                e => e.ApplicationId == command.ApplicationId && e.CreatedBy == caller, ct))
            throw AlreadyEvaluated();

        ApplicationEvaluation evaluation = new()
        {
            Id = Guid.CreateVersion7(),
            ApplicationId = command.ApplicationId,
            Rating = command.Rating,
            Recommendation = command.Recommendation,
            Comment = command.Comment.Trim(),
            CreatedBy = caller,
            CreatedByName = command.ActorName,
            CreatedByRole = role,
        };
        db.ApplicationEvaluations.Add(evaluation);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException
                                          {
                                              SqlState: UniqueViolation,
                                              ConstraintName: "uq_application_evaluation_application_id_created_by",
                                          })
        {
            db.ChangeTracker.Clear();
            throw AlreadyEvaluated();
        }

        return new EvaluateApplicationResponse(
            evaluation.Id, evaluation.ApplicationId, evaluation.Rating, evaluation.Recommendation, evaluation.Comment,
            evaluation.CreatedAt, evaluation.CreatedBy, evaluation.CreatedByName, evaluation.CreatedByRole,
            evaluation.UpdatedAt, evaluation.Version);
    }

    private static ConflictException AlreadyEvaluated() => new("Tohto kandidáta ste už hodnotili.");
}
