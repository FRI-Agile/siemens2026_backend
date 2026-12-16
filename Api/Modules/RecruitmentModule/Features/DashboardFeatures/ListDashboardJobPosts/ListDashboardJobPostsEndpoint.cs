using System.Security.Claims;
using Kernel.Auth;
using Kernel.CQRS;
using Kernel.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RecruitmentModule.Infrastructure.Authorization;

namespace RecruitmentModule.Features.DashboardFeatures.ListDashboardJobPosts;

/// <summary>
/// <c>GET /api/v1/recruitment/dashboard/job-posts?offset=&amp;limit=</c>: the open job posts on the staff dashboard, a
/// page at a time (20 when <c>limit</c> is left out, at most 100), newest first, each with its filled places and hires.
/// The reach is the caller's (<see cref="JobPostAccess"/>), as for <c>GET /dashboard/summary</c>. Any staff member.
/// </summary>
internal sealed class ListDashboardJobPostsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder group) =>
        group.MapGroup("/dashboard")
            .RequireStaff()
            .MapGet("/job-posts", static async (
                int? offset,
                int? limit,
                ClaimsPrincipal user,
                IQueryHandler<ListDashboardJobPostsQuery, ListDashboardJobPostsResponse> handler,
                CancellationToken ct) =>
            {
                ListDashboardJobPostsQuery query = new() // manual map (ADR-A012)
                {
                    Access = JobPostAccess.Of(user),
                    Offset = offset ?? 0,
                    Limit = limit ?? ListDashboardJobPostsQuery.DefaultLimit,
                };
                return Results.Ok(await handler.HandleAsync(query, ct));
            })
            .WithName("ListDashboardJobPosts")
            .Produces<ListDashboardJobPostsResponse>(StatusCodes.Status200OK)
            .ProducesLink(StatusCodes.Status200OK, "ListApplications", ("jobPostId", "$response.body#/items/0/id"))
            .ProducesLink(StatusCodes.Status200OK, "GetApplication", ("applicationId", "$response.body#/items/0/hires/0/id"));
}
