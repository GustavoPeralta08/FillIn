using System.Net;
using System.Net.Http.Json;
using FillIn.Modules.Bookings.Contracts;
using FillIn.Modules.Bookings.Domain;
using FillIn.Modules.Clubs.Contracts;
using FillIn.Testing;

namespace FillIn.Modules.Bookings.Tests;

/// <summary>Per-club setting: does reserving a court need an online deposit to confirm?</summary>
[Collection(ApiCollection.Name)]
public sealed class ClubPaymentSettingTests(FillInApiFactory factory)
{
    [Fact]
    public async Task Club_requiring_online_payment_holds_the_booking_for_10_minutes()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();                      // default: required
        var player = await factory.CreatePlayerAsync();

        var booking = await (await player.BookAsync(club.CourtId, BookingTestData.TurnStart(factory, 0))).ReadAsync<BookingResponse>();

        Assert.Equal(BookingStatus.Held, booking.Status);
        Assert.Equal(factory.Clock.GetUtcNow().AddMinutes(10), booking.HoldExpiresAt);
        Assert.Equal(PaymentMode.Full, booking.PaymentMode);
    }

    [Fact]
    public async Task Club_not_requiring_it_confirms_on_creation_with_no_hold_and_payment_at_the_club()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync(requiresOnlinePayment: false);
        var player = await factory.CreatePlayerAsync();

        var response = await player.BookAsync(club.CourtId, BookingTestData.TurnStart(factory, 0));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var booking = await response.ReadAsync<BookingResponse>();
        Assert.Equal(BookingStatus.Confirmed, booking.Status);
        Assert.Null(booking.HoldExpiresAt);
        Assert.Equal(PaymentMode.Offline, booking.PaymentMode);

        // It never expires: far past the old 10-minute hold, the turn is still theirs.
        factory.Clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(HttpStatusCode.Conflict, (await (await factory.CreatePlayerAsync()).BookAsync(club.CourtId, BookingTestData.TurnStart(factory, 0))).StatusCode);
        Assert.Equal(BookingStatus.Confirmed, await factory.StatusOfAsync(booking.Id));
    }

    [Fact]
    public async Task Without_online_payment_the_requested_mode_is_not_needed_and_the_club_marks_it_collected()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync(requiresOnlinePayment: false);
        var player = await factory.CreatePlayerAsync();
        var created = await player.PostAsJsonAsync("/api/bookings",
            new CreateBookingRequest(club.CourtId, BookingTestData.TurnStart(factory, 1), null), ApiTestExtensions.Json);
        var booking = await created.ReadAsync<BookingResponse>();

        var collected = await club.Owner.PutAsJsonAsync($"/api/bookings/{booking.Id}/paid-at-club", new PaidAtClubRequest(true), ApiTestExtensions.Json);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.OK, collected.StatusCode);
        var mine = await (await player.GetAsync("/api/bookings/mine?when=upcoming")).ReadAsync<List<MyBookingItem>>();
        Assert.Contains(mine, b => b.Id == booking.Id && b.MyAmount == 0m);              // nothing to pay in the app
    }

    [Fact]
    public async Task Club_requiring_online_payment_still_demands_a_payment_mode()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var player = await factory.CreatePlayerAsync();

        var response = await player.PostAsJsonAsync("/api/bookings",
            new CreateBookingRequest(club.CourtId, BookingTestData.TurnStart(factory, 0), null), ApiTestExtensions.Json);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("payment_mode_required", await response.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task The_club_changes_the_setting_and_leaving_it_out_keeps_it()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var url = $"/api/clubs/{club.ClubId}";
        Assert.True((await (await club.Owner.GetAsync(url)).ReadAsync<ClubResponse>()).RequiresOnlinePayment);

        var off = await club.Owner.PutAsJsonAsync(url,
            new ClubRequest("Club de Prueba", "Av. Hipólito Yrigoyen 123", "Nueva Córdoba", 100m, 24, false), ApiTestExtensions.Json);
        Assert.False((await off.ReadAsync<ClubResponse>()).RequiresOnlinePayment);

        var unchanged = await club.Owner.PutAsJsonAsync(url,
            new ClubRequest("Club de Prueba", "Av. Hipólito Yrigoyen 123", "Nueva Córdoba", 100m, 24), ApiTestExtensions.Json);
        Assert.False((await unchanged.ReadAsync<ClubResponse>()).RequiresOnlinePayment);

        // New bookings follow the new setting at once.
        var player = await factory.CreatePlayerAsync();
        var booking = await (await player.BookAsync(club.CourtId, BookingTestData.TurnStart(factory, 2))).ReadAsync<BookingResponse>();
        Assert.Equal(BookingStatus.Confirmed, booking.Status);
    }
}
