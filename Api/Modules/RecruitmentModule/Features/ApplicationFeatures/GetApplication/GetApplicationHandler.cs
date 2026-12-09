using Kernel.CQRS;
using Kernel.Exceptions;
using Microsoft.EntityFrameworkCore;
using RecruitmentModule.Domain;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Authorization;

namespace RecruitmentModule.Features.ApplicationFeatures.GetApplication;

/// <summary>
/// A staff member opens one candidate (<i>detail kandidáta</i>): who they are, which post they applied to, where they
/// are in the pipeline, which states the caller may move them to, and their documents.
/// </summary>
public sealed record GetApplicationQuery
{
    /// <summary>From the route.</summary>
    public Guid ApplicationId { get; init; }

    /// <summary>Which posts' candidates the caller may see, from their token; any other candidate answers <c>404</c>.</summary>
    public required JobPostAccess Access { get; init; }
}

/// <summary>One candidate as the staff detail shows them.</summary>
/// <param name="PhoneNumber">In E.164 (<c>+421…</c>); <c>null</c> when not given.</param>
/// <param name="JobPost">The post applied to (<i>pracovná pozícia</i>).</param>
/// <param name="Status">Where the application is in the pipeline, e.g. <c>predvýber</c>.</param>
/// <param name="IsManual">Added by a recruiter or an administrator by hand rather than submitted through the form.</param>
/// <param name="CreatedAt">When it was submitted or added.</param>
/// <param name="CreatedBy">Who added a manual application; <c>null</c> when submitted.</param>
/// <param name="Version">The optimistic-locking version a later change must carry.</param>
/// <param name="AllowedStatuses">
/// The states the caller may move the candidate to with <c>PUT /applications/{id}/status</c>, in process order: only the
/// next phase and <c>odmietnutý</c>, and only those that belong to the caller's role on this post
/// (<see cref="ApplicationStatusMachine.AllowedTargets"/>). Empty in a final state, and for a recruiter once the candidate
/// is past <c>nová žiadosť</c>.
/// </param>
/// <param name="CanCorrectStatus">
/// Whether the caller may correct the status to any other state with <c>PUT /applications/{id}/status/correction</c>:
/// an administrator only (<see cref="ApplicationStatusMachine.MayCorrect"/>).
/// </param>
/// <param name="Documents">The CV first, then the cover letter, then the others, oldest first.</param>
public sealed record GetApplicationResponse(
    Guid Id,
    string FirstName,
    string LastName,
    string Email,
    string? PhoneNumber,
    ApplicationJobPost JobPost,
    string Status,
    bool IsManual,
    DateTimeOffset CreatedAt,
    Guid? CreatedBy,
    DateTimeOffset? UpdatedAt,
    short Version,
    IReadOnlyList<string> AllowedStatuses,
    bool CanCorrectStatus,
    IReadOnlyList<ApplicationDocumentItem> Documents);

/// <summary>The post a candidate applied to.</summary>
/// <param name="Status">The post's own status: <c>draft</c>, <c>published</c> or <c>closed</c>.</param>
public sealed record ApplicationJobPost(Guid Id, string Title, string Status);

/// <summary>One of the candidate's documents.</summary>
/// <param name="Type"><c>životopis</c>, <c>motivačný list</c> or <c>iné</c>.</param>
/// <param name="FileId">
/// The file. <c>GET /files/{fileId}/url</c> gives its name, type and size with a download link, once the malware scan
/// has cleared it; until then it answers <c>404</c>.
/// </param>
/// <param name="UpdatedAt">When its file was last replaced; <c>null</c> when never.</param>
/// <param name="Version">The optimistic-locking version replacing its file must carry.</param>
public sealed record ApplicationDocumentItem(
    Guid Id, string Type, Guid FileId, DateTimeOffset CreatedAt, DateTimeOffset? UpdatedAt, short Version);

internal sealed class GetApplicationHandler(RecruitmentDbContext db)
    : IQueryHandler<GetApplicationQuery, GetApplicationResponse>
{
    public async Task<GetApplicationResponse> HandleAsync(GetApplicationQuery query, CancellationToken ct = default)
    {
        // Only through a post in the caller's reach: any other candidate answers like one that does not exist.
        var found = await db.Applications.AsNoTracking()
            .Where(a => a.Id == query.ApplicationId)
            .Join(query.Access.Filter(db.JobPosts), a => a.JobPostId, p => p.Id, (a, p) => new
            {
                Application = a,
                Post = new ApplicationJobPost(p.Id, p.Title, p.Status),
                p.RecruiterId,
                p.HiringManagerId,
            })
            .SingleOrDefaultAsync(ct);

        // A hiring manager does not see a candidate the recruiter has not screened yet, so it answers the same 404.
        if (found is null
            || (found.Application.Status == ApplicationStatuses.New && !query.Access.SeesNewApplicationsOf(found.RecruiterId)))
            throw new NotFoundException("Kandidát neexistuje.");

        List<ApplicationDocumentItem> documents = await db.ApplicationDocuments.AsNoTracking()
            .Where(d => d.ApplicationId == query.ApplicationId)
            .OrderBy(d => d.Type == ApplicationDocumentTypes.Cv ? 0 : d.Type == ApplicationDocumentTypes.CoverLetter ? 1 : 2)
            .ThenBy(d => d.CreatedAt)
            .ThenBy(d => d.Id)
            .Select(d => new ApplicationDocumentItem(d.Id, d.Type, d.FileId, d.CreatedAt, d.UpdatedAt, d.Version))
            .ToListAsync(ct);

        // What the caller may do with the status, as the state machine decides it for their roles on this post, so the
        // client offers exactly that and repeats none of the rules.
        IReadOnlyCollection<string> roles = query.Access.RolesOn(found.RecruiterId, found.HiringManagerId);

        var a = found.Application;
        return new GetApplicationResponse(
            a.Id, a.FirstName, a.LastName, a.Email, a.PhoneNumber, found.Post, a.Status, a.IsManual, a.CreatedAt,
            a.CreatedBy, a.UpdatedAt, a.Version, ApplicationStatusMachine.AllowedTargets(a.Status, roles),
            ApplicationStatusMachine.MayCorrect(roles), documents);
    }
}
