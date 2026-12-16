namespace RecruitmentModule.Features.ApplicationFeatures.EvaluateApplication;

/// <summary>The body of <c>POST /api/v1/recruitment/applications/{applicationId}/evaluations</c>: the caller's evaluation.</summary>
public sealed record EvaluateApplicationRequest
{
    /// <summary>
    /// The mark (<i>hodnotenie od 1 do 5</i>): one of the whole numbers 1 (lowest) to 5 (highest); required.
    /// </summary>
    /// <example>4</example>
    public short Rating { get; init; }

    /// <summary>
    /// Whether to take the candidate to the next round (<i>odporúčanie do ďalšieho kola</i>):
    /// <c>odporúčam pokračovať</c> or <c>neodporúčam pokračovať</c>; required.
    /// </summary>
    /// <example>odporúčam pokračovať</example>
    public string Recommendation { get; init; } = string.Empty;

    /// <summary>The written evaluation (<i>slovné hodnotenie</i>); required, at most 2000 characters.</summary>
    /// <example>Silné technické znalosti, na pohovore pôsobil pripravene.</example>
    public string Comment { get; init; } = string.Empty;
}
