using System.Security.Claims;
using Kernel.Auth;
using Kernel.CQRS;
using Kernel.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RecruitmentModule.Domain;
using RecruitmentModule.Infrastructure.Authorization;

namespace RecruitmentModule.Features.ApplicationFeatures.CorrectApplicationStatus;

/// <summary>
/// <c>PUT /api/v1/recruitment/applications/{applicationId}/status/correction</c>: an administrator corrects a wrongly
/// recorded status to any other state (<see cref="ApplicationStatusMachine.Correct"/>), and the correction is written to
/// the status history. Administrators only: the policy turns every other role away with <c>403</c>. An unknown candidate
/// answers <c>404</c>; the state the candidate already is in, or a stale <c>version</c>, <c>409</c>.
/// </summary>
internal sealed class CorrectApplicationStatusEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder group) =>
        group.MapGroup("/applications")
            .RequireStaff(StaffPolicies.Admin)
            .MapPut("/{applicationId:guid}/status/correction", static async (
                Guid applicationId,
                CorrectApplicationStatusRequest request,
                ClaimsPrincipal user,
                ICommandHandler<CorrectApplicationStatusCommand, CorrectApplicationStatusResponse> handler,
                CancellationToken ct) =>
            {
                CorrectApplicationStatusCommand command = new() // manual map (ADR-A012)
                {
                    ApplicationId = applicationId,
                    Access = JobPostAccess.Of(user),
                    ActorName = user.GetStaffDisplayName(),
                    Status = request.Status,
                    Version = request.Version,
                };
                return Results.Ok(await handler.HandleAsync(command, ct));
            })
            .WithName("CorrectApplicationStatus")
            .Produces<CorrectApplicationStatusResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}
