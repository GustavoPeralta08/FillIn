using FillIn.Modules.Payments.Application;
using FillIn.Modules.Payments.Endpoints;
using FillIn.Modules.Payments.MercadoPago;
using FillIn.Modules.Payments.Persistence;
using FillIn.Modules.Payments.Routing;
using FillIn.Shared.Contracts;
using FillIn.Shared.Persistence;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Payments;

public static class PaymentsModule
{
    public static IServiceCollection AddPaymentsModule(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<PaymentsDbContext>(options =>
            options.UseModuleDatabase(connectionString, PaymentsDbContext.Schema));

        services.AddOptions<PaymentOptions>().BindConfiguration(PaymentOptions.Section);
        services.AddOptions<MercadoPagoOptions>().BindConfiguration(MercadoPagoOptions.Section);

        // Seller tokens and the OAuth state use Data Protection; its persisted key ring is set up in the API host
        // (AddFillInDataProtection), so they survive restarts.

        services.AddHttpClient<IMercadoPagoClient, MercadoPagoClient>((provider, http) =>
            http.BaseAddress = new Uri(provider.GetRequiredService<IOptions<MercadoPagoOptions>>().Value.ApiBaseUrl));

        services.AddOptions<SingleCollectorOptions>().BindConfiguration(SingleCollectorOptions.Section);
        services.AddScoped<ClubOAuthRouting>();
        services.AddScoped<SingleCollectorRouting>();
        services.AddScoped<IPaymentRouting>(provider => provider.GetRequiredService<IOptions<PaymentOptions>>().Value.Routing switch
        {
            PaymentRoutingMode.ClubOAuth => provider.GetRequiredService<ClubOAuthRouting>(),
            PaymentRoutingMode.SingleCollector => provider.GetRequiredService<SingleCollectorRouting>(),
            var other => throw new InvalidOperationException($"Payments:Routing '{other}' is not valid: use SingleCollector or ClubOAuth."),
        });
        services.AddScoped<SellerTokens>();
        services.AddScoped<ConnectionService>();
        services.AddScoped<MercadoPagoTokenRenewal>();
        services.AddHostedService<MercadoPagoTokenRenewalBackgroundService>();
        services.AddScoped<CheckoutService>();
        services.AddScoped<WebhookProcessor>();
        services.AddScoped<IPaymentRefunds, PaymentRefunds>();
        return services;
    }

    public static IEndpointRouteBuilder MapPaymentsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPaymentEndpoints();
        return app;
    }
}
