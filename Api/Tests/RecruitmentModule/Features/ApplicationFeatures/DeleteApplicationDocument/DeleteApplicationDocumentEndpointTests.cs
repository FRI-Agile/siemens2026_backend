using ApiService.Infrastructure.ExceptionHandlers;
using Kernel.Auth;
using Kernel.CQRS;
using Kernel.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RecruitmentModule.Domain.Entity;
using RecruitmentModule.Features.ApplicationFeatures.DeleteApplicationDocument;
using RecruitmentModule.Infrastructure;
using RecruitmentModule.Infrastructure.Entra;
using Tests.ApiService.Infrastructure.Auth;
using Tests.RecruitmentModule.Features.JobPostFeatures;
using Tests.RecruitmentModule.Infrastructure;
using Tests.RecruitmentModule.Infrastructure.Entra;
using Tests.Shared;

namespace Tests.RecruitmentModule.Features.ApplicationFeatures.DeleteApplicationDocument;

/// <summary>
/// <c>DELETE /applications/{id}/documents/{documentId}</c> as the token decides: an administrator deletes any candidate's
/// document, a recruiter those of a post assigned to them (<c>204</c>); another recruiter's is <c>404</c>, a hiring
/// manager <c>403</c> and a caller without a token <c>401</c>.
/// </summary>
public class DeleteApplicationDocumentEndpointTests
{
    private static readonly Guid Me = Guid.Parse(StaffTokens.ObjectId);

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
        builder.Services.AddCqrsHandlers(typeof(DeleteApplicationDocumentHandler).Assembly);
        builder.Services.AddCqrsDecorators();
        builder.Services.AddSingleton<IStaffDirectory>(new FakeStaffDirectory());

        WebApplication app = builder.Build();
        app.UseExceptionHandler();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGroup("").MapEndpoints(typeof(DeleteApplicationDocumentHandler).Assembly);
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

    public static TheoryData<string, Guid, HttpStatusCode> Callers => new()
    {
        // role, the post's recruiter, the answer
        { StaffRoles.Admin, Guid.NewGuid(), HttpStatusCode.NoContent },
        { StaffRoles.Recruiter, Me, HttpStatusCode.NoContent },
        { StaffRoles.Recruiter, Guid.NewGuid(), HttpStatusCode.NotFound },
        { StaffRoles.HiringManager, Me, HttpStatusCode.Forbidden },
    };

    [Theory]
    [MemberData(nameof(Callers))]
    public async Task The_token_decides_who_deletes_which_document(string role, Guid recruiterId, HttpStatusCode expected)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        JobPost post = JobPostSeed.Post("Product Owner");
        post.RecruiterId = recruiterId;
        post.HiringManagerId = Me;
        (WebApplication app, Application application, ApplicationDocument document, string connectionString) =
            await StartHostAsync(post, ct);
        await using WebApplication _app = app;
        using HttpClient client = As(app, role);

        using HttpResponseMessage response =
            await client.DeleteAsync($"/applications/{application.Id}/documents/{document.Id}", ct);

        Assert.Equal(expected, response.StatusCode);
        await using RecruitmentDbContext read = TestDb.NewRecruitmentContextOn(connectionString);
        Assert.Equal(expected != HttpStatusCode.NoContent, await read.ApplicationDocuments.AnyAsync(ct));
    }

    [Fact]
    public async Task Without_a_token_is_401()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        (WebApplication app, Application application, ApplicationDocument document, _) =
            await StartHostAsync(JobPostSeed.Post("Product Owner"), ct);
        await using WebApplication _app = app;
        using HttpClient client = StaffTokens.Client(app);

        using HttpResponseMessage response =
            await client.DeleteAsync($"/applications/{application.Id}/documents/{document.Id}", ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
