using System.Net;
using FillIn.Modules.Bookings.Domain;
using FillIn.Modules.Payments.Domain;
using FillIn.Testing;

namespace FillIn.Modules.Payments.Tests;

/// <summary>Mercado Pago webhook: signature, exactly-once processing and its effect on bookings.</summary>
[Collection(ApiCollection.Name)]
public sealed class WebhookTests(PaymentsApiFactory factory)
{
    [Fact]
    public async Task Approved_payment_confirms_the_booking()
    {
        var (club, sellerId, _) = await factory.CreateClubWithMercadoPagoAsync();
        var player = await factory.CreatePlayerAsync();
        var booking = await player.BookAsync(club.CourtId, PaymentTestData.TurnStart(factory, 0));
        var checkout = await player.CheckoutOkAsync(booking.Id);
        var mpPayment = factory.MercadoPago.Pay(checkout.PaymentId.ToString());

        var response = await factory.SendAsync(PaymentTestData.SignedNotification(mpPayment.Id, sellerId));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(BookingStatus.Confirmed, await factory.BookingStatusAsync(booking.Id));
        var payment = await factory.PaymentAsync(checkout.PaymentId);
        Assert.Equal(PaymentStatus.Approved, payment.Status);
        Assert.Equal(mpPayment.Id, payment.MpPaymentId);
        Assert.All(await factory.ParticipantsAsync(booking.Id), p => Assert.Equal(ParticipantPaymentStatus.Paid, p.PaymentStatus));
    }

    [Fact]
    public async Task Repeated_notification_is_processed_only_once()
    {
        var (club, sellerId, _) = await factory.CreateClubWithMercadoPagoAsync();
        var player = await factory.CreatePlayerAsync();
        var booking = await player.BookAsync(club.CourtId, PaymentTestData.TurnStart(factory, 0));
        var checkout = await player.CheckoutOkAsync(booking.Id);
        var mpPayment = factory.MercadoPago.Pay(checkout.PaymentId.ToString());
        var notification = PaymentTestData.SignedNotification(mpPayment.Id, sellerId);

        var first = await factory.SendAsync(notification);
        var repeated = await factory.SendAsync(notification);
        var repeatedAgain = await factory.SendAsync(notification);

        Assert.All([first, repeated, repeatedAgain], r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(1, factory.MercadoPago.ReadsOf(mpPayment.Id));        // repeats stop before calling Mercado Pago
        Assert.Equal(1, await factory.NotificationsStoredForAsync(mpPayment.Id));
        Assert.Equal(BookingStatus.Confirmed, await factory.BookingStatusAsync(booking.Id));
        Assert.Equal(PaymentStatus.Approved, (await factory.PaymentAsync(checkout.PaymentId)).Status);
        Assert.Single(await factory.ParticipantsAsync(booking.Id));
        Assert.DoesNotContain(factory.MercadoPago.Refunds, r => r.PaymentId == mpPayment.Id);
    }

    [Fact]
    public async Task Same_notification_delivered_simultaneously_is_processed_only_once()
    {
        var (club, sellerId, _) = await factory.CreateClubWithMercadoPagoAsync();
        var player = await factory.CreatePlayerAsync();
        var booking = await player.BookAsync(club.CourtId, PaymentTestData.TurnStart(factory, 1));
        var checkout = await player.CheckoutOkAsync(booking.Id);
        var mpPayment = factory.MercadoPago.Pay(checkout.PaymentId.ToString());
        var notification = PaymentTestData.SignedNotification(mpPayment.Id, sellerId);

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var deliveries = Enumerable.Range(0, 5)
            .Select(async _ => { await gate.Task; return await factory.SendAsync(notification); })
            .ToArray();
        gate.SetResult();
        var responses = await Task.WhenAll(deliveries);

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(1, await factory.NotificationsStoredForAsync(mpPayment.Id));
        Assert.Equal(BookingStatus.Confirmed, await factory.BookingStatusAsync(booking.Id));
        Assert.Equal(PaymentStatus.Approved, (await factory.PaymentAsync(checkout.PaymentId)).Status);
        Assert.DoesNotContain(factory.MercadoPago.Refunds, r => r.PaymentId == mpPayment.Id);
    }

    [Fact]
    public async Task Different_notifications_about_the_same_payment_apply_it_once()
    {
        var (club, sellerId, _) = await factory.CreateClubWithMercadoPagoAsync();
        var player = await factory.CreatePlayerAsync();
        var booking = await player.BookAsync(club.CourtId, PaymentTestData.TurnStart(factory, 0));
        var checkout = await player.CheckoutOkAsync(booking.Id);
        var mpPayment = factory.MercadoPago.Pay(checkout.PaymentId.ToString());

        var created = await factory.SendAsync(PaymentTestData.SignedNotification(mpPayment.Id, sellerId), "payment.created");
        var updated = await factory.SendAsync(PaymentTestData.SignedNotification(mpPayment.Id, sellerId), "payment.updated");

        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal(2, await factory.NotificationsStoredForAsync(mpPayment.Id));   // both seen…
        Assert.Equal(PaymentStatus.Approved, (await factory.PaymentAsync(checkout.PaymentId)).Status);   // …applied once
        Assert.Equal(BookingStatus.Confirmed, await factory.BookingStatusAsync(booking.Id));
        Assert.DoesNotContain(factory.MercadoPago.Refunds, r => r.PaymentId == mpPayment.Id);
    }

    [Theory]
    [InlineData("wrong-secret")]
    [InlineData(null)]
    public async Task Notification_with_an_invalid_or_missing_signature_is_rejected_and_changes_nothing(string? secret)
    {
        var (club, sellerId, _) = await factory.CreateClubWithMercadoPagoAsync();
        var player = await factory.CreatePlayerAsync();
        var booking = await player.BookAsync(club.CourtId, PaymentTestData.TurnStart(factory, 0));
        var checkout = await player.CheckoutOkAsync(booking.Id);
        var mpPayment = factory.MercadoPago.Pay(checkout.PaymentId.ToString());
        var notification = PaymentTestData.SignedNotification(mpPayment.Id, sellerId, secret ?? "x");
        if (secret is null)
        {
            notification = notification with { Signature = string.Empty };
        }

        var response = await factory.SendAsync(notification);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(0, factory.MercadoPago.ReadsOf(mpPayment.Id));
        Assert.Equal(0, await factory.NotificationsStoredForAsync(mpPayment.Id));
        Assert.Equal(BookingStatus.Held, await factory.BookingStatusAsync(booking.Id));
        Assert.Equal(PaymentStatus.Pending, (await factory.PaymentAsync(checkout.PaymentId)).Status);
    }

    [Fact]
    public async Task Rejected_payment_leaves_the_booking_held()
    {
        var (club, sellerId, _) = await factory.CreateClubWithMercadoPagoAsync();
        var player = await factory.CreatePlayerAsync();
        var booking = await player.BookAsync(club.CourtId, PaymentTestData.TurnStart(factory, 0));
        var checkout = await player.CheckoutOkAsync(booking.Id);
        var mpPayment = factory.MercadoPago.Pay(checkout.PaymentId.ToString(), status: "rejected");

        await factory.SendAsync(PaymentTestData.SignedNotification(mpPayment.Id, sellerId));

        Assert.Equal(PaymentStatus.Rejected, (await factory.PaymentAsync(checkout.PaymentId)).Status);
        Assert.Equal(BookingStatus.Held, await factory.BookingStatusAsync(booking.Id));
    }

    [Fact]
    public async Task Payment_for_a_different_amount_does_not_confirm_the_booking()
    {
        var (club, sellerId, _) = await factory.CreateClubWithMercadoPagoAsync();
        var player = await factory.CreatePlayerAsync();
        var booking = await player.BookAsync(club.CourtId, PaymentTestData.TurnStart(factory, 0));
        var checkout = await player.CheckoutOkAsync(booking.Id);
        var mpPayment = factory.MercadoPago.Pay(checkout.PaymentId.ToString(), amount: 1m);

        await factory.SendAsync(PaymentTestData.SignedNotification(mpPayment.Id, sellerId));

        Assert.Equal(PaymentStatus.Pending, (await factory.PaymentAsync(checkout.PaymentId)).Status);
        Assert.Equal(BookingStatus.Held, await factory.BookingStatusAsync(booking.Id));
    }

    [Fact]
    public async Task Payment_approved_after_the_hold_was_released_is_refunded()
    {
        var (club, sellerId, _) = await factory.CreateClubWithMercadoPagoAsync();
        var alice = await factory.CreatePlayerAsync();
        var bruno = await factory.CreatePlayerAsync();
        var turn = PaymentTestData.TurnStart(factory, 0);
        var aliceBooking = await alice.BookAsync(club.CourtId, turn);
        var checkout = await alice.CheckoutOkAsync(aliceBooking.Id);

        // Alice doesn't pay in time; Bruno takes the turn (which releases Alice's expired hold).
        factory.Clock.Advance(TimeSpan.FromMinutes(11));
        var brunoBooking = await bruno.BookAsync(club.CourtId, turn);
        var latePayment = factory.MercadoPago.Pay(checkout.PaymentId.ToString());

        var response = await factory.SendAsync(PaymentTestData.SignedNotification(latePayment.Id, sellerId));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var refund = Assert.Single(factory.MercadoPago.Refunds, r => r.PaymentId == latePayment.Id);
        Assert.Equal($"refund-{checkout.PaymentId}", refund.IdempotencyKey);
        Assert.Equal(PaymentStatus.Refunded, (await factory.PaymentAsync(checkout.PaymentId)).Status);
        Assert.Equal(BookingStatus.Cancelled, await factory.BookingStatusAsync(aliceBooking.Id));
        Assert.Equal(BookingStatus.Held, await factory.BookingStatusAsync(brunoBooking.Id));
    }

    [Fact]
    public async Task Split_payment_confirms_only_the_paying_players_slot()
    {
        var (club, sellerId, _) = await factory.CreateClubWithMercadoPagoAsync(requiresOnlinePayment: false);
        var organizer = await factory.CreatePlayerAsync();
        var joiner = await factory.CreatePlayerAsync();
        var match = await organizer.CreateOpenMatchAsync(club.CourtId, PaymentTestData.TurnStart(factory, 0), freeSlots: 3);
        (await joiner.PostAsync($"/api/matches/{match}/join", null)).EnsureSuccessStatusCode();

        var checkout = await joiner.CheckoutOkAsync(match);
        Assert.Equal(7_500m, checkout.Amount);   // $30.000 / 4 players
        var mpPayment = factory.MercadoPago.Pay(checkout.PaymentId.ToString());
        await factory.SendAsync(PaymentTestData.SignedNotification(mpPayment.Id, sellerId));

        var participants = await factory.ParticipantsAsync(match);
        // Ids are time-ordered: the organizer's slot was created with the match, the joiner's after.
        var (organizerSlot, joinerSlot) = (participants.OrderBy(p => p.Id).First(), participants.OrderBy(p => p.Id).Last());
        Assert.Equal(2, participants.Count);
        Assert.Equal(ParticipantPaymentStatus.Paid, joinerSlot.PaymentStatus);
        Assert.Equal(7_500m, joinerSlot.Amount);
        Assert.Equal(ParticipantPaymentStatus.Pending, organizerSlot.PaymentStatus);
        Assert.Equal(BookingStatus.Confirmed, await factory.BookingStatusAsync(match));   // booked, still looking for players
    }
}
