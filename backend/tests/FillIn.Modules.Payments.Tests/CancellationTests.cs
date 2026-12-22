using System.Net;
using System.Net.Http.Json;
using FillIn.Modules.Bookings.Contracts;
using FillIn.Modules.Bookings.Domain;
using FillIn.Modules.Matches.Contracts;
using FillIn.Modules.Notifications.Contracts;
using FillIn.Modules.Payments.Domain;
using FillIn.Shared.Contracts;
using FillIn.Testing;

namespace FillIn.Modules.Payments.Tests;

/// <summary>
/// The organizer cancels. Refunds go through Payments and follow the club's policy: cancelling at least the
/// club's notice before the turn is refunded; later the club keeps the deposit. The test club's turns are 7
/// days away, so a 24 h notice means "in time" and a 500 h notice means "too late".
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class CancellationTests(PaymentsApiFactory factory)
{
    private const int TooLateNotice = 500;

    [Fact]
    public async Task Cancelling_in_time_refunds_the_deposit_and_frees_the_turn()
    {
        var (club, sellerId, _) = await factory.CreateClubWithMercadoPagoAsync(depositPercentage: 30m);
        var player = await factory.CreatePlayerAsync();
        var turn = PaymentTestData.TurnStart(factory, 0);
        var booking = await player.BookAsync(club.CourtId, turn);
        var checkout = await factory.PayAsync(player, booking.Id, sellerId);

        var response = await player.PostAsync($"/api/bookings/{booking.Id}/cancel", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cancelled = await response.ReadAsync<CancelBookingResponse>();
        Assert.Equal(BookingStatus.Cancelled, cancelled.Status);
        Assert.Equal(CancellationRefund.Refunded, cancelled.Refund);
        Assert.Equal(9_000m, cancelled.RefundedAmount);
        Assert.Contains("$ 9.000", cancelled.Message);
        var refund = Assert.Single(factory.MercadoPago.Refunds, r => r.IdempotencyKey == $"refund-{checkout.PaymentId}");
        Assert.NotNull(refund.PaymentId);
        Assert.Equal(PaymentStatus.Refunded, (await factory.PaymentAsync(checkout.PaymentId)).Status);

        // The same turn can be booked by someone else right away.
        var another = await (await factory.CreatePlayerAsync()).PostAsJsonAsync("/api/bookings",
            new CreateBookingRequest(club.CourtId, turn, PaymentMode.Full), ApiTestExtensions.Json);
        Assert.Equal(HttpStatusCode.Created, another.StatusCode);
    }

    [Fact]
    public async Task Cancelling_after_the_notice_keeps_the_deposit_for_the_club()
    {
        var (club, sellerId, _) = await factory.CreateClubWithMercadoPagoAsync(depositPercentage: 30m, cancellationNoticeHours: TooLateNotice);
        var player = await factory.CreatePlayerAsync();
        var booking = await player.BookAsync(club.CourtId, PaymentTestData.TurnStart(factory, 0));
        var checkout = await factory.PayAsync(player, booking.Id, sellerId);
        Assert.False((await player.PlanAsync(booking.Id)).CancellationPolicy.RefundableNow);   // the screen warns first

        var cancelled = await (await player.PostAsync($"/api/bookings/{booking.Id}/cancel", null)).ReadAsync<CancelBookingResponse>();

        Assert.Equal(BookingStatus.Cancelled, cancelled.Status);
        Assert.Equal(CancellationRefund.KeptByClub, cancelled.Refund);
        Assert.Equal(0m, cancelled.RefundedAmount);
        Assert.Contains("la seña no se devuelve", cancelled.Message);
        Assert.DoesNotContain(factory.MercadoPago.Refunds, r => r.IdempotencyKey == $"refund-{checkout.PaymentId}");
        Assert.Equal(PaymentStatus.Approved, (await factory.PaymentAsync(checkout.PaymentId)).Status);
        Assert.Equal(BookingStatus.Cancelled, await factory.BookingStatusAsync(booking.Id));   // the turn is still freed
    }

    [Fact]
    public async Task Cancelling_an_unpaid_booking_just_frees_it()
    {
        var (club, _, _) = await factory.CreateClubWithMercadoPagoAsync();
        var player = await factory.CreatePlayerAsync();
        var booking = await player.BookAsync(club.CourtId, PaymentTestData.TurnStart(factory, 0));
        var refundsBefore = factory.MercadoPago.Refunds.Count;

        var cancelled = await (await player.PostAsync($"/api/bookings/{booking.Id}/cancel", null)).ReadAsync<CancelBookingResponse>();

        Assert.Equal(CancellationRefund.None, cancelled.Refund);
        Assert.Equal(BookingStatus.Cancelled, cancelled.Status);
        Assert.Equal(refundsBefore, factory.MercadoPago.Refunds.Count);
    }

    [Fact]
    public async Task Only_the_organizer_cancels_and_strangers_cant_even_see_it()
    {
        var (club, _, _) = await factory.CreateClubWithMercadoPagoAsync();
        var organizer = await factory.CreatePlayerAsync();
        var guest = await factory.CreatePlayerAsync();
        var stranger = await factory.CreatePlayerAsync();
        var booking = await organizer.BookAsync(club.CourtId, PaymentTestData.TurnStart(factory, 0));
        var plan = await organizer.SetPlanAsync(booking.Id, PaymentMode.Split, players: 2);
        (await guest.PostAsync($"/api/booking-invites/{plan.InviteCode}/join", null)).EnsureSuccessStatusCode();

        var byGuest = await guest.PostAsync($"/api/bookings/{booking.Id}/cancel", null);
        var byStranger = await stranger.PostAsync($"/api/bookings/{booking.Id}/cancel", null);

        Assert.Equal(HttpStatusCode.Forbidden, byGuest.StatusCode);
        Assert.Equal("only_organizer_cancels", await byGuest.ReadErrorCodeAsync());
        Assert.Equal(HttpStatusCode.NotFound, byStranger.StatusCode);
        Assert.Equal(BookingStatus.Held, await factory.BookingStatusAsync(booking.Id));
    }

    [Fact]
    public async Task Open_matches_are_cancelled_from_the_match_and_bookings_from_the_booking()
    {
        var (club, _, _) = await factory.CreateClubWithMercadoPagoAsync();
        var organizer = await factory.CreatePlayerAsync();
        var matchId = await organizer.CreateOpenMatchAsync(club.CourtId, PaymentTestData.TurnStart(factory, 0), freeSlots: 3);
        var booking = await organizer.BookAsync(club.CourtId, PaymentTestData.TurnStart(factory, 1));

        var matchThroughBookings = await organizer.PostAsync($"/api/bookings/{matchId}/cancel", null);
        var bookingThroughMatches = await organizer.PostAsync($"/api/matches/{booking.Id}/cancel", null);

        Assert.Equal(HttpStatusCode.Conflict, matchThroughBookings.StatusCode);
        Assert.Equal("is_open_match", await matchThroughBookings.ReadErrorCodeAsync());
        Assert.Equal(HttpStatusCode.NotFound, bookingThroughMatches.StatusCode);
    }

    [Fact]
    public async Task Cancelling_a_match_refunds_the_joiners_always_and_the_organizer_by_policy()
    {
        var (club, sellerId, _) = await factory.CreateClubWithMercadoPagoAsync(depositPercentage: 30m, cancellationNoticeHours: TooLateNotice);
        var organizer = await factory.CreatePlayerAsync();
        var joiner = await factory.CreatePlayerAsync();
        var matchId = await organizer.CreateOpenMatchAsync(club.CourtId, PaymentTestData.TurnStart(factory, 0), freeSlots: 3);
        var organizerPayment = await factory.PayAsync(organizer, matchId, sellerId);   // confirms the match
        (await joiner.PostAsync($"/api/matches/{matchId}/join", null)).EnsureSuccessStatusCode();
        var joinerPayment = await factory.PayAsync(joiner, matchId, sellerId);

        var response = await organizer.PostAsync($"/api/matches/{matchId}/cancel", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cancelled = await response.ReadAsync<MatchCancelResponse>();
        Assert.Equal(0m, cancelled.RefundedAmount);                                           // too late for the organizer
        Assert.Equal(PaymentStatus.Approved, (await factory.PaymentAsync(organizerPayment.PaymentId)).Status);
        Assert.Equal(PaymentStatus.Refunded, (await factory.PaymentAsync(joinerPayment.PaymentId)).Status);   // joiner: always
        Assert.Equal(BookingStatus.Cancelled, await factory.BookingStatusAsync(matchId));

        var notice = Assert.Single((await CenterAsync(joiner)).Items, n => n.Kind == NotificationKind.BookingCancelled);
        Assert.Equal("Se canceló el partido", notice.Title);
        Assert.Contains("Te devolvemos $ 2.250", notice.Body);                               // 30 % of the $7.500 share
        Assert.DoesNotContain((await CenterAsync(organizer)).Items, n => n.Kind == NotificationKind.BookingCancelled);
    }

    [Fact]
    public async Task A_failed_refund_is_reported_and_retried_by_cancelling_again_without_refunding_twice()
    {
        var (club, sellerId, _) = await factory.CreateClubWithMercadoPagoAsync(depositPercentage: 30m);
        var player = await factory.CreatePlayerAsync();
        var booking = await player.BookAsync(club.CourtId, PaymentTestData.TurnStart(factory, 0));
        var checkout = await factory.PayAsync(player, booking.Id, sellerId);

        factory.MercadoPago.FailRefunds = true;
        CancelBookingResponse first;
        try
        {
            first = await (await player.PostAsync($"/api/bookings/{booking.Id}/cancel", null)).ReadAsync<CancelBookingResponse>();
        }
        finally
        {
            factory.MercadoPago.FailRefunds = false;
        }

        Assert.Equal(BookingStatus.Cancelled, first.Status);
        Assert.Equal(1, first.RefundsPending);
        Assert.Equal(PaymentStatus.Approved, (await factory.PaymentAsync(checkout.PaymentId)).Status);

        var retry = await (await player.PostAsync($"/api/bookings/{booking.Id}/cancel", null)).ReadAsync<CancelBookingResponse>();
        var again = await (await player.PostAsync($"/api/bookings/{booking.Id}/cancel", null)).ReadAsync<CancelBookingResponse>();

        Assert.Equal(0, retry.RefundsPending);
        Assert.Equal(9_000m, retry.RefundedAmount);
        Assert.Equal(0m, again.RefundedAmount);                                               // already refunded
        Assert.Equal(1, factory.MercadoPago.Refunds.Count(r => r.IdempotencyKey == $"refund-{checkout.PaymentId}"));
    }

    [Fact]
    public async Task A_refund_made_from_mercado_pago_marks_the_slot_as_unpaid_and_tells_the_payer()
    {
        var (club, sellerId, _) = await factory.CreateClubWithMercadoPagoAsync(depositPercentage: 30m);
        var player = await factory.CreatePlayerAsync();
        var booking = await player.BookAsync(club.CourtId, PaymentTestData.TurnStart(factory, 0));
        var checkout = await player.CheckoutOkAsync(booking.Id);
        var mpPayment = factory.MercadoPago.Pay(checkout.PaymentId.ToString());
        (await factory.SendAsync(PaymentTestData.SignedNotification(mpPayment.Id, sellerId))).EnsureSuccessStatusCode();
        Assert.All(await factory.ParticipantsAsync(booking.Id), p => Assert.Equal(ParticipantPaymentStatus.Paid, p.PaymentStatus));

        // The club refunds the payment from its Mercado Pago account.
        factory.MercadoPago.Payments[mpPayment.Id] = mpPayment with { Status = "refunded" };
        var first = await factory.SendAsync(PaymentTestData.SignedNotification(mpPayment.Id, sellerId));
        var repeated = await factory.SendAsync(PaymentTestData.SignedNotification(mpPayment.Id, sellerId));

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, repeated.StatusCode);
        Assert.Equal(PaymentStatus.Refunded, (await factory.PaymentAsync(checkout.PaymentId)).Status);
        Assert.All(await factory.ParticipantsAsync(booking.Id), p => Assert.Equal(ParticipantPaymentStatus.Pending, p.PaymentStatus));
        var notice = Assert.Single((await CenterAsync(player)).Items, n => n.Kind == NotificationKind.PaymentRefunded);
        Assert.Contains("$ 9.000", notice.Body);
        // Mercado Pago did the refund: FillIn must not refund it again.
        Assert.DoesNotContain(factory.MercadoPago.Refunds, r => r.PaymentId == mpPayment.Id);
    }

    private static async Task<NotificationListResponse> CenterAsync(HttpClient client)
        => await (await client.GetAsync("/api/notifications")).ReadAsync<NotificationListResponse>();
}
