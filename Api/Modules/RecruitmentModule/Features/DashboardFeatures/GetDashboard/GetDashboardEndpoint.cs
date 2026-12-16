using System.Security.Claims;
using Kernel.Auth;
using Kernel.CQRS;
using Kernel.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RecruitmentModule.Infrastructure.Authorization;

namespace RecruitmentModule.Features.DashboardFeatures.GetDashboard;

/// <summary>
/// <c>GET /api/v1/recruitment/dashboard</c>: the staff dashboard (<i>hlavný prehľad</i>), the open job posts within the
/// caller's reach (<see cref="JobPostAccess"/>: an administrator the whole system, a hiring manager their own, a recruiter
/// the ones assigned to them), their candidates by status, and each post's filled places and hires. Any staff member.
/// </summary>
internal sealed class GetDashboardEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder group) =>
        group.MapGroup("/dashboard")
            .RequireStaff()
            .MapGet("", static async (
                ClaimsPrincipal user,
                IQueryHandler<GetDashboardQuery, GetDashboardResponse> handler,
                CancellationToken ct) =>
            {
                GetDashboardQuery query = new() { Access = JobPostAccess.Of(user) }; // manual map (ADR-A012)
                return Results.Ok(await handler.HandleAsync(query, ct));
            })
            .WithName("GetDashboard")
            .Produces<GetDashboardResponse>(StatusCodes.Status200OK)
            .ProducesLink(StatusCodes.Status200OK, "ListApplications", ("jobPostId", "$response.body#/openJobPosts/0/id"))
            .ProducesLink(StatusCodes.Status200OK, "GetApplication", ("applicationId", "$response.body#/openJobPosts/0/hires/0/id"));
}
