using Kernel.CQRS;
using Kernel.Exceptions;
using Microsoft.EntityFrameworkCore;
using RecruitmentModule.Domain;
using RecruitmentModule.Domain.Entity;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Authorization;

namespace RecruitmentModule.Features.ApplicationFeatures.DeleteApplicationEvaluation;

/// <summary>
/// A staff member deletes their own evaluation of a candidate (<i>odstrániť moje hodnotenie</i>). Nobody deletes someone
/// else's, an administrator included. The row goes, so its author may then evaluate the candidate again.
/// </summary>
public sealed record DeleteApplicationEvaluationCommand : ICommand
{
    /// <inheritdoc />
    public static string EventName => ModuleEvents.ApplicationEvaluationDeleted;

    /// <summary>The evaluated candidate, from the route.</summary>
    public Guid ApplicationId { get; init; }

    /// <summary>The evaluation to delete, from the route.</summary>
    public Guid EvaluationId { get; init; }

    /// <summary>Which posts the caller reaches, and who they are, from their token.</summary>
    public required JobPostAccess Access { get; init; }
}

internal sealed class DeleteApplicationEvaluationHandler(RecruitmentDbContext db)
    : ICommandHandler<DeleteApplicationEvaluationCommand>
{
    public async Task HandleAsync(DeleteApplicationEvaluationCommand command, CancellationToken ct = default)
    {
        // Only a candidate in the caller's reach, as the candidate detail: any other answers 404.
        await db.RequireReachableApplicationAsync(command.ApplicationId, command.Access, ct);

        ApplicationEvaluation evaluation = await db.ApplicationEvaluations
            .Where(e => e.Id == command.EvaluationId && e.ApplicationId == command.ApplicationId)
            .SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException("Hodnotenie neexistuje.");

        // The caller sees every evaluation of the candidate, so another's is no secret: it is refused, not hidden.
        if (evaluation.CreatedBy != command.Access.StaffId)
            throw new ForbiddenException("Odstrániť môžete iba svoje hodnotenie.");

        // The delete carries the version it read, so one that loses a race with a change or another delete is a 409.
        db.ApplicationEvaluations.Remove(evaluation);
        await db.SaveChangesAsync(ct);
    }
}
