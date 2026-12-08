namespace RecruitmentModule.Features.ApplicationFeatures.AddApplicationDocument;

/// <summary>
/// The body of <c>POST /api/v1/recruitment/applications/{applicationId}/documents</c>: what the document is, and its file.
/// The file is uploaded first, through <c>POST /files/uploads</c> with the purpose <c>application_document</c>, as on the
/// application form.
/// </summary>
public sealed record AddApplicationDocumentRequest
{
    /// <summary>
    /// <c>životopis</c>, <c>motivačný list</c> or <c>iné</c>; required. A candidate has at most one CV and one cover letter
    /// (replace the one they have instead) and at most 3 other documents; one more is <c>409</c>.
    /// </summary>
    /// <example>životopis</example>
    public string Type { get; init; } = string.Empty;

    /// <summary>
    /// The uploaded file; required. It must meet the <c>application_document</c> rules (PDF, Word, JPEG or PNG, at most
    /// 10 MB), or the request is <c>400</c> and nothing is added.
    /// </summary>
    /// <example>0193f1c2-7d4e-7a51-9c0e-2b8f6a1d3e47</example>
    public Guid FileId { get; init; }
}
