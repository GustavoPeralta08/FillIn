using System.Net;
using FillIn.Modules.Bookings.Application;
using FillIn.Modules.Bookings.Domain;
using FillIn.Modules.Matches.Contracts;
using FillIn.Modules.Payments.Domain;
using FillIn.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace FillIn.Modules.Payments.Tests;

/// <summary>
/// An open match is never cancelled for not filling, and joining needs no payment: both things used to
/// release the slot or the whole match. Paying in the app stays available, optional.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class OpenMatchRulesTests(PaymentsApiFactory factory)
{
    [Fact]
    public async Task A_match_that_never_fills_stays_booked_and_keeps_everyone_in()
    {
        var (club, sellerId, _) = await factory.CreateClubWithMercadoPagoAsync(requiresOnlinePayment: false);
        var organizer = await factory.CreatePlayerAsync();
        var joiner = await factory.CreatePlayerAsync();
        var matchId = await organizer.CreateOpenMatchAsync(club.CourtId, PaymentTestData.TurnStart(factory, 0), freeSlots: 3);
        (await joiner.PostAsync($"/api/matches/{matchId}/join", null)).EnsureSuccessStatusCode();
        await factory.PayAsync(joiner, matchId, sellerId);
        var detail = await DetailAsync(organizer, matchId);

        // Past the in-app join deadline, and past every old release moment.
        factory.Clock.Advance(detail.FillDeadline - factory.Clock.GetUtcNow() + TimeSpan.FromMinutes(5));
        await ReleaseAsync();

        var after = await DetailAsync(organizer, matchId);
        Assert.Equal(BookingStatus.Confirmed, await factory.BookingStatusAsync(matchId));   // the court stays theirs
        Assert.Equal(MatchStatus.LookingForPlayers, after.Status);
        Assert.Equal(2, (await factory.ParticipantsAsync(matchId)).Count);
        Assert.Equal(MatchJoinState.Closed, (await DetailAsync(await factory.CreatePlayerAsync(), matchId)).JoinState);   // no new in-app joins
        Assert.Contains(await factory.ParticipantsAsync(matchId), p => p.PaymentStatus == ParticipantPaymentStatus.Paid);   // nothing refunded
    }

    [Fact]
    public async Task Joining_needs_no_payment_and_an_unpaid_joiner_keeps_the_slot()
    {
        var (club, sellerId, _) = await factory.CreateClubWithMercadoPagoAsync(requiresOnlinePayment: false);
        var organizer = await factory.CreatePlayerAsync();
        var joiner = await factory.CreatePlayerAsync();
        var matchId = await organizer.CreateOpenMatchAsync(club.CourtId, PaymentTestData.TurnStart(factory, 0), freeSlots: 2);

        (await joiner.PostAsync($"/api/matches/{matchId}/join", null)).EnsureSuccessStatusCode();
        factory.Clock.Advance(TimeSpan.FromHours(1));                                    // far longer than the old 15 minutes
        await ReleaseAsync();

        var mine = (await DetailAsync(joiner, matchId)).Me!;
        Assert.Equal(MatchPlayerPaymentStatus.Pending, mine.PaymentStatus);
        Assert.Equal(1, (await DetailAsync(organizer, matchId)).FreeSlots);
        // Paying in the app is still there, just optional.
        var payment = await factory.PayAsync(joiner, matchId, sellerId);
        Assert.Equal(PaymentStatus.Approved, (await factory.PaymentAsync(payment.PaymentId)).Status);
        Assert.Equal(MatchPlayerPaymentStatus.Paid, (await DetailAsync(joiner, matchId)).Me!.PaymentStatus);
    }

    [Fact]
    public async Task A_full_match_that_loses_no_one_stays_full_and_confirmed_without_payments()
    {
        var (club, _, _) = await factory.CreateClubWithMercadoPagoAsync(requiresOnlinePayment: false);
        var organizer = await factory.CreatePlayerAsync();
        var joiner = await factory.CreatePlayerAsync();
        var matchId = await organizer.CreateOpenMatchAsync(club.CourtId, PaymentTestData.TurnStart(factory, 0), freeSlots: 1);

        (await joiner.PostAsync($"/api/matches/{matchId}/join", null)).EnsureSuccessStatusCode();
        factory.Clock.Advance(TimeSpan.FromMinutes(30));
        await ReleaseAsync();

        var detail = await DetailAsync(organizer, matchId);
        Assert.Equal(MatchStatus.Confirmed, detail.Status);
        Assert.Equal(0, detail.FreeSlots);
        Assert.Equal(2, (await factory.ParticipantsAsync(matchId)).Count);
    }

    [Fact]
    public async Task When_the_club_requires_online_payment_the_match_is_held_until_the_organizer_pays()
    {
        var (club, sellerId, _) = await factory.CreateClubWithMercadoPagoAsync();        // requires online payment
        var organizer = await factory.CreatePlayerAsync();
        var joiner = await factory.CreatePlayerAsync();
        var matchId = await organizer.CreateOpenMatchAsync(club.CourtId, PaymentTestData.TurnStart(factory, 0), freeSlots: 3);

        Assert.Equal(BookingStatus.Held, await factory.BookingStatusAsync(matchId));
        var early = await joiner.PostAsync($"/api/matches/{matchId}/join", null);        // not booked yet
        Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);

        await factory.PayAsync(organizer, matchId, sellerId);

        Assert.Equal(BookingStatus.Confirmed, await factory.BookingStatusAsync(matchId));
        Assert.Equal(HttpStatusCode.OK, (await joiner.PostAsync($"/api/matches/{matchId}/join", null)).StatusCode);
    }

    [Fact]
    public async Task A_match_held_for_the_deposit_is_released_when_the_organizer_never_pays()
    {
        var (club, _, _) = await factory.CreateClubWithMercadoPagoAsync();
        var organizer = await factory.CreatePlayerAsync();
        var matchId = await organizer.CreateOpenMatchAsync(club.CourtId, PaymentTestData.TurnStart(factory, 0), freeSlots: 3);

        factory.Clock.Advance(TimeSpan.FromMinutes(11));
        await ReleaseAsync();

        Assert.Equal(BookingStatus.Cancelled, await factory.BookingStatusAsync(matchId));
    }

    [Fact]
    public async Task A_match_in_a_club_without_online_payment_is_confirmed_on_creation_and_listed()
    {
        var (club, _, _) = await factory.CreateClubWithMercadoPagoAsync(requiresOnlinePayment: false);
        var organizer = await factory.CreatePlayerAsync();

        var matchId = await organizer.CreateOpenMatchAsync(club.CourtId, PaymentTestData.TurnStart(factory, 1), freeSlots: 3);

        Assert.Equal(BookingStatus.Confirmed, await factory.BookingStatusAsync(matchId));
        Assert.Null((await factory.BookingAsync(matchId)).HoldExpiresAt);
        Assert.Equal(MatchStatus.LookingForPlayers, (await DetailAsync(organizer, matchId)).Status);
    }

    private async Task ReleaseAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<HoldReleaser>().ReleaseExpiredAsync(courtId: null, CancellationToken.None);
    }

    private static async Task<MatchDetailResponse> DetailAsync(HttpClient client, Guid matchId)
        => await (await client.GetAsync($"/api/matches/{matchId}")).ReadAsync<MatchDetailResponse>();
}
