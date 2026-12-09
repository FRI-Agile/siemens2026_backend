using System.ComponentModel.DataAnnotations;
using Kernel.Auth;
using Kernel.CQRS;
using Kernel.Exceptions;
using Microsoft.EntityFrameworkCore;
using RecruitmentModule.Domain;
using RecruitmentModule.Domain.Entity;
using RecruitmentModule.Features.ApplicationFeatures.GetApplicationStatusHistory;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Authorization;

namespace RecruitmentModule.Features.ApplicationFeatures.CorrectApplicationStatus;

/// <summary>
/// An administrator corrects a wrongly recorded status (<i>oprava stavu kandidáta</i>): to any other state, outside the
/// hiring process and from final states too (<see cref="ApplicationStatusMachine.Correct"/>). The correction is written
/// to the status history, marked as one.
/// </summary>
public sealed record CorrectApplicationStatusCommand : ICommand
{
    /// <inheritdoc />
    public static string EventName => ModuleEvents.ApplicationStatusCorrected;

    /// <summary>The candidate to correct, from the route.</summary>
    public Guid ApplicationId { get; init; }

    /// <summary>Which posts the caller reaches and in which roles, from their token.</summary>
    public required JobPostAccess Access { get; init; }

    /// <summary>The caller's display name from their token, copied into the status history.</summary>
    public required string ActorName { get; init; }

    /// <summary>The state the candidate should be in.</summary>
    [Required]
    [AllowedValues(
        ApplicationStatuses.New, ApplicationStatuses.Screening, ApplicationStatuses.Interview, ApplicationStatuses.Offer,
        ApplicationStatuses.Hired, ApplicationStatuses.Rejected)]
    public string Status { get; init; } = string.Empty;

    /// <summary>The optimistic-locking version the caller last read.</summary>
    [Range(1, short.MaxValue)]
    public short Version { get; init; }
}

/// <summary>The corrected candidate's state, and the history entry the correction wrote.</summary>
/// <param name="Status">The state the candidate is in now.</param>
/// <param name="UpdatedBy">The caller.</param>
/// <param name="Version">The optimistic-locking version a later change must carry.</param>
/// <param name="Change">The correction as the status history now shows it.</param>
public sealed record CorrectApplicationStatusResponse(
    Guid Id,
    Guid JobPostId,
    string Status,
    DateTimeOffset? UpdatedAt,
    Guid? UpdatedBy,
    short Version,
    ApplicationStatusChangeItem Change);

internal sealed class CorrectApplicationStatusHandler(RecruitmentDbContext db, ICurrentUser currentUser)
    : ICommandHandler<CorrectApplicationStatusCommand, CorrectApplicationStatusResponse>
{
    public async Task<CorrectApplicationStatusResponse> HandleAsync(
        CorrectApplicationStatusCommand command, CancellationToken ct = default)
    {
        // Only through a post in the caller's reach, which for an administrator is every post.
        var found = await db.Applications
            .Where(a => a.Id == command.ApplicationId)
            .Join(command.Access.Filter(db.JobPosts), a => a.JobPostId, p => p.Id,
                (a, p) => new { Application = a, p.RecruiterId, p.HiringManagerId })
            .SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException("Kandidát neexistuje.");

        Application application = found.Application;
        string from = application.Status;

        // 403 for anyone but an administrator (the policy already turns them away), 409 for the state it already is in.
        string role = ApplicationStatusMachine.Correct(
            from, command.Status, command.Access.RolesOn(found.RecruiterId, found.HiringManagerId));

        // The save then updates only `WHERE version = <the caller's>`, so a candidate changed since the caller read it
        // is a 409, and the history row in the same transaction is not written either.
        db.Entry(application).Property(a => a.Version).OriginalValue = command.Version;

        Guid caller = currentUser.RequireId();
        application.Status = command.Status;
        application.UpdatedBy = caller;

        ApplicationStatusChange change = new()
        {
            Id = Guid.CreateVersion7(),
            ApplicationId = application.Id,
            FromStatus = from,
            ToStatus = command.Status,
            CreatedBy = caller,
            CreatedByName = command.ActorName,
            CreatedByRole = role,
            IsCorrection = true,
        };
        db.ApplicationStatusHistory.Add(change);

        await db.SaveChangesAsync(ct);

        return new CorrectApplicationStatusResponse(
            application.Id, application.JobPostId, application.Status, application.UpdatedAt, application.UpdatedBy,
            application.Version, ApplicationStatusChangeItem.Of(change));
    }
}
