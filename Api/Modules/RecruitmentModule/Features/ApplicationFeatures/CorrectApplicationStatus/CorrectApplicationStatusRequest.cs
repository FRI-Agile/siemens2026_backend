namespace RecruitmentModule.Features.ApplicationFeatures.CorrectApplicationStatus;

/// <summary>
/// The body of <c>PUT /api/v1/recruitment/applications/{applicationId}/status/correction</c>: the state the candidate
/// should have been in.
/// </summary>
public sealed record CorrectApplicationStatusRequest
{
    /// <summary>
    /// Any state other than the candidate's present one: <c>nová žiadosť</c>, <c>predvýber</c>, <c>pohovor</c>,
    /// <c>ponuka</c>, <c>prijatý</c> or <c>odmietnutý</c>. A correction is not bound to the hiring process
    /// (roles-permissions.md §4).
    /// </summary>
    /// <example>predvýber</example>
    public string Status { get; init; } = string.Empty;

    /// <summary>The <c>version</c> the candidate had when it was read; a candidate changed since then is answered <c>409</c>.</summary>
    /// <example>1</example>
    public short Version { get; init; }
}
