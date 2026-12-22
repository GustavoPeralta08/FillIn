using System.Net;
using System.Net.Http.Json;
using System.Web;
using FillIn.Modules.Bookings.Domain;
using FillIn.Modules.Payments.Domain;
using FillIn.Modules.Payments.Persistence;
using FillIn.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FillIn.Modules.Payments.Tests;

/// <summary>
/// Sandbox routing: every club is charged through the marketplace's own account (MercadoPago:AccessToken), so a club
/// that never did OAuth can still collect. The booking confirms from the webhook exactly as with OAuth.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class SingleCollectorTests : IDisposable
{
    private readonly PaymentsApiFactory factory;

    // A marketplace owner's id, which Mercado Pago puts in the notification's user_id. Nothing maps it to a club.
    private const long MarketplaceUserId = 1_234_567_890;

    public SingleCollectorTests(PaymentsApiFactory factory)
    {
        this.factory = factory;
        factory.UseSingleCollector = true;
    }

    public void Dispose()
    {
        factory.UseSingleCollector = false;
        factory.SingleCollectorToken = PaymentsApiFactory.MarketplaceToken;
    }

    [Fact]
    public async Task A_club_without_oauth_charges_through_the_marketplace_account_and_returns_a_checkout_url()
    {
        var (booking, player) = await BookAsync();

        var response = await player.CheckoutAsync(booking.Id);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var checkout = await response.ReadAsync<Application.CheckoutResponse>();
        Assert.Contains("sandbox.mercadopago", checkout.CheckoutUrl);                      // sandbox init_point
        var (token, request, _) = Assert.Single(factory.MercadoPago.Preferences, p => p.Request.ExternalReference == checkout.PaymentId.ToString());
        Assert.Equal(PaymentsApiFactory.MarketplaceToken, token);                           // always the one account
        Assert.Null(request.MarketplaceFee);                                                 // no split: nothing to deduct
        Assert.Equal(booking.Price * 0.05m, (await PaymentAsync(checkout.PaymentId)).PlatformFee);   // the 5% is still recorded
    }

    [Fact]
    public async Task Every_outcome_returns_to_the_result_screen_with_the_booking_and_the_payment()
    {
        var (booking, player) = await BookAsync();

        var checkout = await player.CheckoutOkAsync(booking.Id);

        var request = factory.MercadoPago.Preferences.Single(p => p.Request.ExternalReference == checkout.PaymentId.ToString()).Request;
        foreach (var (url, result) in new[] { (request.SuccessUrl, "ok"), (request.FailureUrl, "error"), (request.PendingUrl, "pendiente") })
        {
            var uri = new Uri(url);
            Assert.Equal("/pago", uri.AbsolutePath);
            var query = HttpUtility.ParseQueryString(uri.Query);
            Assert.Equal(booking.Id.ToString(), query["bookingId"]);
            Assert.Equal(checkout.PaymentId.ToString(), query["paymentId"]);
            Assert.Equal(result, query["resultado"]);
        }
    }

    [Fact]
    public async Task An_approved_payment_notification_confirms_the_booking_and_a_duplicate_changes_nothing()
    {
        var (booking, player) = await BookAsync();
        var checkout = await player.CheckoutOkAsync(booking.Id);
        var mpPayment = factory.MercadoPago.Pay(checkout.PaymentId.ToString());
        Assert.Equal(BookingStatus.Held, await factory.BookingStatusAsync(booking.Id));

        var notification = PaymentTestData.SignedNotification(mpPayment.Id, MarketplaceUserId);
        var first = await factory.SendAsync(notification);
        var again = await factory.SendAsync(notification);                                   // Mercado Pago retries

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(BookingStatus.Confirmed, await factory.BookingStatusAsync(booking.Id));
        var payment = await PaymentAsync(checkout.PaymentId);
        Assert.Equal(PaymentStatus.Approved, payment.Status);
        Assert.Equal(1, await CountNotificationsAsync(mpPayment.Id));
    }

    [Fact]
    public async Task A_merchant_order_notification_is_acknowledged_and_ignored()
    {
        var (booking, player) = await BookAsync();
        var checkout = await player.CheckoutOkAsync(booking.Id);
        var mpPayment = factory.MercadoPago.Pay(checkout.PaymentId.ToString());
        var notification = PaymentTestData.SignedNotification(mpPayment.Id, MarketplaceUserId);

        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/payments/webhooks/mercadopago?data.id={mpPayment.Id}&topic=merchant_order&type=merchant_order")
        {
            Content = JsonContent.Create(new { id = 99, type = "merchant_order", data = new { id = mpPayment.Id } }),
        };
        request.Headers.Add("x-signature", notification.Signature);
        request.Headers.Add("x-request-id", notification.RequestId);
        var response = await factory.CreateClient().SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);                                // 200: Mercado Pago stops retrying
        Assert.Equal(BookingStatus.Held, await factory.BookingStatusAsync(booking.Id));      // the payment topic decides
    }

    [Fact]
    public async Task A_split_share_paid_through_the_marketplace_account_marks_that_player_as_paid()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var organizer = await factory.CreatePlayerAsync();
        var booking = await organizer.BookAsync(club.CourtId, PaymentTestData.TurnStart(factory, 2));
        await organizer.SetPlanAsync(booking.Id, PaymentMode.Split, 4);

        var checkout = await organizer.CheckoutOkAsync(booking.Id);
        var mpPayment = factory.MercadoPago.Pay(checkout.PaymentId.ToString());
        (await factory.SendAsync(PaymentTestData.SignedNotification(mpPayment.Id, MarketplaceUserId))).EnsureSuccessStatusCode();

        var plan = await organizer.PlanAsync(booking.Id);
        Assert.Equal("paid", plan.Participants.Single(p => p.IsMe).PaymentStatus.ToString().ToLowerInvariant());
        Assert.True(checkout.Amount < booking.Price);                                         // only their share
    }

    [Fact]
    public async Task Without_a_marketplace_token_checkout_says_payments_are_not_configured_yet()
    {
        factory.SingleCollectorToken = "";
        var (booking, player) = await BookAsync();

        var response = await player.CheckoutAsync(booking.Id);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("collector_not_configured", await response.ReadErrorCodeAsync());
        Assert.DoesNotContain(factory.MercadoPago.Preferences, p => p.SellerToken == "");
    }

    private async Task<(FillIn.Modules.Bookings.Contracts.BookingResponse Booking, HttpClient Player)> BookAsync()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();      // never connected Mercado Pago
        var player = await factory.CreatePlayerAsync();
        return (await player.BookAsync(club.CourtId, PaymentTestData.TurnStart(factory, 1)), player);
    }

    private async Task<Payment> PaymentAsync(Guid id)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<PaymentsDbContext>().Payments.AsNoTracking().SingleAsync(p => p.Id == id);
    }

    private async Task<int> CountNotificationsAsync(string mpPaymentId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<PaymentsDbContext>().WebhookNotifications.CountAsync(n => n.ResourceId == mpPaymentId);
    }
}
