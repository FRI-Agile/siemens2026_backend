using System.Net.Http.Json;
using System.Text.Json;
using ApiService.Infrastructure.ExceptionHandlers;
using Kernel.Auth;
using Kernel.CQRS;
using Kernel.Endpoints;
using Kernel.Files;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RecruitmentModule.Domain.Entity;
using RecruitmentModule.Features.ApplicationFeatures.ReplaceApplicationDocument;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Entra;
using RecruitmentModule.Infrastructure.Files;
using Tests.ApiService.Infrastructure.Auth;
using Tests.RecruitmentModule.Features.JobPostFeatures;
using Tests.RecruitmentModule.Infrastructure;
using Tests.RecruitmentModule.Infrastructure.Entra;
using Tests.Shared;
using ValidationException = Kernel.Exceptions.ValidationException;

namespace Tests.RecruitmentModule.Features.ApplicationFeatures.ReplaceApplicationDocument;

/// <summary>
/// <c>PUT /applications/{id}/documents/{documentId}</c> as the token decides: an administrator replaces any candidate's
/// document, a recruiter those of a post assigned to them; another recruiter's is <c>404</c>, a hiring manager
/// <c>403</c> and a caller without a token <c>401</c>. A missing or refused file is <c>400</c> on <c>FileId</c>, and the
/// document keeps its file.
/// </summary>
public class ReplaceApplicationDocumentEndpointTests
{
    private static readonly Guid Me = Guid.Parse(StaffTokens.ObjectId);

    /// <summary>The upload that is too large; every other file passes, as one that landed would.</summary>
    private static readonly Guid TooLarge = Guid.CreateVersion7();

    private sealed class FakeFileReferences : IFileReferences
    {
        public Task<ReferencedFile> ValidateAsync(
            Guid fileId, string field, IReadOnlyCollection<string> acceptedPurposes, CancellationToken ct = default) =>
            fileId == TooLarge
                ? throw ValidationException.ForField(field, "Súbor je väčší ako 10 MB. Nahrajte menší súbor.")
                : Task.FromResult(new ReferencedFile(fileId, ApplicationDocumentPurpose.PurposeKey, "cv-2026.pdf",
                    "application/pdf", 2048));
    }

    private static async Task<(WebApplication App, Application Application, ApplicationDocument Document, string ConnectionString)>
        StartHostAsync(JobPost post, CancellationToken ct)
    {
        string connectionString = TestDb.NewDatabase();

        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.AddTestStaffAuthentication();
        builder.Services.AddValidation();
        builder.Services.AddProblemDetails();
        builder.Services.AddExceptionHandler<AppExceptionHandler>();
        builder.Services.AddDbContext<RecruitmentDbContext>(o => o.UseNpgsql(connectionString));
        builder.Services.AddCqrsHandlers(typeof(ReplaceApplicationDocumentHandler).Assembly);
        builder.Services.AddCqrsDecorators();
        builder.Services.AddSingleton<IStaffDirectory>(new FakeStaffDirectory());
        builder.Services.AddSingleton<IFileReferences>(new FakeFileReferences());

        WebApplication app = builder.Build();
        app.UseExceptionHandler();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGroup("").MapEndpoints(typeof(ReplaceApplicationDocumentHandler).Assembly);
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync(ct);

        using IServiceScope scope = app.Services.CreateScope();
        RecruitmentDbContext db = scope.ServiceProvider.GetRequiredService<RecruitmentDbContext>();
        await JobPostSeed.AddAsync(db, ct, post);
        Application application = ApplicationSeed.Application(post);
        ApplicationDocument document = ApplicationSeed.Document();
        application.Documents = [document];
        db.Applications.Add(application);
        await db.SaveChangesAsync(ct);
        return (app, application, document, connectionString);
    }

    private static HttpClient As(WebApplication app, string role) =>
        StaffTokens.Client(app, StaffTokens.Token(StaffTokens.Claims(role)));

    private static string Path(Application application, ApplicationDocument document) =>
        $"/applications/{application.Id}/documents/{document.Id}";

    private static async Task<Guid> StoredFileIdAsync(string connectionString, CancellationToken ct)
    {
        await using RecruitmentDbContext read = TestDb.NewRecruitmentContextOn(connectionString);
        return (await read.ApplicationDocuments.SingleAsync(ct)).FileId;
    }

    public static TheoryData<string, Guid, HttpStatusCode> Callers => new()
    {
        // role, the post's recruiter, the answer
        { StaffRoles.Admin, Guid.NewGuid(), HttpStatusCode.OK },
        { StaffRoles.Recruiter, Me, HttpStatusCode.OK },
        { StaffRoles.Recruiter, Guid.NewGuid(), HttpStatusCode.NotFound },
        { StaffRoles.HiringManager, Me, HttpStatusCode.Forbidden },
    };

    [Theory]
    [MemberData(nameof(Callers))]
    public async Task The_token_decides_who_replaces_which_document(string role, Guid recruiterId, HttpStatusCode expected)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        JobPost post = JobPostSeed.Post("Product Owner");
        post.RecruiterId = recruiterId;
        post.HiringManagerId = Me;
        (WebApplication app, Application application, ApplicationDocument document, string connectionString) =
            await StartHostAsync(post, ct);
        await using WebApplication _app = app;
        using HttpClient client = As(app, role);
        Guid newer = Guid.CreateVersion7();

        using HttpResponseMessage response =
            await client.PutAsJsonAsync(Path(application, document), new { fileId = newer, version = 1 }, ct);

        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.OK)
        {
            JsonElement replaced = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct)).RootElement;
            Assert.Equal((newer, "cv-2026.pdf", 2),
                (replaced.GetProperty("fileId").GetGuid(), replaced.GetProperty("fileName").GetString(),
                    replaced.GetProperty("version").GetInt32()));
        }
        Assert.Equal(expected == HttpStatusCode.OK ? newer : document.FileId, await StoredFileIdAsync(connectionString, ct));
    }

    public static TheoryData<string> BadFiles => new() { "missing", "too large" };

    [Theory]
    [MemberData(nameof(BadFiles))]
    public async Task A_missing_or_refused_file_is_400_on_FileId_and_keeps_the_document(string which)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        (WebApplication app, Application application, ApplicationDocument document, string connectionString) =
            await StartHostAsync(JobPostSeed.Post("Product Owner"), ct);
        await using WebApplication _app = app;
        using HttpClient client = As(app, StaffRoles.Admin);
        object body = which == "missing" ? new { version = 1 } : new { fileId = TooLarge, version = 1 };

        using HttpResponseMessage response = await client.PutAsJsonAsync(Path(application, document), body, ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        JsonElement errors = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct)).RootElement.GetProperty("errors");
        Assert.Equal(["FileId"], errors.EnumerateObject().Select(e => e.Name));
        Assert.Equal(document.FileId, await StoredFileIdAsync(connectionString, ct));
    }

    [Fact]
    public async Task A_stale_version_is_409()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        (WebApplication app, Application application, ApplicationDocument document, _) =
            await StartHostAsync(JobPostSeed.Post("Product Owner"), ct);
        await using WebApplication _app = app;
        using HttpClient client = As(app, StaffRoles.Admin);
        using HttpResponseMessage first = await client.PutAsJsonAsync(Path(application, document),
            new { fileId = Guid.CreateVersion7(), version = 1 }, ct);

        using HttpResponseMessage second = await client.PutAsJsonAsync(Path(application, document),
            new { fileId = Guid.CreateVersion7(), version = 1 }, ct);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.Conflict), (first.StatusCode, second.StatusCode));
    }

    [Fact]
    public async Task Without_a_token_is_401()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        (WebApplication app, Application application, ApplicationDocument document, _) =
            await StartHostAsync(JobPostSeed.Post("Product Owner"), ct);
        await using WebApplication _app = app;
        using HttpClient client = StaffTokens.Client(app);

        using HttpResponseMessage response = await client.PutAsJsonAsync(Path(application, document),
            new { fileId = Guid.CreateVersion7(), version = 1 }, ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
