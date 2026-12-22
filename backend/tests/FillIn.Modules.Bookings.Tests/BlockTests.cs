using System.Net;
using System.Net.Http.Json;
using FillIn.Modules.Bookings.Contracts;
using FillIn.Modules.Bookings.Domain;
using FillIn.Testing;

namespace FillIn.Modules.Bookings.Tests;

/// <summary>Blocks are bookings of source "block": the same exclusion constraint keeps them apart from real bookings.</summary>
[Collection(ApiCollection.Name)]
public sealed class BlockTests(FillInApiFactory factory)
{
    [Fact]
    public async Task A_block_over_an_existing_booking_is_a_conflict()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var player = await factory.CreatePlayerAsync();
        var turn = BookingTestData.TurnStart(factory, 0);
        (await player.BookAsync(club.CourtId, turn)).EnsureSuccessStatusCode();

        var response = await PostBlockAsync(club, club.Owner, turn.AddMinutes(30), turn.AddMinutes(60));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("block_overlaps", await response.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task Two_blocks_cannot_overlap_but_adjacent_ones_can()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var turn = BookingTestData.TurnStart(factory, 1);
        (await PostBlockAsync(club, club.Owner, turn, turn.AddHours(1))).EnsureSuccessStatusCode();

        var overlapping = await PostBlockAsync(club, club.Owner, turn.AddMinutes(30), turn.AddHours(2));
        var adjacent = await PostBlockAsync(club, club.Owner, turn.AddHours(1), turn.AddHours(2));

        Assert.Equal(HttpStatusCode.Conflict, overlapping.StatusCode);
        Assert.Equal(HttpStatusCode.Created, adjacent.StatusCode);
    }

    [Fact]
    public async Task Concurrent_block_and_booking_for_the_same_turn_leave_exactly_one()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var player = await factory.CreatePlayerAsync();
        var turn = BookingTestData.TurnStart(factory, 2);

        var results = await Task.WhenAll(
            PostBlockAsync(club, club.Owner, turn, turn.AddMinutes(90)),
            player.BookAsync(club.CourtId, turn));

        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Single(await factory.ActiveBookingsAsync(club.CourtId));
    }

    [Fact]
    public async Task Deleting_a_block_frees_the_turn_and_updating_it_moves_it()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var player = await factory.CreatePlayerAsync();
        var turn = BookingTestData.TurnStart(factory, 0);
        var created = await (await PostBlockAsync(club, club.Owner, turn, turn.AddMinutes(90))).ReadAsync<BlockResponse>();
        Assert.Equal(HttpStatusCode.Conflict, (await player.BookAsync(club.CourtId, turn)).StatusCode);
        var url = $"/api/clubs/{club.ClubId}/courts/{club.CourtId}/blocks/{created.Id}";

        var moved = await club.Owner.PutAsJsonAsync(url,
            new BlockRequest(turn.AddHours(3), turn.AddHours(4), BlockReason.Event), ApiTestExtensions.Json);
        Assert.Equal(BlockReason.Event, (await moved.ReadAsync<BlockResponse>()).Reason);
        Assert.Equal(HttpStatusCode.Created, (await player.BookAsync(club.CourtId, turn)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await club.Owner.DeleteAsync(url)).StatusCode);
        Assert.Empty((await (await club.Owner.GetAsync($"/api/clubs/{club.ClubId}/courts/{club.CourtId}/blocks?from={turn.AddDays(-1):O}&to={turn.AddDays(1):O}".Replace("+", "%2B")))
            .ReadAsync<List<BlockResponse>>()));
    }

    [Fact]
    public async Task Only_the_club_owner_manages_blocks_and_period_and_reason_are_validated()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var stranger = await factory.CreatePlayerAsync();
        var turn = BookingTestData.TurnStart(factory, 0);

        Assert.Equal(HttpStatusCode.Forbidden, (await PostBlockAsync(club, stranger, turn, turn.AddHours(1))).StatusCode);
        var backwards = await PostBlockAsync(club, club.Owner, turn.AddHours(1), turn);
        Assert.Equal("invalid_block_period", await backwards.ReadErrorCodeAsync());
        var noReason = await club.Owner.PostAsJsonAsync($"/api/clubs/{club.ClubId}/courts/{club.CourtId}/blocks",
            new BlockRequest(turn, turn.AddHours(1), null), ApiTestExtensions.Json);
        Assert.Equal("block_reason_required", await noReason.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task A_block_is_not_a_booking_players_or_the_agenda_can_cancel_or_mark_paid()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var turn = BookingTestData.TurnStart(factory, 0);
        var block = await (await PostBlockAsync(club, club.Owner, turn, turn.AddHours(1))).ReadAsync<BlockResponse>();

        var cancel = await club.Owner.PostAsync($"/api/bookings/{block.Id}/cancel", null);

        Assert.Equal(HttpStatusCode.NotFound, cancel.StatusCode);
        Assert.Equal(BookingStatus.Confirmed, await factory.StatusOfAsync(block.Id));
    }

    private static Task<HttpResponseMessage> PostBlockAsync(TestClub club, HttpClient who, DateTimeOffset from, DateTimeOffset to)
        => who.PostAsJsonAsync($"/api/clubs/{club.ClubId}/courts/{club.CourtId}/blocks",
            new BlockRequest(from, to, BlockReason.Maintenance), ApiTestExtensions.Json);
}
