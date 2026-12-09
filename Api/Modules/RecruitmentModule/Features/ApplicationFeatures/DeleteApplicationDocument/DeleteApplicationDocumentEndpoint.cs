using System.Security.Claims;
using Kernel.Auth;
using Kernel.CQRS;
using Kernel.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RecruitmentModule.Infrastructure.Authorization;

namespace RecruitmentModule.Features.ApplicationFeatures.DeleteApplicationDocument;

/// <summary>
/// <c>DELETE /api/v1/recruitment/applications/{applicationId}/documents/{documentId}</c>: a recruiter deletes a document
/// of a candidate on a post assigned to them, an administrator on any post (<see cref="JobPostAccess.Recruitable"/>); any
/// other document answers <c>404</c>. Hiring managers do not edit candidates, so the policy turns them away with
/// <c>403</c>. The delete cannot be undone, so the client must ask the user to confirm before it calls this.
/// </summary>
internal sealed class DeleteApplicationDocumentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder group) =>
        group.MapGroup("/applications")
            .RequireStaff(StaffPolicies.Recruiter)
            .MapDelete("/{applicationId:guid}/documents/{documentId:guid}", static async (
                Guid applicationId,
                Guid documentId,
                ClaimsPrincipal user,
                ICommandHandler<DeleteApplicationDocumentCommand> handler,
                CancellationToken ct) =>
            {
                DeleteApplicationDocumentCommand command = new() // manual map (ADR-A012)
                {
                    ApplicationId = applicationId,
                    DocumentId = documentId,
                    Access = JobPostAccess.Of(user),
                };
                await handler.HandleAsync(command, ct);
                return Results.NoContent();
            })
            .WithName("DeleteApplicationDocument")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}
