namespace RecruitmentModule.Domain.Entity;

/// <summary>
/// One move of a candidate between two states (<c>recruitment.application_status_history</c>, <i>história stavu</i>):
/// from which state to which, when, and who made it, by name and in which role.
/// </summary>
/// <remarks>
/// Written once, with the move, and never changed: no <c>updated_at</c>, <c>updated_by</c> or <c>version</c>. Staff
/// accounts live in Entra, so the name and role are copied in as they were at the time (ADR-D012): the history neither
/// changes when someone is renamed nor needs Entra to be read.
/// </remarks>
public sealed class ApplicationStatusChange
{
    public Guid Id { get; set; }

    public Guid ApplicationId { get; set; }

    /// <summary>The status the candidate left; one of <see cref="ApplicationStatuses"/>.</summary>
    public string FromStatus { get; set; } = string.Empty;

    /// <summary>The status the candidate entered; one of <see cref="ApplicationStatuses"/>.</summary>
    public string ToStatus { get; set; } = string.Empty;

    /// <summary>When the move was made; the column default.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>The Entra object id of the staff member who made the move.</summary>
    public Guid CreatedBy { get; set; }

    /// <summary>Their display name at the time, from the token.</summary>
    public string CreatedByName { get; set; } = string.Empty;

    /// <summary>The role (<i>pozícia</i>) they made it in: one of <c>Kernel.Auth.StaffRoles</c>.</summary>
    public string CreatedByRole { get; set; } = string.Empty;

    /// <summary>
    /// Whether an administrator corrected a wrongly recorded status rather than moved the candidate along the process
    /// (<see cref="ApplicationStatusMachine.Correct"/>); such a change need not be a move the process has.
    /// </summary>
    public bool IsCorrection { get; set; }
}
