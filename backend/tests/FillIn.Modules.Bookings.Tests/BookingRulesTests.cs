using System.Net;
using System.Net.Http.Json;
using FillIn.Modules.Bookings.Application;
using FillIn.Modules.Bookings.Contracts;
using FillIn.Modules.Bookings.Domain;
using FillIn.Modules.Clubs.Contracts;
using FillIn.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace FillIn.Modules.Bookings.Tests;

[Collection(ApiCollection.Name)]
public sealed class BookingRulesTests(FillInApiFactory factory)
{
    [Fact]
    public async Task New_booking_is_held_for_10_minutes_at_the_turn_price()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var player = await factory.CreatePlayerAsync();

        var response = await player.BookAsync(club.CourtId, BookingTestData.TurnStart(factory, 0));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var booking = await response.ReadAsync<BookingResponse>();
        Assert.Equal(BookingStatus.Held, booking.Status);
        Assert.Equal(30_000m, booking.Price);
        Assert.Equal(factory.Clock.GetUtcNow().AddMinutes(10), booking.HoldExpiresAt);
        Assert.Equal(TimeSpan.FromMinutes(90), booking.EndsAt - booking.StartsAt);
    }

    [Fact]
    public async Task Back_to_back_turns_can_both_be_booked()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var player = await factory.CreatePlayerAsync();

        var first = await player.BookAsync(club.CourtId, BookingTestData.TurnStart(factory, 0));   // 18:00–19:30
        var second = await player.BookAsync(club.CourtId, BookingTestData.TurnStart(factory, 1));  // 19:30–21:00

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
    }

    [Fact]
    public async Task Turn_ending_at_midnight_can_be_booked()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var player = await factory.CreatePlayerAsync();

        var response = await player.BookAsync(club.CourtId, BookingTestData.TurnStart(factory, 2));   // 22:30–00:00

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var booking = await response.ReadAsync<BookingResponse>();
        Assert.Equal(TimeSpan.Zero, booking.EndsAt.TimeOfDay);
    }

    [Fact]
    public async Task Unpaid_hold_is_released_and_the_turn_can_be_booked_again()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var alice = await factory.CreatePlayerAsync();
        var bruno = await factory.CreatePlayerAsync();
        var turn = BookingTestData.TurnStart(factory, 0);
        var held = await (await alice.BookAsync(club.CourtId, turn)).ReadAsync<BookingResponse>();

        factory.Clock.Advance(TimeSpan.FromMinutes(11));

        Assert.True((await AvailabilityAsync(club.CourtId)).Slots[0].Available);
        Assert.Equal(HttpStatusCode.Created, (await bruno.BookAsync(club.CourtId, turn)).StatusCode);
        Assert.Equal(BookingStatus.Cancelled, await factory.StatusOfAsync(held.Id));
    }

    [Fact]
    public async Task Background_release_cancels_expired_holds_only()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var player = await factory.CreatePlayerAsync();
        var expiring = await (await player.BookAsync(club.CourtId, BookingTestData.TurnStart(factory, 0))).ReadAsync<BookingResponse>();
        factory.Clock.Advance(TimeSpan.FromMinutes(5));
        var fresh = await (await player.BookAsync(club.CourtId, BookingTestData.TurnStart(factory, 1))).ReadAsync<BookingResponse>();
        factory.Clock.Advance(TimeSpan.FromMinutes(6));   // first hold: 11 min old; second: 6 min old

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<HoldReleaser>().ReleaseExpiredAsync(courtId: null, default);
        }

        Assert.Equal(BookingStatus.Cancelled, await factory.StatusOfAsync(expiring.Id));
        Assert.Equal(BookingStatus.Held, await factory.StatusOfAsync(fresh.Id));
    }

    [Fact]
    public async Task Availability_shows_booked_blocked_and_free_turns()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var player = await factory.CreatePlayerAsync();
        (await player.BookAsync(club.CourtId, BookingTestData.TurnStart(factory, 0))).EnsureSuccessStatusCode();
        await BlockAsync(club, BookingTestData.TurnStart(factory, 2), BookingTestData.TurnStart(factory, 2).AddMinutes(90));

        var availability = await AvailabilityAsync(club.CourtId);

        Assert.Equal([false, true, false], availability.Slots.Select(s => s.Available));
        Assert.Equal([30_000m, 32_000m, 28_000m], availability.Slots.Select(s => s.Price));
        Assert.Equal(TimeSpan.FromHours(-3), availability.Slots[0].StartsAt.Offset);
    }

    [Fact]
    public async Task Booking_a_blocked_turn_is_a_conflict()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var player = await factory.CreatePlayerAsync();
        var turn = BookingTestData.TurnStart(factory, 1);
        await BlockAsync(club, turn.AddMinutes(30), turn.AddMinutes(60));

        var response = await player.BookAsync(club.CourtId, turn);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("slot_blocked", await response.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task Start_that_is_not_a_turn_is_rejected()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var player = await factory.CreatePlayerAsync();

        var response = await player.BookAsync(club.CourtId, BookingTestData.At(factory, new TimeOnly(18, 15)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("not_a_turn", await response.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task Manual_booking_is_confirmed_at_once_and_blocks_the_turn()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var player = await factory.CreatePlayerAsync();
        var turn = BookingTestData.TurnStart(factory, 0);

        var manual = await club.Owner.BookManuallyAsync(club.CourtId, turn, turn.AddMinutes(90));
        var fromApp = await player.BookAsync(club.CourtId, turn);

        Assert.Equal(HttpStatusCode.Created, manual.StatusCode);
        var booking = await manual.ReadAsync<BookingResponse>();
        Assert.Equal(BookingStatus.Confirmed, booking.Status);
        Assert.Equal(BookingSource.Manual, booking.Source);
        Assert.Null(booking.HoldExpiresAt);
        Assert.Equal(HttpStatusCode.Conflict, fromApp.StatusCode);
    }

    [Fact]
    public async Task Manual_booking_on_another_clubs_court_is_forbidden()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var otherClub = await factory.CreateVerifiedClubWithCourtAsync();
        var turn = BookingTestData.TurnStart(factory, 0);

        var response = await otherClub.Owner.BookManuallyAsync(club.CourtId, turn, turn.AddMinutes(90));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("not_your_club", await response.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task Player_without_club_admin_role_cannot_create_manual_bookings()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var player = await factory.CreatePlayerAsync();
        var turn = BookingTestData.TurnStart(factory, 0);

        var response = await player.BookManuallyAsync(club.CourtId, turn, turn.AddMinutes(90));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private async Task<AvailabilityResponse> AvailabilityAsync(Guid courtId)
    {
        var anonymous = factory.CreateClient();
        var date = BookingTestData.TestDate(factory).ToString("yyyy-MM-dd");
        var response = await anonymous.GetAsync($"/api/courts/{courtId}/availability?date={date}");
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<AvailabilityResponse>();
    }

    private static async Task BlockAsync(TestClub club, DateTimeOffset startsAt, DateTimeOffset endsAt)
        => (await club.Owner.PostAsJsonAsync($"/api/clubs/{club.ClubId}/courts/{club.CourtId}/blocks",
                new BlockRequest(startsAt, endsAt, BlockReason.Maintenance), ApiTestExtensions.Json))
            .EnsureSuccessStatusCode();
}
