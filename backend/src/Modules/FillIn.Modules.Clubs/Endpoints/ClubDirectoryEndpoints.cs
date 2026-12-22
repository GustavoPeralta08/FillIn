using FillIn.Modules.Clubs.Application;
using FillIn.Shared;
using FillIn.Shared.Http;
using FillIn.Shared.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace FillIn.Modules.Clubs.Endpoints;

/// <summary>Public: players pick a club to filter the court search, before logging in.</summary>
internal static class ClubDirectoryEndpoints
{
    private static readonly Error InvalidSport =
        Error.Validation("invalid_sport", "El deporte tiene que ser padel o football.");

    public static void MapClubDirectoryEndpoints(this IEndpointRouteBuilder app)
    {
        // ?sport=padel (optional)
        app.MapGet("/api/clubs/directory", async (string? sport, ClubDirectory directory, CancellationToken ct) =>
            {
                Sport? filter = null;
                if (sport is not null)
                {
                    if (!Enum.TryParse<Sport>(sport, ignoreCase: true, out var parsed)) return InvalidSport.ToProblem();
                    filter = parsed;
                }
                return Results.Ok(await directory.ListAsync(filter, ct));
            })
            .AllowAnonymous()
            .WithTags("Clubs");

        // Court detail with its photos (public).
        app.MapGet("/api/courts/{courtId:guid}", async (Guid courtId, ClubDirectory directory, CancellationToken ct) =>
                await directory.GetCourtAsync(courtId, ct) is { } court
                    ? Results.Ok(court)
                    : ClubErrors.CourtNotFound.ToProblem())
            .AllowAnonymous()
            .WithTags("Clubs");
    }
}
