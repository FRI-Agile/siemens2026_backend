using System.ComponentModel.DataAnnotations;
using Kernel.CQRS;
using Kernel.Exceptions;
using Microsoft.EntityFrameworkCore;
using RecruitmentModule.Domain;
using RecruitmentModule.Domain.Entity;
using RecruitmentModule.Features.ApplicationFeatures.GetApplicationEvaluations;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Authorization;

namespace RecruitmentModule.Features.ApplicationFeatures.UpdateApplicationEvaluation;

/// <summary>
/// A staff member changes their own evaluation of a candidate (<i>upraviť moje hodnotenie</i>): the mark, the
/// recommendation and the written evaluation. Nobody changes someone else's, an administrator included. The author's
/// name and role stay as they were when it was written; the audit trigger stamps <c>updated_at</c> and <c>version</c>.
/// </summary>
public sealed record UpdateApplicationEvaluationCommand : ICommand
{
    /// <inheritdoc />
    public static string EventName => ModuleEvents.ApplicationEvaluationUpdated;

    /// <summary>The evaluated candidate, from the route.</summary>
    public Guid ApplicationId { get; init; }

    /// <summary>The evaluation to change, from the route.</summary>
    public Guid EvaluationId { get; init; }

    /// <summary>Which posts the caller reaches, and who they are, from their token.</summary>
    public required JobPostAccess Access { get; init; }

    /// <summary>The mark: a whole number from 1 (lowest) to 5 (highest).</summary>
    [Range(1, 5)]
    public short Rating { get; init; }

    /// <summary>Whether to take the candidate to the next round.</summary>
    [Required]
    [AllowedValues(EvaluationRecommendations.Continue, EvaluationRecommendations.DoNotContinue)]
    public string Recommendation { get; init; } = string.Empty;

    /// <summary>The written evaluation.</summary>
    [Required, StringLength(2000)]
    public string Comment { get; init; } = string.Empty;

    /// <summary>The optimistic-locking version the caller last read.</summary>
    [Range(1, short.MaxValue)]
    public short Version { get; init; }
}

internal sealed class UpdateApplicationEvaluationHandler(RecruitmentDbContext db)
    : ICommandHandler<UpdateApplicationEvaluationCommand, ApplicationEvaluationItem>
{
    public async Task<ApplicationEvaluationItem> HandleAsync(
        UpdateApplicationEvaluationCommand command, CancellationToken ct = default)
    {
        // Only a candidate in the caller's reach, as the candidate detail: any other answers 404.
        await db.RequireReachableApplicationAsync(command.ApplicationId, command.Access, ct);

        ApplicationEvaluation evaluation = await db.ApplicationEvaluations
            .Where(e => e.Id == command.EvaluationId && e.ApplicationId == command.ApplicationId)
            .SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException("Hodnotenie neexistuje.");

        // The caller sees every evaluation of the candidate, so another's is no secret: it is refused, not hidden.
        if (evaluation.CreatedBy != command.Access.StaffId)
            throw new ForbiddenException("Upraviť môžete iba svoje hodnotenie.");

        // The save then updates only `WHERE version = <the caller's>`, so an evaluation changed since the caller read it
        // is a 409.
        db.Entry(evaluation).Property(e => e.Version).OriginalValue = command.Version;

        evaluation.Rating = command.Rating;
        evaluation.Recommendation = command.Recommendation;
        evaluation.Comment = command.Comment.Trim();
        // Always written, so the save always runs its `WHERE version = …`: a stale request that happens to repeat the
        // stored values is a 409 too, instead of a silent no-op that EF Core would skip.
        db.Entry(evaluation).Property(e => e.Comment).IsModified = true;

        await db.SaveChangesAsync(ct);

        return ApplicationEvaluationItem.Of(evaluation, command.Access.StaffId);
    }
}
