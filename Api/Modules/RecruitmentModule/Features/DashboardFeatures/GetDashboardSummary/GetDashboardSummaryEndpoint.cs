using System.Security.Claims;
using Kernel.Auth;
using Kernel.CQRS;
using Kernel.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RecruitmentModule.Infrastructure.Authorization;

namespace RecruitmentModule.Features.DashboardFeatures.GetDashboardSummary;

/// <summary>
/// <c>GET /api/v1/recruitment/dashboard/summary</c>: the head of the staff dashboard (<i>hlavný prehľad</i>), how many
/// open job posts are within the caller's reach (<see cref="JobPostAccess"/>: an administrator the whole system, a hiring
/// manager their own, a recruiter the ones assigned to them) and their candidates by status. Read once when the
/// dashboard opens; the posts come a page at a time from <c>GET /dashboard/job-posts</c>. Any staff member.
/// </summary>
internal sealed class GetDashboardSummaryEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder group) =>
        group.MapGroup("/dashboard")
            .RequireStaff()
            .MapGet("/summary", static async (
                ClaimsPrincipal user,
                IQueryHandler<GetDashboardSummaryQuery, GetDashboardSummaryResponse> handler,
                CancellationToken ct) =>
            {
                GetDashboardSummaryQuery query = new() { Access = JobPostAccess.Of(user) }; // manual map (ADR-A012)
                return Results.Ok(await handler.HandleAsync(query, ct));
            })
            .WithName("GetDashboardSummary")
            .Produces<GetDashboardSummaryResponse>(StatusCodes.Status200OK);
}
