using System.Security.Claims;
using Kernel.Auth;
using Kernel.CQRS;
using Kernel.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RecruitmentModule.Features.ApplicationFeatures.GetApplicationEvaluations;
using RecruitmentModule.Infrastructure.Authorization;

namespace RecruitmentModule.Features.ApplicationFeatures.UpdateApplicationEvaluation;

/// <summary>
/// <c>PUT /api/v1/recruitment/applications/{applicationId}/evaluations/{evaluationId}</c>: a staff member changes their
/// own evaluation of a candidate they reach (<see cref="JobPostAccess.Filter"/>). A candidate outside their reach, or an
/// evaluation that is not this candidate's, answers <c>404</c>; someone else's evaluation <c>403</c>, an administrator's
/// included; a stale <c>version</c> <c>409</c>; an invalid mark, recommendation or comment <c>400</c>.
/// </summary>
internal sealed class UpdateApplicationEvaluationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder group) =>
        group.MapGroup("/applications")
            .RequireStaff()
            .MapPut("/{applicationId:guid}/evaluations/{evaluationId:guid}", static async (
                Guid applicationId,
                Guid evaluationId,
                UpdateApplicationEvaluationRequest request,
                ClaimsPrincipal user,
                ICommandHandler<UpdateApplicationEvaluationCommand, ApplicationEvaluationItem> handler,
                CancellationToken ct) =>
            {
                UpdateApplicationEvaluationCommand command = new() // manual map (ADR-A012)
                {
                    ApplicationId = applicationId,
                    EvaluationId = evaluationId,
                    Access = JobPostAccess.Of(user),
                    Rating = request.Rating,
                    Recommendation = request.Recommendation,
                    Comment = request.Comment,
                    Version = request.Version,
                };
                return Results.Ok(await handler.HandleAsync(command, ct));
            })
            .WithName("UpdateApplicationEvaluation")
            .Produces<ApplicationEvaluationItem>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}
