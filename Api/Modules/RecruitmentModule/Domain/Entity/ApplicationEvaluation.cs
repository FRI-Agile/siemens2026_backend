namespace RecruitmentModule.Domain.Entity;

/// <summary>
/// A staff member's evaluation of a candidate (<c>recruitment.application_evaluation</c>, <i>hodnotenie kandidáta</i>):
/// a mark from 1 to 5, whether they recommend the candidate for the next round, and a written evaluation; when, and who
/// wrote it, by name and in which role.
/// </summary>
/// <remarks>
/// The name and the role are copied in as they were at the time, like the status history (ADR-D012). Only its author
/// changes it, so there is <see cref="UpdatedAt"/> and <see cref="Version"/> but no <c>updated_by</c>.
/// </remarks>
public sealed class ApplicationEvaluation
{
    public Guid Id { get; set; }

    public Guid ApplicationId { get; set; }

    /// <summary>The mark, from 1 (lowest) to 5 (highest).</summary>
    public short Rating { get; set; }

    /// <summary>Whether to take the candidate to the next round; one of <see cref="EvaluationRecommendations"/>.</summary>
    public string Recommendation { get; set; } = string.Empty;

    /// <summary>The written evaluation (<i>slovné hodnotenie</i>).</summary>
    public string Comment { get; set; } = string.Empty;

    /// <summary>When the evaluation was written; the column default.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>The Entra object id of the staff member who wrote it.</summary>
    public Guid CreatedBy { get; set; }

    /// <summary>Their display name at the time, from the token.</summary>
    public string CreatedByName { get; set; } = string.Empty;

    /// <summary>The role (<i>pozícia</i>) they wrote it in: one of <c>Kernel.Auth.StaffRoles</c>.</summary>
    public string CreatedByRole { get; set; } = string.Empty;

    /// <summary>When it was last changed, by the audit trigger; <c>null</c> until then.</summary>
    public DateTimeOffset? UpdatedAt { get; set; }

    /// <summary>The optimistic-locking version, raised by the audit trigger on every update.</summary>
    public short Version { get; set; }
}
