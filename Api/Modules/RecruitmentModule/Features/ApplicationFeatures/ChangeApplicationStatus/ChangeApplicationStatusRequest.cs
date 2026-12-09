namespace RecruitmentModule.Features.ApplicationFeatures.ChangeApplicationStatus;

/// <summary>The body of <c>PUT /api/v1/recruitment/applications/{applicationId}/status</c>: the state to move the candidate to.</summary>
public sealed record ChangeApplicationStatusRequest
{
    /// <summary>
    /// The state to move to: <c>predvýber</c>, <c>pohovor</c>, <c>ponuka</c>, <c>prijatý</c> or <c>odmietnutý</c>.
    /// Only the next state in the pipeline, or <c>odmietnutý</c>, and only by the role the move belongs to
    /// (roles-permissions.md §4).
    /// </summary>
    /// <example>predvýber</example>
    public string Status { get; init; } = string.Empty;

    /// <summary>The <c>version</c> the candidate had when it was read; a candidate changed since then is answered <c>409</c>.</summary>
    /// <example>1</example>
    public short Version { get; init; }
}
