using System.Security.Claims;
using Kernel.Auth;
using Kernel.CQRS;
using Kernel.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RecruitmentModule.Infrastructure.Authorization;

namespace RecruitmentModule.Features.ApplicationFeatures.AddApplicationDocument;

/// <summary>
/// <c>POST /api/v1/recruitment/applications/{applicationId}/documents</c>: a recruiter attaches a document to a candidate
/// on a post assigned to them, an administrator to one on any post (<see cref="JobPostAccess.Recruitable"/>); any other
/// candidate answers <c>404</c>. Hiring managers do not edit candidates, so the policy turns them away with <c>403</c>. A
/// file that fails the type or size check is <c>400</c> on <c>fileId</c>; a second CV or cover letter, or a fourth other
/// document, is <c>409</c>.
/// </summary>
internal sealed class AddApplicationDocumentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder group) =>
        group.MapGroup("/applications")
            .RequireStaff(StaffPolicies.Recruiter)
            .MapPost("/{applicationId:guid}/documents", static async (
                Guid applicationId,
                AddApplicationDocumentRequest request,
                ClaimsPrincipal user,
                ICommandHandler<AddApplicationDocumentCommand, AddApplicationDocumentResponse> handler,
                CancellationToken ct) =>
            {
                AddApplicationDocumentCommand command = new() // manual map (ADR-A012)
                {
                    ApplicationId = applicationId,
                    Access = JobPostAccess.Of(user),
                    Type = request.Type,
                    FileId = request.FileId,
                };
                AddApplicationDocumentResponse result = await handler.HandleAsync(command, ct);

                // No Location: a document is read as part of its candidate, GET /applications/{applicationId}.
                return Results.Created((string?)null, result);
            })
            .WithName("AddApplicationDocument")
            .Produces<AddApplicationDocumentResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}
