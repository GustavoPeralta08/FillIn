using System.Net;
using System.Net.Http.Json;
using FillIn.Modules.Bookings.Application;
using FillIn.Modules.Bookings.Domain;
using FillIn.Modules.Bookings.Persistence;
using FillIn.Modules.Matches.Contracts;
using FillIn.Shared;
using FillIn.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FillIn.Modules.Bookings.Tests;

[Collection(ApiCollection.Name)]
public sealed class OpenMatchTests(FillInApiFactory factory)
{
    [Fact]
    public async Task Created_match_is_found_by_search_with_club_court_time_slots_and_cost_per_person()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync(requiresOnlinePayment: false);
        var organizer = await factory.CreatePlayerAsync();
        var match = await CreateMatchAsync(organizer, club, freeSlots: 3, PadelCategory.Fifth);

        var results = await SearchAsync("sport=padel&from=17:00&to=20:00&category=fifth");

        var found = Assert.Single(results, r => r.Id == match.Id);
        Assert.Equal("Club de Prueba", found.Club.Name);
        Assert.Equal("Nueva Córdoba", found.Club.Area);
        Assert.Equal("Cancha 1", found.Court.Name);
        Assert.Equal(Sport.Padel, found.Court.Sport);
        Assert.Equal(BookingTestData.TurnStart(factory, 0), found.StartsAt);
        Assert.Equal(3, found.FreeSlots);
        Assert.Equal(7_500m, found.CostPerPerson);   // $30.000 / 4 players
    }

    [Theory]
    [InlineData("sport=football")]
    [InlineData("sport=padel&category=second")]
    [InlineData("sport=padel&from=20:00&to=23:00")]
    public async Task Search_filters_out_matches_that_dont_fit(string filter)
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync(requiresOnlinePayment: false);
        var match = await CreateMatchAsync(await factory.CreatePlayerAsync(), club, freeSlots: 3, PadelCategory.Fifth);

        var results = await SearchAsync(filter);

        Assert.DoesNotContain(results, r => r.Id == match.Id);
    }

    [Fact]
    public async Task Match_without_category_shows_up_for_any_category()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync(requiresOnlinePayment: false);
        var match = await CreateMatchAsync(await factory.CreatePlayerAsync(), club, freeSlots: 1, category: null);

        Assert.Contains(await SearchAsync("category=third"), r => r.Id == match.Id);
    }

    [Fact]
    public async Task Match_is_confirmed_when_the_last_slot_fills_and_leaves_search()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync(requiresOnlinePayment: false);
        var match = await CreateMatchAsync(await factory.CreatePlayerAsync(), club, freeSlots: 2);

        var first = await (await JoinAsync(await factory.CreatePlayerAsync(), match.Id)).ReadAsync<MatchResponse>();
        var second = await (await JoinAsync(await factory.CreatePlayerAsync(), match.Id)).ReadAsync<MatchResponse>();

        Assert.Equal(MatchStatus.LookingForPlayers, first.Status);
        Assert.Equal(1, first.FreeSlots);
        Assert.Equal(MatchStatus.Confirmed, second.Status);
        Assert.Equal(0, second.FreeSlots);
        Assert.DoesNotContain(await SearchAsync(""), r => r.Id == match.Id);
        Assert.Equal(BookingStatus.Confirmed, await factory.StatusOfAsync(match.Id));
    }

    [Fact]
    public async Task Two_players_racing_for_the_last_slot_only_one_gets_it()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync(requiresOnlinePayment: false);
        var match = await CreateMatchAsync(await factory.CreatePlayerAsync(), club, freeSlots: 1);
        var alice = await factory.CreatePlayerAsync();
        var bruno = await factory.CreatePlayerAsync();

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var racing = new[] { alice, bruno }
            .Select(async player => { await gate.Task; return await JoinAsync(player, match.Id); })
            .ToArray();
        gate.SetResult();
        var responses = await Task.WhenAll(racing);

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        var loser = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal("match_full", await loser.ReadErrorCodeAsync());
        Assert.Equal(2, await ParticipantCountAsync(match.Id));   // organizer + the winner
    }

    [Fact]
    public async Task Leaving_a_full_match_reopens_it()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync(requiresOnlinePayment: false);
        var match = await CreateMatchAsync(await factory.CreatePlayerAsync(), club, freeSlots: 1);
        var player = await factory.CreatePlayerAsync();
        (await JoinAsync(player, match.Id)).EnsureSuccessStatusCode();

        var left = await player.PostAsync($"/api/matches/{match.Id}/leave", null);

        Assert.Equal(HttpStatusCode.OK, left.StatusCode);
        var reopened = await left.ReadAsync<MatchResponse>();
        Assert.Equal(MatchStatus.LookingForPlayers, reopened.Status);
        Assert.Equal(1, reopened.FreeSlots);
        Assert.Contains(await SearchAsync(""), r => r.Id == match.Id);
    }

    [Fact]
    public async Task Player_cannot_join_twice_and_organizer_cannot_join_or_leave()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync(requiresOnlinePayment: false);
        var organizer = await factory.CreatePlayerAsync();
        var match = await CreateMatchAsync(organizer, club, freeSlots: 3);
        var player = await factory.CreatePlayerAsync();
        (await JoinAsync(player, match.Id)).EnsureSuccessStatusCode();

        Assert.Equal("already_joined", await (await JoinAsync(player, match.Id)).ReadErrorCodeAsync());
        Assert.Equal("already_joined", await (await JoinAsync(organizer, match.Id)).ReadErrorCodeAsync());
        Assert.Equal("organizer_cannot_leave",
            await (await organizer.PostAsync($"/api/matches/{match.Id}/leave", null)).ReadErrorCodeAsync());
    }

    [Fact]
    public async Task Match_that_doesnt_fill_is_not_cancelled_it_stays_booked_and_closes_in_app_joining_at_the_deadline()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync(requiresOnlinePayment: false);
        var match = await CreateMatchAsync(await factory.CreatePlayerAsync(), club, freeSlots: 3);
        Assert.Equal(match.StartsAt.AddHours(-2), match.FillDeadline);

        factory.Clock.Advance(match.FillDeadline - factory.Clock.GetUtcNow() + TimeSpan.FromMinutes(1));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<HoldReleaser>().ReleaseExpiredAsync(courtId: null, default);
        }

        Assert.Equal(BookingStatus.Confirmed, await factory.StatusOfAsync(match.Id));    // still booked: it will be played
        Assert.Equal("match_closed", await (await JoinAsync(await factory.CreatePlayerAsync(), match.Id)).ReadErrorCodeAsync());
        var otherBooking = await (await factory.CreatePlayerAsync()).BookAsync(club.CourtId, match.StartsAt);
        Assert.Equal(HttpStatusCode.Conflict, otherBooking.StatusCode);                  // the club can't rent the court out
    }

    [Fact]
    public async Task Match_needs_at_least_one_and_less_than_all_slots_free()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync(requiresOnlinePayment: false);
        var organizer = await factory.CreatePlayerAsync();

        var response = await organizer.PostAsJsonAsync("/api/matches",
            new CreateMatchRequest(club.CourtId, BookingTestData.TurnStart(factory, 0), 4, 4, null, MatchPaymentMode.Split),
            ApiTestExtensions.Json);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_match_slots", await response.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task A_player_without_category_cant_join_a_padel_match()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync(requiresOnlinePayment: false);
        var match = await CreateMatchAsync(await factory.CreatePlayerAsync(), club, freeSlots: 2, category: null);
        var player = await factory.CreatePlayerAsync(category: null);

        var detail = await (await player.GetAsync($"/api/matches/{match.Id}")).ReadAsync<MatchDetailResponse>();
        var join = await JoinAsync(player, match.Id);

        Assert.Equal(MatchJoinState.CategoryRequired, detail.JoinState);
        Assert.Equal("category_required", await join.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task Joining_above_your_level_is_allowed_with_a_warning()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync(requiresOnlinePayment: false);
        var match = await CreateMatchAsync(await factory.CreatePlayerAsync(), club, freeSlots: 3, PadelCategory.Fourth);
        var sixth = await factory.CreatePlayerAsync(PadelCategory.Sixth);

        var detail = await (await sixth.GetAsync($"/api/matches/{match.Id}")).ReadAsync<MatchDetailResponse>();
        var join = await JoinAsync(sixth, match.Id);

        Assert.Equal(MatchJoinState.CanJoin, detail.JoinState);   // not blocked
        Assert.Equal("above_your_level", detail.LevelWarning?.Code);
        Assert.Equal(HttpStatusCode.OK, join.StatusCode);
        var joined = await join.ReadAsync<MatchResponse>();
        Assert.Equal("above_your_level", joined.LevelWarning?.Code);
        Assert.Contains("4ta", joined.LevelWarning!.Message);
        Assert.Contains("6ta", joined.LevelWarning.Message);
        Assert.Equal(2, joined.FreeSlots);
    }

    [Theory]
    [InlineData(PadelCategory.Fourth)]   // same level
    [InlineData(PadelCategory.Second)]   // above the match: playing down
    public async Task No_warning_at_or_below_the_match_level(PadelCategory player)
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync(requiresOnlinePayment: false);
        var match = await CreateMatchAsync(await factory.CreatePlayerAsync(), club, freeSlots: 3, PadelCategory.Fourth);
        var client = await factory.CreatePlayerAsync(player);

        var join = await (await JoinAsync(client, match.Id)).ReadAsync<MatchResponse>();

        Assert.Null(join.LevelWarning);
    }

    [Fact]
    public async Task A_match_for_any_level_never_warns()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync(requiresOnlinePayment: false);
        var match = await CreateMatchAsync(await factory.CreatePlayerAsync(), club, freeSlots: 3, category: null);

        var join = await (await JoinAsync(await factory.CreatePlayerAsync(PadelCategory.Seventh), match.Id)).ReadAsync<MatchResponse>();

        Assert.Null(join.LevelWarning);
    }

    [Fact]
    public async Task Detail_shows_players_slots_and_to_joiners_the_organizers_alias()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync(requiresOnlinePayment: false);
        var organizer = await factory.CreatePlayerAsync();
        (await organizer.PutAsJsonAsync("/api/me/payment-alias", new FillIn.Modules.Identity.Contracts.UpdatePaymentAliasRequest("orga.mp"), ApiTestExtensions.Json))
            .EnsureSuccessStatusCode();
        var created = await organizer.PostAsJsonAsync("/api/matches",
            new CreateMatchRequest(club.CourtId, BookingTestData.TurnStart(factory, 0), 4, 2, PadelCategory.Fifth, MatchPaymentMode.Alias),
            ApiTestExtensions.Json);
        var match = await created.ReadAsync<MatchResponse>();
        var player = await factory.CreatePlayerAsync();

        var visitor = await (await factory.CreateClient().GetAsync($"/api/matches/{match.Id}")).ReadAsync<MatchDetailResponse>();
        (await JoinAsync(player, match.Id)).EnsureSuccessStatusCode();
        var joined = await (await player.GetAsync($"/api/matches/{match.Id}")).ReadAsync<MatchDetailResponse>();

        Assert.Equal(MatchJoinState.CanJoin, visitor.JoinState);
        Assert.Equal(MatchPaymentMode.Alias, visitor.PaymentMode);
        Assert.Equal(2, visitor.OrganizerBrings);
        Assert.Null(visitor.PayeeAlias);
        Assert.Null(visitor.Players[0].PaymentStatus); // statuses only for players in the match
        Assert.Equal(MatchJoinState.Joined, joined.JoinState);
        Assert.Equal(1, joined.FreeSlots);
        Assert.Equal("orga.mp", joined.PayeeAlias);
        Assert.Equal(new MyMatchSlot(7_500m, MatchPlayerPaymentStatus.Pending), joined.Me);
        Assert.Equal(2, joined.Players.Count);
    }

    private async Task<MatchResponse> CreateMatchAsync(
        HttpClient organizer, TestClub club, int freeSlots, PadelCategory? category = PadelCategory.Fifth)
    {
        var response = await organizer.PostAsJsonAsync("/api/matches",
            new CreateMatchRequest(club.CourtId, BookingTestData.TurnStart(factory, 0), null, freeSlots, category, MatchPaymentMode.Split),
            ApiTestExtensions.Json);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.ReadAsync<MatchResponse>();
    }

    private static Task<HttpResponseMessage> JoinAsync(HttpClient player, Guid matchId)
        => player.PostAsync($"/api/matches/{matchId}/join", null);

    private async Task<List<MatchSearchResult>> SearchAsync(string filter)
    {
        var date = BookingTestData.TestDate(factory).ToString("yyyy-MM-dd");
        var response = await factory.CreateClient().GetAsync($"/api/matches?date={date}&{filter}");
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<List<MatchSearchResult>>();
    }

    private async Task<int> ParticipantCountAsync(Guid bookingId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<BookingsDbContext>().Participants
            .CountAsync(p => p.BookingId == bookingId);
    }
}
