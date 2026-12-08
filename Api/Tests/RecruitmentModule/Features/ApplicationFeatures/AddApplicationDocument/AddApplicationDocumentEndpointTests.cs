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
using RecruitmentModule.Domain;
using RecruitmentModule.Domain.Entity;
using RecruitmentModule.Features.ApplicationFeatures.AddApplicationDocument;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Entra;
using RecruitmentModule.Infrastructure.Files;
using Tests.ApiService.Infrastructure.Auth;
using Tests.RecruitmentModule.Features.JobPostFeatures;
using Tests.RecruitmentModule.Infrastructure;
using Tests.RecruitmentModule.Infrastructure.Entra;
using Tests.Shared;
using ValidationException = Kernel.Exceptions.ValidationException;

namespace Tests.RecruitmentModule.Features.ApplicationFeatures.AddApplicationDocument;

/// <summary>
/// <c>POST /applications/{id}/documents</c> as the token decides: an administrator attaches a document to any candidate,
/// a recruiter to those of a post assigned to them (<c>201</c>); another recruiter's is <c>404</c>, a hiring manager
/// <c>403</c> and a caller without a token <c>401</c>. A missing type or file, an unknown type and a refused file are
/// <c>400</c>, a second CV <c>409</c>, and none of them adds anything.
/// </summary>
public class AddApplicationDocumentEndpointTests
{
    private static readonly Guid Me = Guid.Parse(StaffTokens.ObjectId);

    /// <summary>The upload of the wrong type; every other file passes, as one that landed would.</summary>
    private static readonly Guid WrongType = Guid.CreateVersion7();

    private sealed class FakeFileReferences : IFileReferences
    {
        public Task<ReferencedFile> ValidateAsync(
            Guid fileId, string field, IReadOnlyCollection<string> acceptedPurposes, CancellationToken ct = default) =>
            fileId == WrongType
                ? throw ValidationException.ForField(field, "Súbor musí byť PDF, Word, JPEG alebo PNG.")
                : Task.FromResult(new ReferencedFile(fileId, ApplicationDocumentPurpose.PurposeKey, "cv.pdf",
                    "application/pdf", 1024));
    }

    private static async Task<(WebApplication App, Application Application, string ConnectionString)> StartHostAsync(
        JobPost post, CancellationToken ct, params ApplicationDocument[] documents)
    {
        string connectionString = TestDb.NewDatabase();

        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.AddTestStaffAuthentication();
        builder.Services.AddValidation();
        builder.Services.AddProblemDetails();
        builder.Services.AddExceptionHandler<AppExceptionHandler>();
        builder.Services.AddDbContext<RecruitmentDbContext>(o => o.UseNpgsql(connectionString));
        builder.Services.AddCqrsHandlers(typeof(AddApplicationDocumentHandler).Assembly);
        builder.Services.AddCqrsDecorators();
        builder.Services.AddSingleton<IStaffDirectory>(new FakeStaffDirectory());
        builder.Services.AddSingleton<IFileReferences>(new FakeFileReferences());

        WebApplication app = builder.Build();
        app.UseExceptionHandler();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGroup("").MapEndpoints(typeof(AddApplicationDocumentHandler).Assembly);
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync(ct);

        using IServiceScope scope = app.Services.CreateScope();
        RecruitmentDbContext db = scope.ServiceProvider.GetRequiredService<RecruitmentDbContext>();
        await JobPostSeed.AddAsync(db, ct, post);
        Application application = ApplicationSeed.Application(post);
        application.Documents = [.. documents];
        db.Applications.Add(application);
        await db.SaveChangesAsync(ct);
        return (app, application, connectionString);
    }

    private static HttpClient As(WebApplication app, string role) =>
        StaffTokens.Client(app, StaffTokens.Token(StaffTokens.Claims(role)));

    private static string Path(Application application) => $"/applications/{application.Id}/documents";

    private static async Task<int> DocumentCountAsync(string connectionString, CancellationToken ct)
    {
        await using RecruitmentDbContext read = TestDb.NewRecruitmentContextOn(connectionString);
        return await read.ApplicationDocuments.CountAsync(ct);
    }

    public static TheoryData<string, Guid, HttpStatusCode> Callers => new()
    {
        // role, the post's recruiter, the answer
        { StaffRoles.Admin, Guid.NewGuid(), HttpStatusCode.Created },
        { StaffRoles.Recruiter, Me, HttpStatusCode.Created },
        { StaffRoles.Recruiter, Guid.NewGuid(), HttpStatusCode.NotFound },
        { StaffRoles.HiringManager, Me, HttpStatusCode.Forbidden },
    };

    [Theory]
    [MemberData(nameof(Callers))]
    public async Task The_token_decides_who_attaches_documents_to_which_candidate(
        string role, Guid recruiterId, HttpStatusCode expected)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        JobPost post = JobPostSeed.Post("Product Owner");
        post.RecruiterId = recruiterId;
        post.HiringManagerId = Me;
        (WebApplication app, Application application, string connectionString) = await StartHostAsync(post, ct);
        await using WebApplication _app = app;
        using HttpClient client = As(app, role);
        Guid fileId = Guid.CreateVersion7();

        using HttpResponseMessage response = await client.PostAsJsonAsync(Path(application),
            new { type = ApplicationDocumentTypes.Cv, fileId }, ct);

        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.Created)
        {
            JsonElement added = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct)).RootElement;
            Assert.Equal((ApplicationDocumentTypes.Cv, fileId, "cv.pdf", 1),
                (added.GetProperty("type").GetString(), added.GetProperty("fileId").GetGuid(),
                    added.GetProperty("fileName").GetString(), added.GetProperty("version").GetInt32()));
        }
        Assert.Equal(expected == HttpStatusCode.Created ? 1 : 0, await DocumentCountAsync(connectionString, ct));
    }

    public static TheoryData<string, string[]> BadBodies => new()
    {
        { "missing", ["FileId", "Type"] },
        { "unknown type", ["Type"] },
        { "wrong file", ["FileId"] },
    };

    [Theory]
    [MemberData(nameof(BadBodies))]
    public async Task A_missing_or_invalid_type_or_file_is_400_and_adds_nothing(string which, string[] fields)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        (WebApplication app, Application application, string connectionString) =
            await StartHostAsync(JobPostSeed.Post("Product Owner"), ct);
        await using WebApplication _app = app;
        using HttpClient client = As(app, StaffRoles.Admin);
        object body = which switch
        {
            "missing" => new { },
            "unknown type" => new { type = "cv", fileId = Guid.CreateVersion7() },
            _ => (object)new { type = ApplicationDocumentTypes.Other, fileId = WrongType },
        };

        using HttpResponseMessage response = await client.PostAsJsonAsync(Path(application), body, ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        JsonElement errors = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct)).RootElement.GetProperty("errors");
        Assert.Equal(fields, errors.EnumerateObject().Select(e => e.Name).Order());
        Assert.Equal(0, await DocumentCountAsync(connectionString, ct));
    }

    [Fact]
    public async Task A_second_cv_is_409()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        (WebApplication app, Application application, string connectionString) =
            await StartHostAsync(JobPostSeed.Post("Product Owner"), ct, ApplicationSeed.Document());
        await using WebApplication _app = app;
        using HttpClient client = As(app, StaffRoles.Admin);

        using HttpResponseMessage response = await client.PostAsJsonAsync(Path(application),
            new { type = ApplicationDocumentTypes.Cv, fileId = Guid.CreateVersion7() }, ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(1, await DocumentCountAsync(connectionString, ct));
    }

    [Fact]
    public async Task Without_a_token_is_401()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        (WebApplication app, Application application, _) = await StartHostAsync(JobPostSeed.Post("Product Owner"), ct);
        await using WebApplication _app = app;
        using HttpClient client = StaffTokens.Client(app);

        using HttpResponseMessage response = await client.PostAsJsonAsync(Path(application),
            new { type = ApplicationDocumentTypes.Cv, fileId = Guid.CreateVersion7() }, ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
