using System.ComponentModel.DataAnnotations;
using Kernel.CQRS;
using Kernel.Exceptions;
using Kernel.Files;
using Kernel.Validation;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using RecruitmentModule.Domain;
using RecruitmentModule.Domain.Entity;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Authorization;
using RecruitmentModule.Infrastructure.Files;
using ValidationException = Kernel.Exceptions.ValidationException;

namespace RecruitmentModule.Features.ApplicationFeatures.ReplaceApplicationDocument;

/// <summary>
/// A recruiter replaces the file of a candidate's document with a newer one, on a post assigned to them (an administrator
/// on any post). There are no versions of a document: the new file takes the old one's place, the document keeps its id
/// and type, and the Files module confirms the new file and releases the old one through the outbox (files.md §9.3).
/// </summary>
public sealed record ReplaceApplicationDocumentCommand : ICommand
{
    /// <inheritdoc />
    public static string EventName => ModuleEvents.ApplicationDocumentReplaced;

    /// <summary>The candidate the document belongs to, from the route.</summary>
    public Guid ApplicationId { get; init; }

    /// <summary>The document whose file to replace, from the route.</summary>
    public Guid DocumentId { get; init; }

    /// <summary>Whose candidates the caller may change, from their token; any other document answers <c>404</c>.</summary>
    public required JobPostAccess Access { get; init; }

    /// <summary>The uploaded file to put in its place.</summary>
    [Required, NotEmpty]
    public Guid FileId { get; init; }

    /// <summary>The optimistic-locking version of the document the caller last read.</summary>
    [Range(1, short.MaxValue)]
    public short Version { get; init; }
}

/// <summary>The document with its new file.</summary>
/// <param name="Type"><c>životopis</c>, <c>motivačný list</c> or <c>iné</c>, unchanged.</param>
/// <param name="FileName">The new file's name, as uploaded.</param>
/// <param name="ContentType">The new file's content type.</param>
/// <param name="SizeBytes">The new file's size in bytes.</param>
/// <param name="Version">The optimistic-locking version a later change must carry.</param>
public sealed record ReplaceApplicationDocumentResponse(
    Guid Id,
    Guid ApplicationId,
    string Type,
    Guid FileId,
    string FileName,
    string ContentType,
    long SizeBytes,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    short Version);

internal sealed class ReplaceApplicationDocumentHandler(RecruitmentDbContext db, IFileReferences files)
    : ICommandHandler<ReplaceApplicationDocumentCommand, ReplaceApplicationDocumentResponse>
{
    private const string UniqueViolation = "23505";

    private static readonly string[] DocumentPurposes = [ApplicationDocumentPurpose.PurposeKey];

    public async Task<ReplaceApplicationDocumentResponse> HandleAsync(
        ReplaceApplicationDocumentCommand command, CancellationToken ct = default)
    {
        // Only through a post whose candidates the caller works: a hiring manager's or another recruiter's document, or
        // one of another candidate, answers like one that does not exist, so its existence is not disclosed.
        IQueryable<JobPost> recruitable = command.Access.Recruitable(db.JobPosts);
        ApplicationDocument document = await db.ApplicationDocuments
            .Where(d => d.Id == command.DocumentId && d.ApplicationId == command.ApplicationId)
            .Where(d => db.Applications.Any(a => a.Id == d.ApplicationId && recruitable.Any(p => p.Id == a.JobPostId)))
            .SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException("Dokument neexistuje.");

        // The same type and size rules as on the application form (PDF, Word or JPEG/PNG, at most 10 MB), checked before
        // anything changes: a file that fails them is a 400 on FileId and the document keeps its current file.
        ReferencedFile file = await files.ValidateAsync(
            command.FileId, nameof(command.FileId), DocumentPurposes, ct);

        // Already this file: every upload has its own id, so only this caller's earlier request can have put it there. A
        // retry whose first answer was lost gets the document as it is, not a 409 for the version that request bumped.
        if (document.FileId == command.FileId)
            return Response(document, file);

        // The save then updates only `WHERE version = <the caller's>`, so a document changed since the caller read it is
        // a 409, and the new upload, never referenced, is reaped.
        db.Entry(document).Property(d => d.Version).OriginalValue = command.Version;

        // Tracked, so change capture records the old and the new file id: the outbox confirms the new file and releases
        // the old one, attributed to the caller.
        document.FileId = command.FileId;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException
                                          {
                                              SqlState: UniqueViolation,
                                              ConstraintName: "uq_application_document_file_id",
                                          })
        {
            // A file another document already references: releasing one reference would delete it under the other.
            db.ChangeTracker.Clear();
            throw ValidationException.ForField(nameof(command.FileId),
                "Tento súbor je už priložený k inému dokumentu. Nahrajte ho znova.");
        }

        return Response(document, file);
    }

    private static ReplaceApplicationDocumentResponse Response(ApplicationDocument document, ReferencedFile file) => new(
        document.Id, document.ApplicationId, document.Type, document.FileId, file.FileName, file.ContentType,
        file.SizeBytes, document.CreatedAt, document.UpdatedAt, document.Version);
}
