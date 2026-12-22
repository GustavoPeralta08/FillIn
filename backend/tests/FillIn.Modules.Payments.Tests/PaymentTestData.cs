using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Web;
using FillIn.Modules.Bookings.Contracts;
using FillIn.Modules.Bookings.Domain;
using FillIn.Modules.Bookings.Persistence;
using FillIn.Modules.Payments.Application;
using FillIn.Modules.Payments.Domain;
using FillIn.Modules.Payments.Persistence;
using FillIn.Shared.Time;
using FillIn.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FillIn.Modules.Payments.Tests;

internal static class PaymentTestData
{
    public static DateTimeOffset TurnStart(FillInApiFactory factory, int index)
        => CordobaTime.ToLocal(CordobaTime.ToUtc(CordobaTime.Today(factory.Clock).AddDays(7), Scenario.DailyTurns[index].Start));

    /// <summary>A verified club with a court, whose owner connected Mercado Pago through the OAuth endpoints.</summary>
    public static async Task<(TestClub Club, long SellerId, string SellerToken)> CreateClubWithMercadoPagoAsync(
        this PaymentsApiFactory factory, decimal depositPercentage = 100m, int cancellationNoticeHours = 24,
        bool requiresOnlinePayment = true)
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync(depositPercentage, cancellationNoticeHours, requiresOnlinePayment);
        var seller = factory.MercadoPago.NewSeller();

        var urlResponse = await club.Owner.GetAsync($"/api/payments/mercadopago/connect-url?clubId={club.ClubId}");
        urlResponse.EnsureSuccessStatusCode();
        var url = (await urlResponse.ReadAsync<Dictionary<string, string>>())["authorizationUrl"];
        var state = HttpUtility.ParseQueryString(new Uri(url).Query)["state"]!;

        // The browser comes back from Mercado Pago (anonymous request).
        var callback = await factory.CreateClient().GetAsync(
            $"/api/payments/mercadopago/oauth-callback?code={Uri.EscapeDataString(seller.Code)}&state={Uri.EscapeDataString(state)}");
        callback.EnsureSuccessStatusCode();

        return (club, seller.SellerId, seller.AccessToken);
    }

    public static async Task<BookingResponse> BookAsync(this HttpClient player, Guid courtId, DateTimeOffset startsAt, PaymentMode mode = PaymentMode.Full)
    {
        var response = await player.PostAsJsonAsync("/api/bookings", new CreateBookingRequest(courtId, startsAt, mode), ApiTestExtensions.Json);
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<BookingResponse>();
    }

    public static async Task<BookingPaymentResponse> PlanAsync(this HttpClient client, Guid bookingId)
    {
        var response = await client.GetAsync($"/api/bookings/{bookingId}/payment");
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<BookingPaymentResponse>();
    }

    public static async Task<BookingPaymentResponse> SetPlanAsync(this HttpClient client, Guid bookingId, PaymentMode mode, int? players)
    {
        var response = await client.PutAsJsonAsync($"/api/bookings/{bookingId}/payment",
            new SetPaymentPlanRequest(mode, players), ApiTestExtensions.Json);
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<BookingPaymentResponse>();
    }

    /// <summary>The player pays what the checkout asks and Mercado Pago tells FillIn.</summary>
    public static async Task<CheckoutResponse> PayAsync(this PaymentsApiFactory factory, HttpClient player, Guid bookingId, long sellerId)
    {
        var checkout = await player.CheckoutOkAsync(bookingId);
        var mpPayment = factory.MercadoPago.Pay(checkout.PaymentId.ToString());
        (await factory.SendAsync(SignedNotification(mpPayment.Id, sellerId))).EnsureSuccessStatusCode();
        return checkout;
    }

    public static Task<HttpResponseMessage> CheckoutAsync(this HttpClient player, Guid bookingId)
        => player.PostAsJsonAsync("/api/payments/checkout", new CheckoutRequest(bookingId), ApiTestExtensions.Json);

    public static async Task<CheckoutResponse> CheckoutOkAsync(this HttpClient player, Guid bookingId)
    {
        var response = await player.CheckoutAsync(bookingId);
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<CheckoutResponse>();
    }

    /// <summary>A Mercado Pago "payment" webhook, signed the way Mercado Pago signs it.</summary>
    public sealed record Notification(string Id, string MpPaymentId, long SellerId, string RequestId, string Ts, string Signature);

    public static Notification SignedNotification(string mpPaymentId, long sellerId, string? secret = null)
    {
        var requestId = Guid.NewGuid().ToString();
        var ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
        // Written independently from the production code, following Mercado Pago's documentation.
        var manifest = $"id:{mpPaymentId.ToLowerInvariant()};request-id:{requestId};ts:{ts};";
        var v1 = Convert.ToHexStringLower(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret ?? PaymentsApiFactory.WebhookSecret), Encoding.UTF8.GetBytes(manifest)));
        return new Notification(Random.Shared.NextInt64(10_000_000_000, 99_999_999_999).ToString(), mpPaymentId, sellerId,
            requestId, ts, $"ts={ts},v1={v1}");
    }

    public static Task<HttpResponseMessage> SendAsync(this FillInApiFactory factory, Notification n, string action = "payment.updated")
        => factory.CreateClient().SendAsync(WebhookRequest(n, action));

    private static HttpRequestMessage WebhookRequest(Notification n, string action)
    {
        var request = new HttpRequestMessage(HttpMethod.Post,
            $"/api/payments/webhooks/mercadopago?data.id={n.MpPaymentId}&type=payment")
        {
            Content = JsonContent.Create(new Dictionary<string, object>
            {
                ["id"] = long.Parse(n.Id),
                ["live_mode"] = false,
                ["type"] = "payment",
                ["date_created"] = DateTimeOffset.UtcNow,
                ["user_id"] = n.SellerId.ToString(),
                ["api_version"] = "v1",
                ["action"] = action,
                ["data"] = new Dictionary<string, string> { ["id"] = n.MpPaymentId },
            }),
        };
        request.Headers.Add("x-signature", n.Signature);
        request.Headers.Add("x-request-id", n.RequestId);
        return request;
    }

    public static async Task<BookingStatus> BookingStatusAsync(this FillInApiFactory factory, Guid bookingId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<BookingsDbContext>().Bookings
            .Where(b => b.Id == bookingId).Select(b => b.Status).SingleAsync();
    }

    public static async Task<Booking> BookingAsync(this FillInApiFactory factory, Guid bookingId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<BookingsDbContext>().Bookings.AsNoTracking()
            .SingleAsync(b => b.Id == bookingId);
    }

    public static async Task<List<Participant>> ParticipantsAsync(this FillInApiFactory factory, Guid bookingId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<BookingsDbContext>().Participants.AsNoTracking()
            .Where(p => p.BookingId == bookingId).ToListAsync();
    }

    public static async Task<Payment> PaymentAsync(this FillInApiFactory factory, Guid paymentId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<PaymentsDbContext>().Payments.AsNoTracking()
            .SingleAsync(p => p.Id == paymentId);
    }

    public static async Task<int> NotificationsStoredForAsync(this FillInApiFactory factory, string mpPaymentId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<PaymentsDbContext>().WebhookNotifications
            .CountAsync(n => n.ResourceId == mpPaymentId);
    }
}

internal static class OpenMatchTestData
{
    public static async Task<Guid> CreateOpenMatchAsync(this HttpClient organizer, Guid courtId, DateTimeOffset startsAt, int freeSlots)
    {
        var response = await System.Net.Http.Json.HttpClientJsonExtensions.PostAsJsonAsync(organizer, "/api/matches",
            new FillIn.Modules.Matches.Contracts.CreateMatchRequest(courtId, startsAt, null, freeSlots, null,
                FillIn.Modules.Matches.Contracts.MatchPaymentMode.Split),
            ApiTestExtensions.Json);
        response.EnsureSuccessStatusCode();
        return (await response.ReadAsync<FillIn.Modules.Matches.Contracts.MatchResponse>()).Id;
    }
}
