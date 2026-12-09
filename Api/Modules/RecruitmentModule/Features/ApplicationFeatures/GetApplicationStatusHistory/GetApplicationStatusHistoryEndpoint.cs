using System.Security.Claims;
using Kernel.Auth;
using Kernel.CQRS;
using Kernel.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RecruitmentModule.Infrastructure.Authorization;

namespace RecruitmentModule.Features.ApplicationFeatures.GetApplicationStatusHistory;

/// <summary>
/// <c>GET /api/v1/recruitment/applications/{applicationId}/status-history</c>: every move of one candidate between two
/// states, oldest first. A hiring manager on the posts they are the hiring manager of, an administrator on any post
/// (<see cref="JobPostAccess.Manageable"/>); a recruiter does not read the history, so the policy turns them away with
/// <c>403</c>. Any other candidate, or one in <c>nová žiadosť</c> for a hiring manager, answers <c>404</c>.
/// </summary>
internal sealed class GetApplicationStatusHistoryEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder group) =>
        group.MapGroup("/applications")
            .RequireStaff(StaffPolicies.HiringManager)
            .MapGet("/{applicationId:guid}/status-history", static async (
                Guid applicationId,
                ClaimsPrincipal user,
                IQueryHandler<GetApplicationStatusHistoryQuery, GetApplicationStatusHistoryResponse> handler,
                CancellationToken ct) =>
            {
                GetApplicationStatusHistoryQuery query = new() { ApplicationId = applicationId, Access = JobPostAccess.Of(user) }; // manual map (ADR-A012)
                return Results.Ok(await handler.HandleAsync(query, ct));
            })
            .WithName("GetApplicationStatusHistory")
            .Produces<GetApplicationStatusHistoryResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);
}
