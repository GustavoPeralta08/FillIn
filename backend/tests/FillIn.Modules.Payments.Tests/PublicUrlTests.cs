using System.Net;
using System.Net.Http.Json;
using FillIn.Modules.Payments.Application;
using FillIn.Modules.Payments.MercadoPago;
using FillIn.Testing;

namespace FillIn.Modules.Payments.Tests;

/// <summary>
/// The webhook and return URLs come from configuration (environment variables on the server), so the same build works
/// with an ngrok tunnel locally and with the real domain on the VPS. And the app can ask whether to offer paying online.
/// </summary>
public sealed class PublicUrlTests
{
    private const string WebhookRoute = "/api/payments/webhooks/mercadopago";

    [Fact]
    public void The_webhook_url_is_built_from_the_public_api_base_url()
    {
        var options = new MercadoPagoOptions { PublicApiBaseUrl = "https://abc123.ngrok-free.app/" };

        Assert.Equal("https://abc123.ngrok-free.app/api/payments/webhooks/mercadopago", options.ResolveNotificationUrl(WebhookRoute));
    }

    [Fact]
    public void An_explicit_notification_url_wins_and_no_public_url_sends_none()
    {
        Assert.Equal("https://api.fillin.ar/hook",
            new MercadoPagoOptions { PublicApiBaseUrl = "https://x.test", NotificationUrl = "https://api.fillin.ar/hook" }.ResolveNotificationUrl(WebhookRoute));
        Assert.Null(new MercadoPagoOptions().ResolveNotificationUrl(WebhookRoute));
    }

    [Fact]
    public void The_result_screen_is_the_player_apps_pago_page()
    {
        Assert.Equal("https://app.fillin.ar/pago", new MercadoPagoOptions { PlayerAppBaseUrl = "https://app.fillin.ar/" }.ResolvePlayerReturnUrl());
        Assert.Equal("https://x.test/vuelta", new MercadoPagoOptions { PlayerAppBaseUrl = "https://app.fillin.ar", PlayerReturnUrl = "https://x.test/vuelta" }.ResolvePlayerReturnUrl());
    }
}

/// <summary>GET /api/payments/availability: "pay online" is offered only when the collector's credentials are loaded.</summary>
[Collection(ApiCollection.Name)]
public sealed class PaymentAvailabilityTests(PaymentsApiFactory factory) : IDisposable
{
    public void Dispose()
    {
        factory.UseSingleCollector = false;
        factory.SingleCollectorToken = PaymentsApiFactory.MarketplaceToken;
    }

    [Fact]
    public async Task Online_payments_are_available_when_the_test_credentials_are_loaded()
    {
        factory.UseSingleCollector = true;

        var availability = await factory.CreateClient().GetFromJsonAsync<PaymentAvailabilityResponse>("/api/payments/availability");

        Assert.True(availability!.Online);
        Assert.True(availability.Sandbox);
    }

    [Fact]
    public async Task Online_payments_are_off_without_an_access_token()
    {
        factory.UseSingleCollector = true;
        factory.SingleCollectorToken = string.Empty;

        var response = await factory.CreateClient().GetAsync("/api/payments/availability");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False((await response.Content.ReadFromJsonAsync<PaymentAvailabilityResponse>())!.Online);
    }
}
