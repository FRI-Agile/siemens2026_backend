using System.ComponentModel.DataAnnotations;
using Kernel.CQRS;
using Kernel.Exceptions;
using Kernel.Files;
using Kernel.Validation;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using RecruitmentModule.Domain;
using RecruitmentModule.Domain.Entity;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Authorization;
using RecruitmentModule.Infrastructure.Files;
using ValidationException = Kernel.Exceptions.ValidationException;

namespace RecruitmentModule.Features.ApplicationFeatures.AddApplicationDocument;

/// <summary>
/// A recruiter attaches a document to a candidate on a post assigned to them (an administrator on any post): a manually
/// added candidate's CV, say, or a certificate sent later by e-mail. The same limits as on the application form hold: one
/// CV, one cover letter and up to <see cref="ApplicationDocumentTypes.MaxOther"/> other documents. The Files module
/// confirms the file through the outbox once the row commits (files.md §9.3).
/// </summary>
public sealed record AddApplicationDocumentCommand : ICommand
{
    /// <inheritdoc />
    public static string EventName => ModuleEvents.ApplicationDocumentAdded;

    /// <summary>The candidate to attach the document to, from the route.</summary>
    public Guid ApplicationId { get; init; }

    /// <summary>Whose candidates the caller may change, from their token; any other candidate answers <c>404</c>.</summary>
    public required JobPostAccess Access { get; init; }

    /// <summary>What the document is.</summary>
    [Required, AllowedValues(ApplicationDocumentTypes.Cv, ApplicationDocumentTypes.CoverLetter, ApplicationDocumentTypes.Other)]
    public string Type { get; init; } = string.Empty;

    /// <summary>The uploaded file.</summary>
    [Required, NotEmpty]
    public Guid FileId { get; init; }
}

/// <summary>The attached document.</summary>
/// <param name="Type"><c>životopis</c>, <c>motivačný list</c> or <c>iné</c>.</param>
/// <param name="FileName">The file's name, as uploaded.</param>
/// <param name="ContentType">The file's content type.</param>
/// <param name="SizeBytes">The file's size in bytes.</param>
/// <param name="Version">The optimistic-locking version replacing its file must carry.</param>
public sealed record AddApplicationDocumentResponse(
    Guid Id,
    Guid ApplicationId,
    string Type,
    Guid FileId,
    string FileName,
    string ContentType,
    long SizeBytes,
    DateTimeOffset CreatedAt,
    short Version);

internal sealed class AddApplicationDocumentHandler(RecruitmentDbContext db, IFileReferences files)
    : ICommandHandler<AddApplicationDocumentCommand, AddApplicationDocumentResponse>
{
    private const string UniqueViolation = "23505";

    private static readonly string[] DocumentPurposes = [ApplicationDocumentPurpose.PurposeKey];

    public async Task<AddApplicationDocumentResponse> HandleAsync(
        AddApplicationDocumentCommand command, CancellationToken ct = default)
    {
        // Only through a post whose candidates the caller works: a hiring manager's or another recruiter's candidate
        // answers like one that does not exist, so its existence is not disclosed.
        IQueryable<JobPost> recruitable = command.Access.Recruitable(db.JobPosts);
        bool reachable = await db.Applications
            .AnyAsync(a => a.Id == command.ApplicationId && recruitable.Any(p => p.Id == a.JobPostId), ct);
        if (!reachable)
            throw new NotFoundException("Kandidát neexistuje.");

        // The same type and size rules as on the application form (PDF, Word or JPEG/PNG, at most 10 MB), checked before
        // anything is written, and outside the lock below, since it reads the stored object.
        ReferencedFile file = await files.ValidateAsync(command.FileId, nameof(command.FileId), DocumentPurposes, ct);

        // A transaction of its own under the retrying strategy (ADR-A011), so a retry runs it whole.
        IExecutionStrategy strategy = db.Database.CreateExecutionStrategy();
        ApplicationDocument document;
        try
        {
            document = await strategy.ExecuteAsync(() => AddAsync(command, ct));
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

        return new AddApplicationDocumentResponse(
            document.Id, document.ApplicationId, document.Type, document.FileId, file.FileName, file.ContentType,
            file.SizeBytes, document.CreatedAt, document.Version);
    }

    /// <summary>Counts the candidate's documents of the type under a lock on its row, then adds the new one.</summary>
    private async Task<ApplicationDocument> AddAsync(AddApplicationDocumentCommand command, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(ct);

        // The candidate's row is locked while its documents are counted, so two requests at once cannot both find room
        // for the last other document. The CV and the cover letter are also held to one each by
        // uq_application_document_application_id_type.
        await db.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM recruitment.application WHERE id = {command.ApplicationId} FOR UPDATE", ct);
        int sameType = await db.ApplicationDocuments
            .CountAsync(d => d.ApplicationId == command.ApplicationId && d.Type == command.Type, ct);
        if (sameType >= Limit(command.Type))
            throw Full(command.Type);

        // Tracked, so change capture writes the insert to the outbox in the same transaction, which confirms the file.
        ApplicationDocument added = new()
        {
            Id = Guid.CreateVersion7(),
            ApplicationId = command.ApplicationId,
            Type = command.Type,
            FileId = command.FileId,
        };
        db.ApplicationDocuments.Add(added);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return added;
    }

    /// <summary>How many documents of <paramref name="type"/> a candidate may have.</summary>
    private static int Limit(string type) => type == ApplicationDocumentTypes.Other ? ApplicationDocumentTypes.MaxOther : 1;

    private static ConflictException Full(string type) => type switch
    {
        ApplicationDocumentTypes.Cv => new("Kandidát už má životopis. Ak ho chcete zmeniť, nahraďte ho novším súborom."),
        ApplicationDocumentTypes.CoverLetter =>
            new("Kandidát už má motivačný list. Ak ho chcete zmeniť, nahraďte ho novším súborom."),
        _ => new($"Kandidát už má {ApplicationDocumentTypes.MaxOther} ďalšie dokumenty. Ďalší pridať nemožno."),
    };
}
