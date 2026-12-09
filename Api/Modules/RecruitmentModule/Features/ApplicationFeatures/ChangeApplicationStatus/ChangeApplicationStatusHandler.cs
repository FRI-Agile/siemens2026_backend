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

namespace RecruitmentModule.Features.ApplicationFeatures.ChangeApplicationStatus;

/// <summary>
/// A staff member moves a candidate to another state of the hiring process (<i>zmena stavu kandidáta</i>): the
/// recruiter screens a new one (<c>predvýber</c> or <c>odmietnutý</c>), the hiring manager decides every later move,
/// an administrator any move (<see cref="ApplicationStatusMachine"/>). The move is written to the status history.
/// </summary>
public sealed record ChangeApplicationStatusCommand : ICommand
{
    /// <inheritdoc />
    public static string EventName => ModuleEvents.ApplicationStatusChanged;

    /// <summary>The candidate to move, from the route.</summary>
    public Guid ApplicationId { get; init; }

    /// <summary>Which posts the caller reaches and in which roles, from their token.</summary>
    public required JobPostAccess Access { get; init; }

    /// <summary>The caller's display name from their token, copied into the status history.</summary>
    public required string ActorName { get; init; }

    /// <summary>The state to move to.</summary>
    [Required]
    [AllowedValues(
        ApplicationStatuses.New, ApplicationStatuses.Screening, ApplicationStatuses.Interview, ApplicationStatuses.Offer,
        ApplicationStatuses.Hired, ApplicationStatuses.Rejected)]
    public string Status { get; init; } = string.Empty;

    /// <summary>The optimistic-locking version the caller last read.</summary>
    [Range(1, short.MaxValue)]
    public short Version { get; init; }
}

/// <summary>The moved candidate's new state, and the history entry the move wrote.</summary>
/// <param name="Status">The state the candidate is in now.</param>
/// <param name="UpdatedBy">The caller.</param>
/// <param name="Version">The optimistic-locking version a later change must carry.</param>
/// <param name="Change">The move as the status history now shows it.</param>
public sealed record ChangeApplicationStatusResponse(
    Guid Id,
    Guid JobPostId,
    string Status,
    DateTimeOffset? UpdatedAt,
    Guid? UpdatedBy,
    short Version,
    ApplicationStatusChangeItem Change);

internal sealed class ChangeApplicationStatusHandler(RecruitmentDbContext db, ICurrentUser currentUser)
    : ICommandHandler<ChangeApplicationStatusCommand, ChangeApplicationStatusResponse>
{
    public async Task<ChangeApplicationStatusResponse> HandleAsync(
        ChangeApplicationStatusCommand command, CancellationToken ct = default)
    {
        // Only through a post in the caller's reach: any other candidate answers like one that does not exist.
        var found = await db.Applications
            .Where(a => a.Id == command.ApplicationId)
            .Join(command.Access.Filter(db.JobPosts), a => a.JobPostId, p => p.Id,
                (a, p) => new { Application = a, p.RecruiterId, p.HiringManagerId })
            .SingleOrDefaultAsync(ct);

        // A hiring manager does not see a candidate the recruiter has not screened yet, so it answers the same 404.
        if (found is null
            || (found.Application.Status == ApplicationStatuses.New && !command.Access.SeesNewApplicationsOf(found.RecruiterId)))
            throw new NotFoundException("Kandidát neexistuje.");

        Application application = found.Application;
        string from = application.Status;

        // The machine decides: 409 for a move that does not exist, 403 for one that is not the caller's on this post.
        string role = ApplicationStatusMachine.Move(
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
        };
        db.ApplicationStatusHistory.Add(change);

        await db.SaveChangesAsync(ct);

        return new ChangeApplicationStatusResponse(
            application.Id, application.JobPostId, application.Status, application.UpdatedAt, application.UpdatedBy,
            application.Version, ApplicationStatusChangeItem.Of(change));
    }
}
