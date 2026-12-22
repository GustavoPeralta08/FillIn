using System.Net;
using FillIn.Modules.Bookings.Contracts;
using FillIn.Modules.Clubs.Contracts;
using FillIn.Testing;

namespace FillIn.Modules.Bookings.Tests;

[Collection(ApiCollection.Name)]
public sealed class CourtSearchTests(FillInApiFactory factory)
{
    private string Date => BookingTestData.TestDate(factory).ToString("yyyy-MM-dd");

    [Fact]
    public async Task Search_returns_free_turns_with_price_court_and_club()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();

        var result = await SearchAsync($"?sport=padel&date={Date}&clubId={club.ClubId}");

        var court = Assert.Single(result.Results);
        Assert.Equal(club.CourtId, court.Court.Id);
        Assert.Equal("Club de Prueba", court.Club.Name);
        Assert.Equal([30_000m, 32_000m, 28_000m], court.Slots.Select(s => s.Price));
        Assert.All(court.Slots, s => Assert.True(s.Available));
    }

    [Fact]
    public async Task Booked_turns_are_left_out()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var player = await factory.CreatePlayerAsync();
        (await player.BookAsync(club.CourtId, BookingTestData.TurnStart(factory, 0))).EnsureSuccessStatusCode();

        var result = await SearchAsync($"?date={Date}&clubId={club.ClubId}");

        var court = Assert.Single(result.Results);
        Assert.DoesNotContain(court.Slots, s => s.StartsAt == BookingTestData.TurnStart(factory, 0));
        Assert.Equal(2, court.Slots.Count);
    }

    [Fact]
    public async Task Time_window_keeps_turns_that_start_inside_it()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();

        var evening = await SearchAsync($"?date={Date}&clubId={club.ClubId}&from=19:00&to=22:00");
        var late = await SearchAsync($"?date={Date}&clubId={club.ClubId}&from=22:00&to=00:00");
        var none = await SearchAsync($"?date={Date}&clubId={club.ClubId}&from=08:00&to=12:00");

        Assert.Equal([BookingTestData.TurnStart(factory, 1)], Assert.Single(evening.Results).Slots.Select(s => s.StartsAt));
        Assert.Equal([BookingTestData.TurnStart(factory, 2)], Assert.Single(late.Results).Slots.Select(s => s.StartsAt));
        Assert.Empty(none.Results);
    }

    [Fact]
    public async Task Other_sport_finds_nothing_at_a_padel_only_club()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();

        var result = await SearchAsync($"?sport=football&date={Date}&clubId={club.ClubId}");

        Assert.Empty(result.Results);
    }

    [Theory]
    [InlineData("?sport=tennis", "invalid_sport")]
    [InlineData("?from=22:00&to=18:00", "invalid_time_window")]
    [InlineData("?date=2020-01-01", "date_in_the_past")]
    public async Task Invalid_filters_are_rejected(string query, string code)
    {
        var response = await factory.CreateClient().GetAsync("/api/courts/search" + query);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(code, await response.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task Club_directory_lists_verified_clubs_with_their_sports()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();

        var response = await factory.CreateClient().GetAsync("/api/clubs/directory?sport=padel");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var clubs = await response.ReadAsync<List<ClubDirectoryEntry>>();
        Assert.Contains(clubs, c => c.Id == club.ClubId && c.Sports.SequenceEqual([FillIn.Shared.Sport.Padel]));
    }

    [Fact]
    public async Task Player_reads_their_booking_and_others_get_not_found()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var player = await factory.CreatePlayerAsync();
        var created = await (await player.BookAsync(club.CourtId, BookingTestData.TurnStart(factory, 1)))
            .ReadAsync<BookingResponse>();

        var mine = await player.GetAsync($"/api/bookings/{created.Id}");
        var someoneElse = await (await factory.CreatePlayerAsync()).GetAsync($"/api/bookings/{created.Id}");

        Assert.Equal(HttpStatusCode.OK, mine.StatusCode);
        var detail = await mine.ReadAsync<BookingDetailResponse>();
        Assert.Equal(created.HoldExpiresAt, detail.Booking.HoldExpiresAt);
        Assert.Equal(club.CourtId, detail.Court.Id);
        Assert.Equal("Av. Hipólito Yrigoyen 123", detail.Club.Address);
        Assert.Equal(HttpStatusCode.NotFound, someoneElse.StatusCode);
    }

    private async Task<CourtSearchResponse> SearchAsync(string query)
    {
        var response = await factory.CreateClient().GetAsync("/api/courts/search" + query);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.ReadAsync<CourtSearchResponse>();
    }
}
