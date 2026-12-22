using FillIn.Modules.Bookings.Application;
using FillIn.Modules.Bookings.Contracts;
using FillIn.Shared.Http;
using FillIn.Shared.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace FillIn.Modules.Bookings.Endpoints;

internal static class BookingEndpoints
{
    public static void MapBookingEndpoints(this IEndpointRouteBuilder app)
    {
        // Public: players browse availability before logging in. ?date=2026-12-20 (local); default today.
        app.MapGet("/api/courts/{courtId:guid}/availability",
                async (Guid courtId, DateOnly? date, AvailabilityService service, CancellationToken ct) =>
                    (await service.GetDayAsync(courtId, date, ct)).ToHttpResult(Results.Ok))
            .AllowAnonymous()
            .WithTags("Bookings");

        // Public search, e.g. ?sport=padel&date=2026-12-20&from=18:00&to=23:00&clubId=… (all optional).
        app.MapGet("/api/courts/search",
                async (string? sport, DateOnly? date, TimeOnly? from, TimeOnly? to, Guid? clubId,
                        AvailabilityService service, CancellationToken ct) =>
                    (await service.SearchAsync(sport, date, from, to, clubId, ct)).ToHttpResult(Results.Ok))
            .AllowAnonymous()
            .WithTags("Bookings");

        // Club panel: blocks (maintenance, events…) are bookings of source "block", so they can never overlap a real booking.
        var blocks = app.MapGroup("/api/clubs/{clubId:guid}/courts/{courtId:guid}/blocks")
            .WithTags("Bookings")
            .RequireAuthorization(policy => policy.RequireRole(RoleNames.ClubAdmin));

        blocks.MapPost("/", async (Guid clubId, Guid courtId, BlockRequest request, HttpContext http, BlockService service, CancellationToken ct) =>
            (await service.CreateAsync(clubId, courtId, http.User.GetUserId(), request, ct))
                .ToHttpResult(block => Results.Created($"/api/clubs/{clubId}/courts/{courtId}/blocks/{block.Id}", block)));

        blocks.MapGet("/", async (Guid clubId, Guid courtId, DateTimeOffset? from, DateTimeOffset? to, HttpContext http, BlockService service, CancellationToken ct) =>
            (await service.ListAsync(clubId, courtId, http.User.GetUserId(), from, to, ct)).ToHttpResult(Results.Ok));

        blocks.MapPut("/{blockId:guid}", async (Guid clubId, Guid courtId, Guid blockId, BlockRequest request, HttpContext http, BlockService service, CancellationToken ct) =>
            (await service.UpdateAsync(clubId, courtId, blockId, http.User.GetUserId(), request, ct)).ToHttpResult(Results.Ok));

        blocks.MapDelete("/{blockId:guid}", async (Guid clubId, Guid courtId, Guid blockId, HttpContext http, BlockService service, CancellationToken ct) =>
            (await service.DeleteAsync(clubId, courtId, blockId, http.User.GetUserId(), ct)).ToHttpResult(Results.NoContent));

        var bookings = app.MapGroup("/api/bookings").WithTags("Bookings").RequireAuthorization();

        bookings.MapPost("/", async (CreateBookingRequest request, HttpContext http, BookingService service, CancellationToken ct) =>
            (await service.CreateAsync(http.User.GetUserId(), request, ct))
                .ToHttpResult(booking => Results.Created($"/api/bookings/{booking.Id}", booking)));

        // The player's history: ?when=upcoming (default) or past.
        bookings.MapGet("/mine", async (string? when, HttpContext http, MyBookingsService service, CancellationToken ct) =>
            (await service.ListAsync(http.User.GetUserId(), string.Equals(when, "past", StringComparison.OrdinalIgnoreCase)
                ? BookingsWhen.Past
                : BookingsWhen.Upcoming, ct)).ToHttpResult(Results.Ok));

        bookings.MapGet("/{bookingId:guid}", async (Guid bookingId, HttpContext http, BookingService service, CancellationToken ct) =>
            (await service.GetAsync(bookingId, http.User.GetUserId(), ct)).ToHttpResult(Results.Ok));

        // The organizer cancels. Refunds follow the club's cancellation policy (see BookingCancellation).
        bookings.MapPost("/{bookingId:guid}/cancel", async (Guid bookingId, HttpContext http, BookingCancellation service, CancellationToken ct) =>
            (await service.CancelAsync(bookingId, http.User.GetUserId(), openMatch: false, ct)).ToHttpResult(Results.Ok));

        // Club panel: the service also checks that the court belongs to the caller's club.
        bookings.MapPost("/manual", async (ManualBookingRequest request, HttpContext http, BookingService service, CancellationToken ct) =>
                (await service.CreateManualAsync(http.User.GetUserId(), request, ct))
                    .ToHttpResult(booking => Results.Created($"/api/bookings/{booking.Id}", booking)))
            .RequireAuthorization(policy => policy.RequireRole(RoleNames.ClubAdmin));

        // Club panel: a manual booking collected at the club ({ "paid": true }), or the mark taken back.
        bookings.MapPut("/{bookingId:guid}/paid-at-club", async (Guid bookingId, PaidAtClubRequest request, HttpContext http, ClubAgendaService service, CancellationToken ct) =>
                (await service.SetPaidAtClubAsync(http.User.GetUserId(), bookingId, request.Paid, ct)).ToHttpResult(Results.Ok))
            .RequireAuthorization(policy => policy.RequireRole(RoleNames.ClubAdmin));

        // Club panel occupancy calendar: ?from=2026-12-14 (local, default today)&days=1..7 (default 7).
        app.MapGet("/api/clubs/{clubId:guid}/agenda",
                async (Guid clubId, DateOnly? from, int? days, HttpContext http, ClubAgendaService service, CancellationToken ct) =>
                    (await service.GetAsync(http.User.GetUserId(), clubId, from, days, ct)).ToHttpResult(Results.Ok))
            .WithTags("Bookings")
            .RequireAuthorization(policy => policy.RequireRole(RoleNames.ClubAdmin));

        // Payment screen: plan, players and what I can pay now. The organizer changes the plan.
        bookings.MapGet("/{bookingId:guid}/payment", async (Guid bookingId, HttpContext http, PaymentPlanService service, CancellationToken ct) =>
            (await service.GetAsync(bookingId, http.User.GetUserId(), ct)).ToHttpResult(Results.Ok));

        bookings.MapPut("/{bookingId:guid}/payment", async (Guid bookingId, SetPaymentPlanRequest request, HttpContext http, PaymentPlanService service, CancellationToken ct) =>
            (await service.SetPlanAsync(bookingId, http.User.GetUserId(), request, ct)).ToHttpResult(Results.Ok));

        // Invite links (split and alias): anyone can preview; joining needs an account.
        var invites = app.MapGroup("/api/booking-invites").WithTags("Bookings");

        invites.MapGet("/{code}", async (string code, HttpContext http, PaymentPlanService service, CancellationToken ct) =>
                (await service.GetInviteAsync(code, http.User.Identity?.IsAuthenticated == true ? http.User.GetUserId() : null, ct))
                    .ToHttpResult(Results.Ok))
            .AllowAnonymous();

        invites.MapPost("/{code}/join", async (string code, HttpContext http, PaymentPlanService service, CancellationToken ct) =>
                (await service.JoinAsync(code, http.User.GetUserId(), ct)).ToHttpResult(Results.Ok))
            .RequireAuthorization();

        // Alias mode: track who already transferred their share to the organizer.
        bookings.MapGet("/{bookingId:guid}/participants", async (Guid bookingId, HttpContext http, ParticipantPaymentsService service, CancellationToken ct) =>
            (await service.ListAsync(bookingId, http.User.GetUserId(), ct)).ToHttpResult(Results.Ok));

        bookings.MapPost("/{bookingId:guid}/participants/me/claim-paid", async (Guid bookingId, HttpContext http, ParticipantPaymentsService service, CancellationToken ct) =>
            (await service.ClaimPaidAsync(bookingId, http.User.GetUserId(), ct)).ToHttpResult(Results.Ok));

        bookings.MapPost("/{bookingId:guid}/participants/{userId:guid}/confirm-paid", async (Guid bookingId, Guid userId, HttpContext http, ParticipantPaymentsService service, CancellationToken ct) =>
            (await service.ConfirmPaidAsync(bookingId, http.User.GetUserId(), userId, ct)).ToHttpResult(Results.Ok));
    }
}
