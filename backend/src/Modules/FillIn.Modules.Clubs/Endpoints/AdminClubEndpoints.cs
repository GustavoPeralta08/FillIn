using FillIn.Modules.Clubs.Application;
using FillIn.Modules.Clubs.Contracts;
using FillIn.Modules.Clubs.Domain;
using FillIn.Shared.Http;
using FillIn.Shared.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace FillIn.Modules.Clubs.Endpoints;

/// <summary>Platform back office. Only platform_admin can review clubs: approve, reject (with a reason) or reopen.</summary>
internal static class AdminClubEndpoints
{
    public static void MapAdminClubEndpoints(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin/clubs")
            .WithTags("Admin")
            .RequireAuthorization(policy => policy.RequireRole(RoleNames.PlatformAdmin));

        // ?status=pending | verified | rejected (optional). Each club comes with its owner's contact.
        admin.MapGet("/", async (string? status, ClubService service, CancellationToken ct) =>
        {
            ClubStatus? filter = null;
            if (status is not null)
            {
                if (!Enum.TryParse<ClubStatus>(status, ignoreCase: true, out var parsed))
                {
                    return ClubErrors.InvalidStatus.ToProblem();
                }
                filter = parsed;
            }
            return Results.Ok(await service.ListForReviewAsync(filter, ct));
        });

        admin.MapPut("/{clubId:guid}/status", async (Guid clubId, ClubStatusRequest request, ClubService service, CancellationToken ct) =>
            (await service.SetStatusAsync(clubId, request, ct)).ToHttpResult(Results.Ok));
    }
}
