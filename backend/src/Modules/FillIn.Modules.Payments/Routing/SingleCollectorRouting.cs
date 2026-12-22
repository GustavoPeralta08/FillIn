using FillIn.Modules.Payments.Application;
using FillIn.Shared.Results;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Payments.Routing;

/// <summary>
/// "MercadoPago": the marketplace's own TEST account. Section "MercadoPago" (user-secrets in development):
/// AccessToken (APP_USR-…), PublicKey and MarketplaceFeePercentage.
/// </summary>
public sealed class SingleCollectorOptions
{
    public const string Section = "MercadoPago";

    public string AccessToken { get; set; } = string.Empty;

    /// <summary>Public by design: it is what a browser SDK would use. Checkout Pro itself doesn't need it.</summary>
    public string PublicKey { get; set; } = string.Empty;

    public decimal MarketplaceFeePercentage { get; set; } = 5m;
}

/// <summary>
/// SANDBOX ROUTING: every payment of every club is charged to the one account whose token is in
/// <c>MercadoPago:AccessToken</c>, so payments can be tested without clubs doing OAuth. Nothing is split: the fee is
/// computed and stored on the payment (so reports match) but Mercado Pago doesn't deduct it.
/// Replace with <see cref="ClubOAuthRouting"/> (Payments:Routing=ClubOAuth) before real money moves.
/// </summary>
internal sealed class SingleCollectorRouting(IOptions<SingleCollectorOptions> options) : IPaymentRouting
{
    public bool OnlinePaymentsConfigured => !string.IsNullOrWhiteSpace(options.Value.AccessToken);

    // TODO(payments-oauth): real money goes to each club, not to this account. Switch Payments:Routing to ClubOAuth
    // (ClubOAuthRouting: each club's OAuth token + marketplace_fee) once clubs connect their Mercado Pago accounts.
    public Task<Result<PaymentRoute>> RouteForClubAsync(Guid clubId, CancellationToken ct)
    {
        var settings = options.Value;
        Result<PaymentRoute> result = string.IsNullOrWhiteSpace(settings.AccessToken)
            ? PaymentErrors.CollectorNotConfigured
            : new PaymentRoute(settings.AccessToken, settings.MarketplaceFeePercentage, FeeDeductedByMercadoPago: false);
        return Task.FromResult(result);
    }

    /// <summary>
    /// Every payment is in the one account, whatever the notification's user_id says. A payment from somewhere else
    /// isn't found with this token, and the notification's signature already proves it comes from Mercado Pago.
    /// </summary>
    public Task<string?> TokenForNotificationAsync(string? collectorUserId, CancellationToken ct)
        => Task.FromResult(string.IsNullOrWhiteSpace(options.Value.AccessToken) ? null : options.Value.AccessToken);
}
