using System.Security.Claims;
using Kernel.Auth;
using Kernel.CQRS;
using Kernel.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RecruitmentModule.Domain;
using RecruitmentModule.Infrastructure.Authorization;

namespace RecruitmentModule.Features.ApplicationFeatures.ChangeApplicationStatus;

/// <summary>
/// <c>PUT /api/v1/recruitment/applications/{applicationId}/status</c>: a staff member moves a candidate to another state,
/// as <see cref="ApplicationStatusMachine"/> allows. Any staff role passes the policy, since the recruiter, the hiring
/// manager and the administrator each have moves of their own; the machine then decides the move. A candidate outside
/// the caller's reach, or in <c>nová žiadosť</c> for a hiring manager, answers <c>404</c>; a move that is not the
/// caller's <c>403</c>; a move that does not exist, or a stale <c>version</c>, <c>409</c>.
/// </summary>
internal sealed class ChangeApplicationStatusEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder group) =>
        group.MapGroup("/applications")
            .RequireStaff()
            .MapPut("/{applicationId:guid}/status", static async (
                Guid applicationId,
                ChangeApplicationStatusRequest request,
                ClaimsPrincipal user,
                ICommandHandler<ChangeApplicationStatusCommand, ChangeApplicationStatusResponse> handler,
                CancellationToken ct) =>
            {
                ChangeApplicationStatusCommand command = new() // manual map (ADR-A012)
                {
                    ApplicationId = applicationId,
                    Access = JobPostAccess.Of(user),
                    ActorName = user.GetStaffDisplayName(),
                    Status = request.Status,
                    Version = request.Version,
                };
                return Results.Ok(await handler.HandleAsync(command, ct));
            })
            .WithName("ChangeApplicationStatus")
            .Produces<ChangeApplicationStatusResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}
