using Kernel.CQRS;
using Kernel.Exceptions;
using Microsoft.EntityFrameworkCore;
using RecruitmentModule.Domain;
using RecruitmentModule.Domain.Entity;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Authorization;

namespace RecruitmentModule.Features.ApplicationFeatures.DeleteApplicationDocument;

/// <summary>
/// A recruiter deletes a document of a candidate on a post assigned to them (an administrator on any post). The row goes,
/// and the Files module releases its file through the outbox, which stops its downloads at once (files.md §9.3).
/// </summary>
public sealed record DeleteApplicationDocumentCommand : ICommand
{
    /// <inheritdoc />
    public static string EventName => ModuleEvents.ApplicationDocumentDeleted;

    /// <summary>The candidate the document belongs to, from the route.</summary>
    public Guid ApplicationId { get; init; }

    /// <summary>The document to delete, from the route.</summary>
    public Guid DocumentId { get; init; }

    /// <summary>Whose candidates the caller may change, from their token; any other document answers <c>404</c>.</summary>
    public required JobPostAccess Access { get; init; }
}

internal sealed class DeleteApplicationDocumentHandler(RecruitmentDbContext db)
    : ICommandHandler<DeleteApplicationDocumentCommand>
{
    public async Task HandleAsync(DeleteApplicationDocumentCommand command, CancellationToken ct = default)
    {
        // Only through a post whose candidates the caller works: a hiring manager's or another recruiter's document, or
        // one of another candidate, answers like one that does not exist, so its existence is not disclosed.
        IQueryable<JobPost> recruitable = command.Access.Recruitable(db.JobPosts);
        ApplicationDocument document = await db.ApplicationDocuments
            .Where(d => d.Id == command.DocumentId && d.ApplicationId == command.ApplicationId)
            .Where(d => db.Applications.Any(a => a.Id == d.ApplicationId && recruitable.Any(p => p.Id == a.JobPostId)))
            .SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException("Dokument neexistuje.");

        // Tracked, not ExecuteDelete: change capture then writes the delete to the outbox in the same save, which is what
        // releases the file. A request that loses a race with another delete of the same row is a 409.
        db.ApplicationDocuments.Remove(document);
        await db.SaveChangesAsync(ct);
    }
}
