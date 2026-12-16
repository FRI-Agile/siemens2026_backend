using System.Security.Claims;
using Kernel.Auth;
using Kernel.CQRS;
using Kernel.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RecruitmentModule.Infrastructure.Authorization;

namespace RecruitmentModule.Features.ApplicationFeatures.DeleteApplicationEvaluation;

/// <summary>
/// <c>DELETE /api/v1/recruitment/applications/{applicationId}/evaluations/{evaluationId}</c>: a staff member deletes their
/// own evaluation of a candidate they reach (<see cref="JobPostAccess.Filter"/>). A candidate outside their reach, or an
/// evaluation that is not this candidate's, answers <c>404</c>; someone else's evaluation <c>403</c>, an administrator's
/// included. The delete cannot be undone, so the client must ask the user to confirm before it calls this.
/// </summary>
internal sealed class DeleteApplicationEvaluationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder group) =>
        group.MapGroup("/applications")
            .RequireStaff()
            .MapDelete("/{applicationId:guid}/evaluations/{evaluationId:guid}", static async (
                Guid applicationId,
                Guid evaluationId,
                ClaimsPrincipal user,
                ICommandHandler<DeleteApplicationEvaluationCommand> handler,
                CancellationToken ct) =>
            {
                DeleteApplicationEvaluationCommand command = new() // manual map (ADR-A012)
                {
                    ApplicationId = applicationId,
                    EvaluationId = evaluationId,
                    Access = JobPostAccess.Of(user),
                };
                await handler.HandleAsync(command, ct);
                return Results.NoContent();
            })
            .WithName("DeleteApplicationEvaluation")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}
