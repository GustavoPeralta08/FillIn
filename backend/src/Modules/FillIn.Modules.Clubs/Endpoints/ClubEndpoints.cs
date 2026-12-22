using FillIn.Modules.Clubs.Application;
using FillIn.Modules.Clubs.Contracts;
using FillIn.Shared.Http;
using FillIn.Shared.Security;
using FillIn.Shared.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Clubs.Endpoints;

/// <summary>Club panel endpoints. Ownership of each club is checked in the services (ClubAccess).</summary>
internal static class ClubEndpoints
{
    public static void MapClubEndpoints(this IEndpointRouteBuilder app)
    {
        var clubs = app.MapGroup("/api/clubs").WithTags("Clubs").RequireAuthorization();

        // Any logged-in user can register a club; they become its club_admin.
        clubs.MapPost("/", async (ClubRequest request, HttpContext http, ClubService service, CancellationToken ct) =>
            (await service.CreateAsync(http.User.GetUserId(), request, ct))
                .ToHttpResult(club => Results.Created($"/api/clubs/{club.Id}", club)));

        var admin = clubs.MapGroup("").RequireAuthorization(policy => policy.RequireRole(RoleNames.ClubAdmin));

        admin.MapGet("/mine", async (HttpContext http, ClubService service, CancellationToken ct) =>
            Results.Ok(await service.ListMineAsync(http.User.GetUserId(), ct)));

        admin.MapGet("/{clubId:guid}", async (Guid clubId, HttpContext http, ClubService service, CancellationToken ct) =>
            (await service.GetAsync(clubId, http.User.GetUserId(), ct)).ToHttpResult(Results.Ok));

        admin.MapPut("/{clubId:guid}", async (Guid clubId, ClubRequest request, HttpContext http, ClubService service, CancellationToken ct) =>
            (await service.UpdateAsync(clubId, http.User.GetUserId(), request, ct)).ToHttpResult(Results.Ok));

        // Local testing shortcut: the owner approves their own club. Not mapped outside Development (404 there).
        if (app.ServiceProvider.GetRequiredService<IHostEnvironment>().IsDevelopment())
        {
            admin.MapPost("/{clubId:guid}/dev-approve", async (Guid clubId, HttpContext http, ClubService service, CancellationToken ct) =>
                (await service.ApproveInDevelopmentAsync(clubId, http.User.GetUserId(), ct)).ToHttpResult(Results.Ok));
        }

        admin.MapDelete("/{clubId:guid}", async (Guid clubId, HttpContext http, ClubService service, CancellationToken ct) =>
            (await service.ArchiveAsync(clubId, http.User.GetUserId(), ct)).ToHttpResult(Results.NoContent));

        // Courts
        var courts = admin.MapGroup("/{clubId:guid}/courts");

        courts.MapPost("/", async (Guid clubId, CourtRequest request, HttpContext http, CourtService service, CancellationToken ct) =>
            (await service.CreateAsync(clubId, http.User.GetUserId(), request, ct))
                .ToHttpResult(court => Results.Created($"/api/clubs/{clubId}/courts/{court.Id}", court)));

        courts.MapGet("/", async (Guid clubId, HttpContext http, CourtService service, CancellationToken ct) =>
            (await service.ListAsync(clubId, http.User.GetUserId(), ct)).ToHttpResult(Results.Ok));

        courts.MapPut("/{courtId:guid}", async (Guid clubId, Guid courtId, CourtRequest request, HttpContext http, CourtService service, CancellationToken ct) =>
            (await service.UpdateAsync(clubId, courtId, http.User.GetUserId(), request, ct)).ToHttpResult(Results.Ok));

        courts.MapDelete("/{courtId:guid}", async (Guid clubId, Guid courtId, HttpContext http, CourtService service, CancellationToken ct) =>
            (await service.ArchiveAsync(clubId, courtId, http.User.GetUserId(), ct)).ToHttpResult(Results.NoContent));

        // Photos: multipart upload (field "file": JPG, PNG or WebP). Bearer-token API, so no antiforgery cookie.
        courts.MapPost("/{courtId:guid}/images", async (Guid clubId, Guid courtId, IFormFile? file, HttpContext http, CourtImageService service, IOptions<CourtImageOptions> options, CancellationToken ct) =>
            {
                if (file is null) return ClubErrors.ImageRequired.ToProblem();
                await using var content = file.OpenReadStream();
                return (await service.AddAsync(clubId, courtId, http.User.GetUserId(), content, file.Length, ct))
                    .ToHttpResult(image => Results.Created($"/api/clubs/{clubId}/courts/{courtId}/images/{image.Id}", image));
            })
            .DisableAntiforgery()
            .WithMetadata(new RequestSizeLimitAttribute(16 * 1024 * 1024));   // hard cap before reading; the real limit is Clubs:Images:MaxBytes

        courts.MapDelete("/{courtId:guid}/images/{imageId:guid}", async (Guid clubId, Guid courtId, Guid imageId, HttpContext http, CourtImageService service, CancellationToken ct) =>
            (await service.DeleteAsync(clubId, courtId, imageId, http.User.GetUserId(), ct)).ToHttpResult(Results.NoContent));

        // Weekly schedule and prices
        courts.MapGet("/{courtId:guid}/schedule", async (Guid clubId, Guid courtId, HttpContext http, ScheduleService service, CancellationToken ct) =>
            (await service.GetAsync(clubId, courtId, http.User.GetUserId(), ct)).ToHttpResult(Results.Ok));

        courts.MapPut("/{courtId:guid}/schedule", async (Guid clubId, Guid courtId, WeeklyScheduleRequest request, HttpContext http, ScheduleService service, CancellationToken ct) =>
            (await service.ReplaceAsync(clubId, courtId, http.User.GetUserId(), request, ct)).ToHttpResult(Results.Ok));

        // Blocks (maintenance, events…) are handled by the Bookings module: they are bookings that nobody plays.

        // Read-only ICS link
        admin.MapPost("/{clubId:guid}/calendar-feed", async (Guid clubId, HttpContext http, CalendarFeedService service, CancellationToken ct) =>
            (await service.RegenerateTokenAsync(clubId, http.User.GetUserId(), ct))
                .ToHttpResult(token => Results.Ok(new CalendarFeedResponse(CalendarFeedEndpoints.FeedUrl(http.Request, token)))));

        admin.MapDelete("/{clubId:guid}/calendar-feed", async (Guid clubId, HttpContext http, CalendarFeedService service, CancellationToken ct) =>
            (await service.RevokeAsync(clubId, http.User.GetUserId(), ct)).ToHttpResult(Results.NoContent));
    }
}
