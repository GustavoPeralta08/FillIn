using FillIn.Modules.Matches.Application;
using FillIn.Modules.Matches.Contracts;
using FillIn.Shared.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace FillIn.Modules.Matches.Endpoints;

internal static class MatchEndpoints
{
    public static void MapMatchEndpoints(this IEndpointRouteBuilder app)
    {
        var matches = app.MapGroup("/api/matches").WithTags("Matches");

        // Public search, e.g. ?sport=padel&date=2026-12-20&from=18:00&to=22:00&category=fifth
        matches.MapGet("/", async (string? sport, DateOnly? date, TimeOnly? from, TimeOnly? to, string? category,
                    MatchService service, CancellationToken ct) =>
                (await service.SearchAsync(sport, date, from, to, category, ct)).ToHttpResult(Results.Ok))
            .AllowAnonymous();

        matches.MapGet("/{matchId:guid}", async (Guid matchId, HttpContext http, MatchService service, CancellationToken ct) =>
                (await service.GetAsync(matchId, http.User.Identity?.IsAuthenticated == true ? http.User.GetUserId() : null, ct))
                    .ToHttpResult(Results.Ok))
            .AllowAnonymous();

        matches.MapPost("/", async (CreateMatchRequest request, HttpContext http, MatchService service, CancellationToken ct) =>
                (await service.CreateAsync(http.User.GetUserId(), request, ct))
                    .ToHttpResult(match => Results.Created($"/api/matches/{match.Id}", match)))
            .RequireAuthorization();

        matches.MapPost("/{matchId:guid}/join", async (Guid matchId, HttpContext http, MatchService service, CancellationToken ct) =>
                (await service.JoinAsync(matchId, http.User.GetUserId(), ct)).ToHttpResult(Results.Ok))
            .RequireAuthorization();

        // Only the organizer. Joiners who paid are refunded; the organizer's refund follows the club's policy.
        matches.MapPost("/{matchId:guid}/cancel", async (Guid matchId, HttpContext http, MatchService service, CancellationToken ct) =>
                (await service.CancelAsync(matchId, http.User.GetUserId(), ct)).ToHttpResult(Results.Ok))
            .RequireAuthorization();

        matches.MapPost("/{matchId:guid}/leave", async (Guid matchId, HttpContext http, MatchService service, CancellationToken ct) =>
                (await service.LeaveAsync(matchId, http.User.GetUserId(), ct)).ToHttpResult(Results.Ok))
            .RequireAuthorization();
    }
}
