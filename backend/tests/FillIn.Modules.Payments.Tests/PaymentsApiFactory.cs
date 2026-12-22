using FillIn.Modules.Payments.MercadoPago;
using FillIn.Modules.Payments.Routing;
using Microsoft.Extensions.Options;
using FillIn.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FillIn.Modules.Payments.Tests;

/// <summary>The real API, with Mercado Pago replaced by <see cref="FakeMercadoPagoClient"/> (no network).</summary>
public sealed class PaymentsApiFactory : FillInApiFactory
{
    public const string WebhookSecret = "test-webhook-secret";

    public FakeMercadoPagoClient MercadoPago { get; } = new();

    public const string MarketplaceToken = "APP_USR-test-marketplace-token";

    /// <summary>
    /// Most tests exercise the per-club OAuth routing (each club connects its own account). A test that wants the single
    /// sandbox collector sets this and restores it in a finally block (tests of this collection run one at a time).
    /// </summary>
    public bool UseSingleCollector { get; set; }

    /// <summary>The marketplace token the single collector uses; empty = "not configured".</summary>
    public string SingleCollectorToken { get; set; } = MarketplaceToken;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Payments:PlatformFeePercent", "5");
        builder.UseSetting("Payments:Routing", PaymentRoutingMode.ClubOAuth);
        builder.UseSetting("Payments:MercadoPago:ClientId", "TEST-APP-ID");
        builder.UseSetting("Payments:MercadoPago:WebhookSecret", WebhookSecret);
        builder.UseSetting("Payments:MercadoPago:RedirectUri", "https://api.fillin.test/api/payments/mercadopago/oauth-callback");
        builder.UseSetting("Payments:MercadoPago:NotificationUrl", "https://api.fillin.test/api/payments/webhooks/mercadopago");
        builder.UseSetting("Payments:MercadoPago:PlayerReturnUrl", "https://app.fillin.test/pago");
        builder.UseSetting("Payments:MercadoPago:UseSandbox", "true");
        // The release background service runs on the fake clock, so advancing it would fire the service in the middle
        // of a test. Tests call the releaser themselves instead (the service only loops over the same methods).
        builder.UseSetting("Bookings:HoldReleaseInterval", "20.00:00:00");
        // Same for the Mercado Pago token renewal: tests run it by hand.
        builder.UseSetting("Payments:TokenRenewal:Interval", "20.00:00:00");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IMercadoPagoClient>();
            services.AddSingleton<IMercadoPagoClient>(MercadoPago);

            // Keep the module's real routing choice, but let a test switch to the single collector.
            var real = services.Last(d => d.ServiceType == typeof(IPaymentRouting)).ImplementationFactory!;
            services.AddScoped<IPaymentRouting>(provider => UseSingleCollector
                ? new SingleCollectorRouting(Options.Create(new SingleCollectorOptions
                {
                    AccessToken = SingleCollectorToken,
                    PublicKey = "APP_USR-test-public-key",
                    MarketplaceFeePercentage = 5m,
                }))
                : (IPaymentRouting)real(provider));
        });
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<PaymentsApiFactory>
{
    public const string Name = "api";
}
