using System.Security.Claims;
using Kernel.Auth;
using Kernel.CQRS;
using Kernel.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RecruitmentModule.Infrastructure.Authorization;

namespace RecruitmentModule.Features.ApplicationFeatures.ReplaceApplicationDocument;

/// <summary>
/// <c>PUT /api/v1/recruitment/applications/{applicationId}/documents/{documentId}</c>: a recruiter replaces the file of a
/// document of a candidate on a post assigned to them, an administrator on any post
/// (<see cref="JobPostAccess.Recruitable"/>); any other document answers <c>404</c>. Hiring managers do not edit
/// candidates, so the policy turns them away with <c>403</c>. A file that fails the type or size check is <c>400</c> on
/// <c>fileId</c>, and the document keeps its current file.
/// </summary>
internal sealed class ReplaceApplicationDocumentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder group) =>
        group.MapGroup("/applications")
            .RequireStaff(StaffPolicies.Recruiter)
            .MapPut("/{applicationId:guid}/documents/{documentId:guid}", static async (
                Guid applicationId,
                Guid documentId,
                ReplaceApplicationDocumentRequest request,
                ClaimsPrincipal user,
                ICommandHandler<ReplaceApplicationDocumentCommand, ReplaceApplicationDocumentResponse> handler,
                CancellationToken ct) =>
            {
                ReplaceApplicationDocumentCommand command = new() // manual map (ADR-A012)
                {
                    ApplicationId = applicationId,
                    DocumentId = documentId,
                    Access = JobPostAccess.Of(user),
                    FileId = request.FileId,
                    Version = request.Version,
                };
                return Results.Ok(await handler.HandleAsync(command, ct));
            })
            .WithName("ReplaceApplicationDocument")
            .Produces<ReplaceApplicationDocumentResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}
