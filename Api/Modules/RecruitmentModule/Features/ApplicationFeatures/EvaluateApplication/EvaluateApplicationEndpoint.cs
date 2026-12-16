using System.Security.Claims;
using Kernel.Auth;
using Kernel.CQRS;
using Kernel.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RecruitmentModule.Infrastructure.Authorization;

namespace RecruitmentModule.Features.ApplicationFeatures.EvaluateApplication;

/// <summary>
/// <c>POST /api/v1/recruitment/applications/{applicationId}/evaluations</c>: a staff member evaluates a candidate. Every
/// staff role passes the policy; the handler then lets each evaluate only the candidates it reaches
/// (<see cref="JobPostAccess.Filter"/>): an administrator on any post, a recruiter on the posts assigned to them, a
/// hiring manager on the posts they are the hiring manager of. Any other candidate, or one in <c>nová žiadosť</c> for a
/// hiring manager, answers <c>404</c>; a mark outside 1 to 5, an unknown recommendation or an empty comment <c>400</c>; a
/// second evaluation of the same candidate by the same staff member <c>409</c>.
/// </summary>
internal sealed class EvaluateApplicationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder group) =>
        group.MapGroup("/applications")
            .RequireStaff()
            .MapPost("/{applicationId:guid}/evaluations", static async (
                Guid applicationId,
                EvaluateApplicationRequest request,
                ClaimsPrincipal user,
                ICommandHandler<EvaluateApplicationCommand, EvaluateApplicationResponse> handler,
                CancellationToken ct) =>
            {
                EvaluateApplicationCommand command = new() // manual map (ADR-A012)
                {
                    ApplicationId = applicationId,
                    Access = JobPostAccess.Of(user),
                    ActorName = user.GetStaffDisplayName(),
                    Rating = request.Rating,
                    Recommendation = request.Recommendation,
                    Comment = request.Comment,
                };
                EvaluateApplicationResponse result = await handler.HandleAsync(command, ct);

                // No Location: there is no endpoint reading a single evaluation.
                return Results.Created((string?)null, result);
            })
            .WithName("EvaluateApplication")
            .Produces<EvaluateApplicationResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}
