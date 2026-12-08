namespace RecruitmentModule.Features.ApplicationFeatures.ReplaceApplicationDocument;

/// <summary>
/// The body of <c>PUT /api/v1/recruitment/applications/{applicationId}/documents/{documentId}</c>: the newer file. It is
/// uploaded first, through <c>POST /files/uploads</c> with the purpose <c>application_document</c>, as on the application
/// form. The document keeps its type; only its file changes.
/// </summary>
public sealed record ReplaceApplicationDocumentRequest
{
    /// <summary>
    /// The uploaded file to put in place of the current one; required. It must meet the <c>application_document</c>
    /// rules (PDF, Word, JPEG or PNG, at most 10 MB), or the request is <c>400</c> and the document stays as it was.
    /// </summary>
    /// <example>0193f1c2-7d4e-7a51-9c0e-2b8f6a1d3e47</example>
    public Guid FileId { get; init; }

    /// <summary>The document's <c>version</c> when it was read; a document changed since then is answered <c>409</c>.</summary>
    /// <example>1</example>
    public short Version { get; init; }
}
