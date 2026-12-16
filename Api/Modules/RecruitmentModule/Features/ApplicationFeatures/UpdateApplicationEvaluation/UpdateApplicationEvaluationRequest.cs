namespace RecruitmentModule.Features.ApplicationFeatures.UpdateApplicationEvaluation;

/// <summary>
/// The body of <c>PUT /api/v1/recruitment/applications/{applicationId}/evaluations/{evaluationId}</c>: the caller's
/// evaluation as it is to be, in full.
/// </summary>
public sealed record UpdateApplicationEvaluationRequest
{
    /// <summary>The mark: one of the whole numbers 1 (lowest) to 5 (highest); required.</summary>
    /// <example>5</example>
    public short Rating { get; init; }

    /// <summary><c>odporúčam pokračovať</c> or <c>neodporúčam pokračovať</c>; required.</summary>
    /// <example>odporúčam pokračovať</example>
    public string Recommendation { get; init; } = string.Empty;

    /// <summary>The written evaluation (<i>slovné hodnotenie</i>); required, at most 2000 characters.</summary>
    /// <example>Na druhom pohovore potvrdil prácu s metrikami.</example>
    public string Comment { get; init; } = string.Empty;

    /// <summary>
    /// The <c>version</c> the evaluation had when it was read; one changed since then is answered <c>409</c>.
    /// </summary>
    /// <example>1</example>
    public short Version { get; init; }
}
