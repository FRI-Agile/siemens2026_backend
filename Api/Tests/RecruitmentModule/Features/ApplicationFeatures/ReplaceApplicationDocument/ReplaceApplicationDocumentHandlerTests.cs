using System.Text.Json;
using Kernel.Events;
using Kernel.Exceptions;
using Kernel.Files;
using Kernel.Outbox;
using Microsoft.EntityFrameworkCore;
using RecruitmentModule.Domain;
using RecruitmentModule.Domain.Entity;
using RecruitmentModule.Features.ApplicationFeatures.ReplaceApplicationDocument;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Authorization;
using RecruitmentModule.Infrastructure.Files;
using Tests.FilesModule;
using Tests.RecruitmentModule.Features.JobPostFeatures;
using Tests.RecruitmentModule.Infrastructure;
using Tests.Shared;
using Tests.Shared.Outbox;
using ValidationException = Kernel.Exceptions.ValidationException;

namespace Tests.RecruitmentModule.Features.ApplicationFeatures.ReplaceApplicationDocument;

/// <summary>
/// Replacing a document's file: the document keeps its id and type and takes the new file, which the outbox confirms
/// while it releases the old one. The new file must pass the same type and size check as on the form; a file that does
/// not, a stale version, a file another document has and a caller outside the post's reach all leave the document as it
/// was.
/// </summary>
public class ReplaceApplicationDocumentHandlerTests
{
    /// <summary>Accepts every file but the ones the test refuses, and records what it was asked about.</summary>
    private sealed class FakeFileReferences : IFileReferences
    {
        public HashSet<Guid> Refused { get; } = [];

        public List<(Guid FileId, string Field, IReadOnlyCollection<string> Purposes)> Checked { get; } = [];

        public Task<ReferencedFile> ValidateAsync(
            Guid fileId, string field, IReadOnlyCollection<string> acceptedPurposes, CancellationToken ct = default)
        {
            Checked.Add((fileId, field, acceptedPurposes));
            return Refused.Contains(fileId)
                ? throw ValidationException.ForField(field, "Súbor je väčší ako 10 MB. Nahrajte menší súbor.")
                : Task.FromResult(new ReferencedFile(fileId, ApplicationDocumentPurpose.PurposeKey, "cv-2026.pdf",
                    "application/pdf", 2048));
        }
    }

    private readonly FakeFileReferences _files = new();

    private ReplaceApplicationDocumentHandler Handler(RecruitmentDbContext db) => new(db, _files);

    private static async Task<(JobPost Post, Application Application, ApplicationDocument Cv, ApplicationDocument Letter)>
        SeedAsync(RecruitmentDbContext db, CancellationToken ct)
    {
        JobPost post = JobPostSeed.Post("Elektrotechnik údržby");
        await JobPostSeed.AddAsync(db, ct, post);
        Application application = ApplicationSeed.Application(post);
        ApplicationDocument cv = ApplicationSeed.Document();
        ApplicationDocument letter = ApplicationSeed.Document(ApplicationDocumentTypes.CoverLetter);
        application.Documents = [cv, letter];
        db.Applications.Add(application);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        return (post, application, cv, letter);
    }

    private static ReplaceApplicationDocumentCommand Replace(Application application, ApplicationDocument document,
        JobPostAccess access, Guid? fileId = null) => new()
    {
        ApplicationId = application.Id,
        DocumentId = document.Id,
        Access = access,
        FileId = fileId ?? Guid.CreateVersion7(),
        Version = 1,
    };

    private static async Task<ApplicationDocument> StoredAsync(RecruitmentDbContext db, Guid id, CancellationToken ct)
    {
        await using RecruitmentDbContext read = TestDb.NewContextOnSameDb<RecruitmentDbContext>(db);
        return await read.ApplicationDocuments.SingleAsync(d => d.Id == id, ct);
    }

    [Fact]
    public async Task The_posts_recruiter_replaces_the_file_keeping_the_document()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application, ApplicationDocument cv, ApplicationDocument letter) = await SeedAsync(db, ct);
        Guid newer = Guid.CreateVersion7();

        ReplaceApplicationDocumentResponse response =
            await Handler(db).HandleAsync(Replace(application, cv, JobPostSeed.RecruiterOf(post), newer), ct);

        ApplicationDocument stored = await StoredAsync(db, cv.Id, ct);
        Assert.Equal((newer, ApplicationDocumentTypes.Cv, application.Id, (short)2),
            (stored.FileId, stored.Type, stored.ApplicationId, stored.Version));
        Assert.NotNull(stored.UpdatedAt);
        Assert.Equal((cv.Id, newer, "cv-2026.pdf", "application/pdf", 2048L, (short)2, stored.UpdatedAt),
            (response.Id, response.FileId, response.FileName, response.ContentType, response.SizeBytes, response.Version,
                response.UpdatedAt));
        Assert.Equal(letter.FileId, (await StoredAsync(db, letter.Id, ct)).FileId);
        (Guid checkedId, string field, IReadOnlyCollection<string> purposes) = Assert.Single(_files.Checked);
        Assert.Equal((newer, "FileId"), (checkedId, field));
        Assert.Equal([ApplicationDocumentPurpose.PurposeKey], purposes);
    }

    [Fact]
    public async Task An_administrator_replaces_a_file_on_any_post()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (_, Application application, ApplicationDocument cv, _) = await SeedAsync(db, ct);
        Guid newer = Guid.CreateVersion7();

        await Handler(db).HandleAsync(Replace(application, cv, JobPostSeed.AdminAccess, newer), ct);

        Assert.Equal(newer, (await StoredAsync(db, cv.Id, ct)).FileId);
    }

    [Fact]
    public async Task A_file_that_fails_the_type_or_size_check_leaves_the_document_unchanged()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application, ApplicationDocument cv, _) = await SeedAsync(db, ct);
        Guid tooLarge = Guid.CreateVersion7();
        _files.Refused.Add(tooLarge);

        ValidationException e = await Assert.ThrowsAsync<ValidationException>(() =>
            Handler(db).HandleAsync(Replace(application, cv, JobPostSeed.RecruiterOf(post), tooLarge), ct));

        Assert.Equal(["FileId"], e.Errors.Keys);
        ApplicationDocument stored = await StoredAsync(db, cv.Id, ct);
        Assert.Equal((cv.FileId, (short)1, (DateTimeOffset?)null), (stored.FileId, stored.Version, stored.UpdatedAt));
    }

    [Fact]
    public async Task The_replacement_reaches_the_outbox_with_the_old_and_the_new_file_and_who_did_it()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        Guid staff = Guid.NewGuid();
        string connectionString = TestDb.NewDatabase();
        ChangeCaptureInterceptor capture = new(new StubActor(Actor.ForUser(staff)), new CountingSignal(),
            new FixedTime(DateTimeOffset.UtcNow));
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContextOn(connectionString, capture);
        (JobPost post, Application application, ApplicationDocument cv, _) = await SeedAsync(db, ct);
        Guid newer = Guid.CreateVersion7();

        using (EventScope.Begin(ModuleEvents.ApplicationDocumentReplaced))
            await Handler(db).HandleAsync(Replace(application, cv, JobPostSeed.RecruiterOf(post), newer), ct);

        await using RecruitmentDbContext read = TestDb.NewRecruitmentContextOn(connectionString);
        OutboxMessage row = await read.OutboxMessages.SingleAsync(m => m.Action == ChangeAction.Update, ct);
        Assert.Equal(("application_document", cv.Id.ToString(), ModuleEvents.ApplicationDocumentReplaced, (Guid?)staff),
            (row.EntityType, row.EntityId, row.Event, row.ActorUserId));
        Assert.Equal((cv.FileId, newer), (FileIdIn(row.OldValue), FileIdIn(row.NewValue)));
    }

    [Fact]
    public async Task A_stale_version_is_refused_leaving_the_newer_file()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application, ApplicationDocument cv, _) = await SeedAsync(db, ct);
        Guid first = Guid.CreateVersion7();
        await Handler(db).HandleAsync(Replace(application, cv, JobPostSeed.RecruiterOf(post), first), ct);
        db.ChangeTracker.Clear();

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
            Handler(db).HandleAsync(Replace(application, cv, JobPostSeed.RecruiterOf(post)), ct));

        Assert.Equal(first, (await StoredAsync(db, cv.Id, ct)).FileId);
    }

    [Fact]
    public async Task Sending_the_file_it_already_has_again_changes_nothing()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application, ApplicationDocument cv, _) = await SeedAsync(db, ct);
        Guid newer = Guid.CreateVersion7();
        await Handler(db).HandleAsync(Replace(application, cv, JobPostSeed.RecruiterOf(post), newer), ct);
        db.ChangeTracker.Clear();

        // A retry whose first answer was lost, still carrying the version it read before.
        ReplaceApplicationDocumentResponse response =
            await Handler(db).HandleAsync(Replace(application, cv, JobPostSeed.RecruiterOf(post), newer), ct);

        Assert.Equal((newer, (short)2), (response.FileId, response.Version));
        Assert.Equal((short)2, (await StoredAsync(db, cv.Id, ct)).Version);
    }

    [Fact]
    public async Task A_file_another_document_already_has_is_refused_on_the_field()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application, ApplicationDocument cv, ApplicationDocument letter) = await SeedAsync(db, ct);

        ValidationException e = await Assert.ThrowsAsync<ValidationException>(() => Handler(db)
            .HandleAsync(Replace(application, cv, JobPostSeed.RecruiterOf(post), letter.FileId), ct));

        Assert.Equal(["FileId"], e.Errors.Keys);
        Assert.Equal(cv.FileId, (await StoredAsync(db, cv.Id, ct)).FileId);
    }

    public static TheoryData<string> OutsideReach => new()
    {
        "another recruiter", "the post's hiring manager", "another candidate's document", "missing",
    };

    [Theory]
    [MemberData(nameof(OutsideReach))]
    public async Task A_document_outside_the_callers_reach_is_not_found(string who)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application, ApplicationDocument cv, _) = await SeedAsync(db, ct);
        Application other = ApplicationSeed.Application(post, "Peter", "Hudák", "peter.hudak@azet.sk");
        db.Applications.Add(other);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        ReplaceApplicationDocumentCommand command = who switch
        {
            "another recruiter" => Replace(application, cv,
                new JobPostAccess(Guid.NewGuid(), All: false, Assigned: true, Managed: false)),
            // A hiring manager reads the post's candidates but does not change them.
            "the post's hiring manager" => Replace(application, cv, JobPostSeed.ManagerOf(post)),
            // The document exists and the caller may work the post, but it is not this candidate's.
            "another candidate's document" => Replace(application, cv, JobPostSeed.RecruiterOf(post)) with { ApplicationId = other.Id },
            _ => Replace(application, cv, JobPostSeed.AdminAccess) with { DocumentId = Guid.CreateVersion7() },
        };

        await Assert.ThrowsAsync<NotFoundException>(() => Handler(db).HandleAsync(command, ct));

        Assert.Equal(cv.FileId, (await StoredAsync(db, cv.Id, ct)).FileId);
        Assert.Empty(_files.Checked);
    }

    private static Guid? FileIdIn(string? json) =>
        json is null ? null : JsonDocument.Parse(json).RootElement.GetProperty(nameof(ApplicationDocument.FileId)).GetGuid();
}
