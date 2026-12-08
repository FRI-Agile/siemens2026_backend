using Kernel.Events;
using Kernel.Exceptions;
using Kernel.Outbox;
using Microsoft.EntityFrameworkCore;
using RecruitmentModule.Domain;
using RecruitmentModule.Domain.Entity;
using RecruitmentModule.Features.ApplicationFeatures.DeleteApplicationDocument;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Authorization;
using Tests.FilesModule;
using Tests.RecruitmentModule.Features.JobPostFeatures;
using Tests.RecruitmentModule.Infrastructure;
using Tests.Shared;
using Tests.Shared.Outbox;

namespace Tests.RecruitmentModule.Features.ApplicationFeatures.DeleteApplicationDocument;

/// <summary>
/// Deleting a candidate's document: the one document goes and the others stay, and the delete reaches the outbox, which
/// releases its file. Only the post's recruiter or an administrator may do it, and only to a document of that candidate.
/// </summary>
public class DeleteApplicationDocumentHandlerTests
{
    private static DeleteApplicationDocumentHandler Handler(RecruitmentDbContext db) => new(db);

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

    private static DeleteApplicationDocumentCommand Delete(Application application, ApplicationDocument document,
        JobPostAccess access) => new()
    {
        ApplicationId = application.Id,
        DocumentId = document.Id,
        Access = access,
    };

    [Fact]
    public async Task The_posts_recruiter_deletes_the_document_leaving_the_others()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application, ApplicationDocument cv, ApplicationDocument letter) = await SeedAsync(db, ct);

        await Handler(db).HandleAsync(Delete(application, cv, JobPostSeed.RecruiterOf(post)), ct);

        await using RecruitmentDbContext read = TestDb.NewContextOnSameDb<RecruitmentDbContext>(db);
        ApplicationDocument left = await read.ApplicationDocuments.SingleAsync(ct);
        Assert.Equal(letter.Id, left.Id);
        Assert.Equal(1, await read.Applications.CountAsync(ct));
    }

    [Fact]
    public async Task An_administrator_deletes_a_document_on_any_post()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (_, Application application, ApplicationDocument cv, _) = await SeedAsync(db, ct);

        await Handler(db).HandleAsync(Delete(application, cv, JobPostSeed.AdminAccess), ct);

        await using RecruitmentDbContext read = TestDb.NewContextOnSameDb<RecruitmentDbContext>(db);
        Assert.False(await read.ApplicationDocuments.AnyAsync(d => d.Id == cv.Id, ct));
    }

    [Fact]
    public async Task The_delete_reaches_the_outbox_with_its_file_and_who_did_it()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        Guid staff = Guid.NewGuid();
        string connectionString = TestDb.NewDatabase();
        ChangeCaptureInterceptor capture = new(new StubActor(Actor.ForUser(staff)), new CountingSignal(),
            new FixedTime(DateTimeOffset.UtcNow));
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContextOn(connectionString, capture);
        (JobPost post, Application application, ApplicationDocument cv, _) = await SeedAsync(db, ct);

        using (EventScope.Begin(ModuleEvents.ApplicationDocumentDeleted))
            await Handler(db).HandleAsync(Delete(application, cv, JobPostSeed.RecruiterOf(post)), ct);

        await using RecruitmentDbContext read = TestDb.NewRecruitmentContextOn(connectionString);
        OutboxMessage row = await read.OutboxMessages.SingleAsync(m => m.Action == ChangeAction.Delete, ct);
        Assert.Equal(("application_document", cv.Id.ToString(), ModuleEvents.ApplicationDocumentDeleted, (Guid?)staff),
            (row.EntityType, row.EntityId, row.Event, row.ActorUserId));
        Assert.Contains(cv.FileId.ToString(), row.OldValue);
        Assert.Null(row.NewValue);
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
        DeleteApplicationDocumentCommand command = who switch
        {
            "another recruiter" => Delete(application, cv,
                new JobPostAccess(Guid.NewGuid(), All: false, Assigned: true, Managed: false)),
            // A hiring manager reads the post's candidates but does not change them.
            "the post's hiring manager" => Delete(application, cv, JobPostSeed.ManagerOf(post)),
            // The document exists and the caller may work the post, but it is not this candidate's.
            "another candidate's document" => Delete(application, cv, JobPostSeed.RecruiterOf(post)) with { ApplicationId = other.Id },
            _ => Delete(application, cv, JobPostSeed.AdminAccess) with { DocumentId = Guid.CreateVersion7() },
        };

        await Assert.ThrowsAsync<NotFoundException>(() => Handler(db).HandleAsync(command, ct));

        await using RecruitmentDbContext read = TestDb.NewContextOnSameDb<RecruitmentDbContext>(db);
        Assert.Equal(2, await read.ApplicationDocuments.CountAsync(ct));
    }

    [Fact]
    public async Task A_document_already_deleted_is_not_found()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await using RecruitmentDbContext db = TestDb.NewRecruitmentContext();
        (JobPost post, Application application, ApplicationDocument cv, _) = await SeedAsync(db, ct);
        await Handler(db).HandleAsync(Delete(application, cv, JobPostSeed.RecruiterOf(post)), ct);
        db.ChangeTracker.Clear();

        await Assert.ThrowsAsync<NotFoundException>(() =>
            Handler(db).HandleAsync(Delete(application, cv, JobPostSeed.RecruiterOf(post)), ct));
    }
}
