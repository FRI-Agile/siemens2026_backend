using System.Text.Json;
using Kernel.Events;
using Kernel.Exceptions;
using Kernel.Files;
using Kernel.Outbox;
using Microsoft.EntityFrameworkCore;
using RecruitmentModule.Domain;
using RecruitmentModule.Domain.Entity;
using RecruitmentModule.Features.ApplicationFeatures.AddApplicationDocument;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Authorization;
using RecruitmentModule.Infrastructure.Files;
using Tests.FilesModule;
using Tests.RecruitmentModule.Features.JobPostFeatures;
using Tests.RecruitmentModule.Infrastructure;
using Tests.Shared;
using Tests.Shared.Outbox;
using ValidationException = Kernel.Exceptions.ValidationException;

namespace Tests.RecruitmentModule.Features.ApplicationFeatures.AddApplicationDocument;

/// <summary>
/// Attaching a document to a candidate: a typed row with the uploaded file, which the outbox confirms. The file must pass
/// the same type and size check as on the form, and the form's limits hold: one CV, one cover letter, three others, also
/// when requests race. Only the post's recruiter or an administrator may do it; a refusal adds nothing.
/// </summary>
public class AddApplicationDocumentHandlerTests
{
    /// <summary>Accepts every file but the ones the test refuses, and records what it was asked about.</summary>
    private sealed class FakeFileReferences : IFileReferences
    {
        public HashSet<Guid> Refused { get; } = [];

        public List<(Guid FileId, string Field)> Checked { get; } = [];

        public Task<ReferencedFile> ValidateAsync(
            Guid fileId, string field, IReadOnlyCollection<string> acceptedPurposes, CancellationToken ct = default)
        {
            lock (Checked)
                Checked.Add((fileId, field));
            return Refused.Contains(fileId)
                ? throw ValidationException.ForField(field, "Súbor musí byť PDF, Word, JPEG alebo PNG.")
                : Task.FromResult(new ReferencedFile(fileId, ApplicationDocumentPurpose.PurposeKey, "certifikat.pdf",
                    "application/pdf", 4096));
        }
    }

    private readonly FakeFileReferences _files = new();

    private AddApplicationDocumentHandler Handler(RecruitmentDbContext db) => new(db, _files);

    /// <summary>A post and a manually added candidate on it, with no documents.</summary>
    private static async Task<(JobPost Post, Application Application)> SeedAsync(
        RecruitmentDbContext db, CancellationToken ct, params ApplicationDocument[] documents)
    {
        JobPost post = JobPostSeed.Post("Elektrotechnik údržby");
        await JobPostSeed.AddAsync(db, ct, post);
        Application application = ApplicationSeed.Application(post);
        application.IsManual = true;
        application.CreatedBy = post.RecruiterId;
        application.Documents = [.. documents];
        db.Applications.Add(application);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        return (post, application);
    }

    private static AddApplicationDocumentCommand Add(Application application, JobPostAccess access,
        string type = ApplicationDocumentTypes.Cv, Guid? fileId = null) => new()
    {
        ApplicationId = application.Id,
        Access = access,
        Type = type,
        FileId = fileId ?? Guid.CreateVersion7(),
    };

    private static async Task<List<ApplicationDocument>> StoredAsync(RecruitmentDbContext db, CancellationToken ct)
    {
        await using RecruitmentDbContext read = TestDb.NewContextOnSameDb<RecruitmentDbContext>(db);
        return await read.ApplicationDocuments.OrderBy(d => d.CreatedAt).ToListAsync(ct);
    }

    [Fact]
    public async Task The_posts_recruiter_attaches_a_cv_to_a_manually_added_candidate()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application) = await SeedAsync(db, ct);
        Guid fileId = Guid.CreateVersion7();

        AddApplicationDocumentResponse response =
            await Handler(db).HandleAsync(Add(application, JobPostSeed.RecruiterOf(post), fileId: fileId), ct);

        ApplicationDocument stored = Assert.Single(await StoredAsync(db, ct));
        Assert.Equal((application.Id, ApplicationDocumentTypes.Cv, fileId, (short)1),
            (stored.ApplicationId, stored.Type, stored.FileId, stored.Version));
        Assert.Equal((stored.Id, fileId, "certifikat.pdf", "application/pdf", 4096L, stored.CreatedAt, (short)1),
            (response.Id, response.FileId, response.FileName, response.ContentType, response.SizeBytes,
                response.CreatedAt, response.Version));
        Assert.Equal((fileId, "FileId"), Assert.Single(_files.Checked));
    }

    [Fact]
    public async Task An_administrator_attaches_a_document_on_any_post()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (_, Application application) = await SeedAsync(db, ct);

        await Handler(db).HandleAsync(Add(application, JobPostSeed.AdminAccess, ApplicationDocumentTypes.Other), ct);

        Assert.Equal(ApplicationDocumentTypes.Other, Assert.Single(await StoredAsync(db, ct)).Type);
    }

    [Fact]
    public async Task A_file_that_fails_the_type_or_size_check_adds_nothing()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application) = await SeedAsync(db, ct);
        Guid exe = Guid.CreateVersion7();
        _files.Refused.Add(exe);

        ValidationException e = await Assert.ThrowsAsync<ValidationException>(() =>
            Handler(db).HandleAsync(Add(application, JobPostSeed.RecruiterOf(post), fileId: exe), ct));

        Assert.Equal(["FileId"], e.Errors.Keys);
        Assert.Empty(await StoredAsync(db, ct));
    }

    [Theory]
    [InlineData(ApplicationDocumentTypes.Cv)]
    [InlineData(ApplicationDocumentTypes.CoverLetter)]
    public async Task A_second_cv_or_cover_letter_is_a_conflict(string type)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application) = await SeedAsync(db, ct, ApplicationSeed.Document(type));

        await Assert.ThrowsAsync<ConflictException>(() =>
            Handler(db).HandleAsync(Add(application, JobPostSeed.RecruiterOf(post), type), ct));

        Assert.Single(await StoredAsync(db, ct));
    }

    [Fact]
    public async Task Up_to_three_other_documents_and_no_more()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application) = await SeedAsync(db, ct,
            ApplicationSeed.Document(), ApplicationSeed.Document(ApplicationDocumentTypes.CoverLetter));
        for (int i = 0; i < ApplicationDocumentTypes.MaxOther; i++)
            await Handler(db).HandleAsync(Add(application, JobPostSeed.RecruiterOf(post), ApplicationDocumentTypes.Other), ct);

        await Assert.ThrowsAsync<ConflictException>(() => Handler(db)
            .HandleAsync(Add(application, JobPostSeed.RecruiterOf(post), ApplicationDocumentTypes.Other), ct));

        Assert.Equal(5, (await StoredAsync(db, ct)).Count);
    }

    [Fact]
    public async Task Requests_racing_for_the_last_other_document_add_only_one()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext seed = TestDb.NewRecruitmentContext();
        (JobPost post, Application application) = await SeedAsync(seed, ct,
            ApplicationSeed.Document(ApplicationDocumentTypes.Other), ApplicationSeed.Document(ApplicationDocumentTypes.Other));

        // Each request on its own connection, as concurrent requests are.
        RecruitmentDbContext[] contexts = [.. Enumerable.Range(0, 4).Select(_ => TestDb.NewContextOnSameDb<RecruitmentDbContext>(seed))];
        try
        {
            Task[] requests = [.. contexts.Select(db => Task.Run(() =>
                Handler(db).HandleAsync(Add(application, JobPostSeed.RecruiterOf(post), ApplicationDocumentTypes.Other), ct), ct))];
            await Task.WhenAll(requests).ContinueWith(_ => { }, ct);

            Assert.Equal(1, requests.Count(r => r.IsCompletedSuccessfully));
            Assert.All(requests.Where(r => r.IsFaulted), r => Assert.IsType<ConflictException>(r.Exception!.InnerException));
            Assert.Equal(ApplicationDocumentTypes.MaxOther, (await StoredAsync(seed, ct)).Count);
        }
        finally
        {
            foreach (RecruitmentDbContext db in contexts)
                await db.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_file_another_document_already_has_is_refused_on_the_field()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        ApplicationDocument cv = ApplicationSeed.Document();
        (JobPost post, Application application) = await SeedAsync(db, ct, cv);

        ValidationException e = await Assert.ThrowsAsync<ValidationException>(() => Handler(db)
            .HandleAsync(Add(application, JobPostSeed.RecruiterOf(post), ApplicationDocumentTypes.Other, cv.FileId), ct));

        Assert.Equal(["FileId"], e.Errors.Keys);
        Assert.Single(await StoredAsync(db, ct));
    }

    [Fact]
    public async Task The_document_reaches_the_outbox_with_its_file_and_who_added_it()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        Guid staff = Guid.NewGuid();
        string connectionString = TestDb.NewDatabase();
        ChangeCaptureInterceptor capture = new(new StubActor(Actor.ForUser(staff)), new CountingSignal(),
            new FixedTime(DateTimeOffset.UtcNow));
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContextOn(connectionString, capture);
        (JobPost post, Application application) = await SeedAsync(db, ct);
        Guid fileId = Guid.CreateVersion7();

        AddApplicationDocumentResponse response;
        using (EventScope.Begin(ModuleEvents.ApplicationDocumentAdded))
            response = await Handler(db).HandleAsync(Add(application, JobPostSeed.RecruiterOf(post), fileId: fileId), ct);

        await using RecruitmentDbContext read = TestDb.NewRecruitmentContextOn(connectionString);
        OutboxMessage row = await read.OutboxMessages.SingleAsync(ct);
        Assert.Equal((ChangeAction.Insert, response.Id.ToString(), ModuleEvents.ApplicationDocumentAdded, (Guid?)staff),
            (row.Action, row.EntityId, row.Event, row.ActorUserId));
        Assert.Equal(fileId, JsonDocument.Parse(row.NewValue!).RootElement.GetProperty(nameof(ApplicationDocument.FileId)).GetGuid());
    }

    public static TheoryData<string> OutsideReach => new() { "another recruiter", "the post's hiring manager", "missing" };

    [Theory]
    [MemberData(nameof(OutsideReach))]
    public async Task A_candidate_outside_the_callers_reach_is_not_found(string who)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application) = await SeedAsync(db, ct);
        AddApplicationDocumentCommand command = who switch
        {
            "another recruiter" => Add(application, new JobPostAccess(Guid.NewGuid(), All: false, Assigned: true, Managed: false)),
            // A hiring manager reads the post's candidates but does not change them.
            "the post's hiring manager" => Add(application, JobPostSeed.ManagerOf(post)),
            _ => Add(application, JobPostSeed.AdminAccess) with { ApplicationId = Guid.CreateVersion7() },
        };

        await Assert.ThrowsAsync<NotFoundException>(() => Handler(db).HandleAsync(command, ct));

        Assert.Empty(await StoredAsync(db, ct));
        Assert.Empty(_files.Checked);
    }
}
