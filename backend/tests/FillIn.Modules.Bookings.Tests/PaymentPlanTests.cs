using System.Net;
using System.Net.Http.Json;
using FillIn.Modules.Bookings.Contracts;
using FillIn.Modules.Bookings.Domain;
using FillIn.Modules.Bookings.Persistence;
using FillIn.Modules.Identity.Contracts;
using FillIn.Shared.Contracts;
using FillIn.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FillIn.Modules.Bookings.Tests;

[Collection(ApiCollection.Name)]
public sealed class PaymentPlanTests(FillInApiFactory factory)
{
    [Fact]
    public async Task Split_plan_sets_the_share_per_person_and_an_invite_link()
    {
        var (organizer, booking) = await BookAsync();

        var plan = await organizer.SetPlanAsync(booking.Id, PaymentMode.Split, players: 4);

        Assert.Equal(7_500m, plan.SharePerPerson);
        Assert.Equal(4, plan.Players);
        Assert.NotNull(plan.InviteCode);
        Assert.Equal(new PayableCharge(ChargeKind.Share, 7_500m, booking.HoldExpiresAt!.Value), plan.MyCharge);
        Assert.Equal(7_500m, Assert.Single(plan.Participants).Amount);
    }

    [Fact]
    public async Task Players_join_with_the_link_once_and_until_it_is_full()
    {
        var (organizer, booking) = await BookAsync();
        var plan = await organizer.SetPlanAsync(booking.Id, PaymentMode.Split, players: 2);
        var guest = await factory.CreatePlayerAsync();
        var late = await factory.CreatePlayerAsync();

        var preview = await (await factory.CreateClient().GetAsync($"/api/booking-invites/{plan.InviteCode}"))
            .ReadAsync<BookingInviteResponse>();
        var first = await guest.PostAsync($"/api/booking-invites/{plan.InviteCode}/join", null);
        var again = await guest.PostAsync($"/api/booking-invites/{plan.InviteCode}/join", null);
        var full = await late.PostAsync($"/api/booking-invites/{plan.InviteCode}/join", null);

        Assert.Equal(1, preview.PlacesLeft);
        Assert.Equal(15_000m, preview.SharePerPerson);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(2, (await again.ReadAsync<BookingPaymentResponse>()).Participants.Count);
        Assert.Equal("booking_full", await full.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task Others_pay_their_share_once_the_organizer_paid_theirs()
    {
        var (organizer, booking) = await BookAsync();
        var plan = await organizer.SetPlanAsync(booking.Id, PaymentMode.Split, players: 4);
        var guest = await JoinAsync(plan.InviteCode!);

        var before = await guest.GetPlanAsync(booking.Id);
        await ApplyShareAsync(booking.Id, plan.Participants.Single(p => p.IsOrganizer).UserId);
        var after = await guest.GetPlanAsync(booking.Id);

        Assert.Null(before.MyCharge);
        Assert.Contains("Primero quien organizó", before.MyChargeBlockedReason);
        Assert.Equal(BookingStatus.Confirmed, after.Booking.Status);
        Assert.Null(after.Booking.HoldExpiresAt);
        Assert.Equal(ChargeKind.Share, after.MyCharge!.Kind);
        Assert.Equal(7_500m, after.MyCharge.Amount);
    }

    [Fact]
    public async Task After_the_split_deadline_the_organizer_pays_what_is_missing()
    {
        var (organizer, booking) = await BookAsync();
        var plan = await organizer.SetPlanAsync(booking.Id, PaymentMode.Split, players: 4);
        var guest = await JoinAsync(plan.InviteCode!);
        var guestId = (await guest.GetPlanAsync(booking.Id)).Participants.Single(p => p.IsMe).UserId;
        await ApplyShareAsync(booking.Id, plan.Participants.Single(p => p.IsOrganizer).UserId);
        await ApplyShareAsync(booking.Id, guestId);

        factory.Clock.Advance(booking.StartsAt - factory.Clock.GetUtcNow() - TimeSpan.FromHours(2) + TimeSpan.FromMinutes(1));
        var forOrganizer = await organizer.GetPlanAsync(booking.Id);
        var forGuest = await guest.GetPlanAsync(booking.Id);

        Assert.Equal(15_000m, forOrganizer.Remainder);
        Assert.Equal(new PayableCharge(ChargeKind.Remainder, 15_000m, booking.StartsAt), forOrganizer.MyCharge);
        Assert.Null(forGuest.MyCharge); // already paid

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var payments = scope.ServiceProvider.GetRequiredService<IBookingPayments>();
            Assert.Equal(PaymentApplication.Applied, await payments.ApplyApprovedPaymentAsync(booking.Id, null));
            Assert.Equal(PaymentApplication.AlreadyApplied, await payments.ApplyApprovedPaymentAsync(booking.Id, null));
        }
        var covered = await organizer.GetPlanAsync(booking.Id);
        Assert.Equal(0m, covered.Remainder);
        Assert.Null(covered.MyCharge);
    }

    [Fact]
    public async Task Splitting_too_close_to_the_turn_is_rejected()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var organizer = await factory.CreatePlayerAsync();
        // Turn 0 is at 18:00; book it on a day where "now" is 17:00 of that day.
        var date = BookingTestData.TestDate(factory);
        var start = BookingTestData.TurnStart(factory, 0); // before moving the clock: TestDate follows it
        factory.Clock.Advance(FillIn.Shared.Time.CordobaTime.ToUtc(date, new TimeOnly(17, 0)) - factory.Clock.GetUtcNow().UtcDateTime);
        var booking = await (await organizer.BookAsync(club.CourtId, start)).ReadAsync<BookingResponse>();

        var response = await organizer.PutAsJsonAsync($"/api/bookings/{booking.Id}/payment",
            new SetPaymentPlanRequest(PaymentMode.Split, 4), ApiTestExtensions.Json);

        Assert.Equal("split_too_late", await response.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task Alias_needs_the_organizers_alias_and_shows_it_to_the_others()
    {
        var (organizer, booking) = await BookAsync();

        var withoutAlias = await organizer.PutAsJsonAsync($"/api/bookings/{booking.Id}/payment",
            new SetPaymentPlanRequest(PaymentMode.Alias, 4), ApiTestExtensions.Json);
        (await organizer.PutAsJsonAsync("/api/me/payment-alias", new UpdatePaymentAliasRequest("ana.perez.mp"), ApiTestExtensions.Json))
            .EnsureSuccessStatusCode();
        var plan = await organizer.SetPlanAsync(booking.Id, PaymentMode.Alias, players: 4);
        var guest = await JoinAsync(plan.InviteCode!);
        var view = await guest.GetPlanAsync(booking.Id);

        Assert.Equal("alias_required", await withoutAlias.ReadErrorCodeAsync());
        Assert.Equal(30_000m, plan.MyCharge!.Amount); // the organizer pays the court
        Assert.Equal(ChargeKind.Court, plan.MyCharge.Kind);
        Assert.Equal("ana.perez.mp", view.PayeeAlias);
        Assert.Null(view.InviteCode); // only the organizer gets the link
        Assert.Equal(7_500m, view.Participants.Single(p => p.IsMe).Amount);
    }

    [Fact]
    public async Task Plan_is_locked_once_someone_claimed_and_only_the_organizer_changes_it()
    {
        var (organizer, booking) = await BookAsync();
        (await organizer.PutAsJsonAsync("/api/me/payment-alias", new UpdatePaymentAliasRequest("ana.perez.mp"), ApiTestExtensions.Json))
            .EnsureSuccessStatusCode();
        var plan = await organizer.SetPlanAsync(booking.Id, PaymentMode.Alias, players: 4);
        var guest = await JoinAsync(plan.InviteCode!);

        var byGuest = await guest.PutAsJsonAsync($"/api/bookings/{booking.Id}/payment",
            new SetPaymentPlanRequest(PaymentMode.Full, null), ApiTestExtensions.Json);
        (await guest.PostAsync($"/api/bookings/{booking.Id}/participants/me/claim-paid", null)).EnsureSuccessStatusCode();
        var afterClaim = await organizer.PutAsJsonAsync($"/api/bookings/{booking.Id}/payment",
            new SetPaymentPlanRequest(PaymentMode.Full, null), ApiTestExtensions.Json);
        var view = await organizer.GetPlanAsync(booking.Id);

        Assert.Equal(HttpStatusCode.Forbidden, byGuest.StatusCode);
        Assert.Equal("plan_locked", await afterClaim.ReadErrorCodeAsync());
        Assert.False(view.CanChangePlan);
        Assert.Equal(ParticipantPaymentStatus.ClaimsPaid, view.Participants.Single(p => !p.IsOrganizer).PaymentStatus);
    }

    [Fact]
    public async Task A_share_paid_after_switching_to_full_is_refunded()
    {
        var (organizer, booking) = await BookAsync();
        var plan = await organizer.SetPlanAsync(booking.Id, PaymentMode.Split, players: 4);
        await organizer.SetPlanAsync(booking.Id, PaymentMode.Full, players: null);

        var participantId = await ParticipantIdAsync(booking.Id, plan.Participants.Single(p => p.IsOrganizer).UserId);
        await using var scope = factory.Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<IBookingPayments>()
            .ApplyApprovedPaymentAsync(null, participantId);

        Assert.Equal(PaymentApplication.NoLongerPayable, result);
    }

    // ---- helpers

    private async Task<(HttpClient Organizer, BookingResponse Booking)> BookAsync()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var organizer = await factory.CreatePlayerAsync();
        var response = await organizer.BookAsync(club.CourtId, BookingTestData.TurnStart(factory, 0));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (organizer, await response.ReadAsync<BookingResponse>());
    }

    private async Task<HttpClient> JoinAsync(string code)
    {
        var guest = await factory.CreatePlayerAsync();
        (await guest.PostAsync($"/api/booking-invites/{code}/join", null)).EnsureSuccessStatusCode();
        return guest;
    }

    private async Task ApplyShareAsync(Guid bookingId, Guid userId)
    {
        var participantId = await ParticipantIdAsync(bookingId, userId);
        await using var scope = factory.Services.CreateAsyncScope();
        Assert.Equal(PaymentApplication.Applied,
            await scope.ServiceProvider.GetRequiredService<IBookingPayments>().ApplyApprovedPaymentAsync(null, participantId));
    }

    private async Task<Guid> ParticipantIdAsync(Guid bookingId, Guid userId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<BookingsDbContext>().Participants
            .Where(p => p.BookingId == bookingId && p.UserId == userId)
            .Select(p => p.Id)
            .SingleAsync();
    }
}

internal static class PaymentPlanApi
{
    public static async Task<BookingPaymentResponse> SetPlanAsync(this HttpClient client, Guid bookingId, PaymentMode mode, int? players)
    {
        var response = await client.PutAsJsonAsync($"/api/bookings/{bookingId}/payment",
            new SetPaymentPlanRequest(mode, players), ApiTestExtensions.Json);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.ReadAsync<BookingPaymentResponse>();
    }

    public static async Task<BookingPaymentResponse> GetPlanAsync(this HttpClient client, Guid bookingId)
    {
        var response = await client.GetAsync($"/api/bookings/{bookingId}/payment");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.ReadAsync<BookingPaymentResponse>();
    }
}
