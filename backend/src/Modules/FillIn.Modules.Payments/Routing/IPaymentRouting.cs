using FillIn.Shared.Results;

namespace FillIn.Modules.Payments.Routing;

/// <summary>Whose Mercado Pago account charges a payment, and whether FillIn's fee is taken at the source.</summary>
/// <param name="AccessToken">The collector's access token: creates the preference, reads the payment, refunds it.</param>
/// <param name="FeePercent">FillIn's commission, as a percentage of the payment. Always recorded on the payment.</param>
/// <param name="FeeDeductedByMercadoPago">
/// True when Mercado Pago itself keeps the fee (marketplace_fee, needs the club's OAuth token) and pays the rest to the
/// club. False when everything lands in one account and the fee is only bookkeeping.
/// </param>
internal sealed record PaymentRoute(string AccessToken, decimal FeePercent, bool FeeDeductedByMercadoPago);

/// <summary>
/// The one place that decides where the money goes. Checkout, the webhook and refunds only ask this interface, so
/// switching from the single test collector to each club's own account is a configuration change
/// (<c>Payments:Routing</c>), not a code change.
/// </summary>
internal interface IPaymentRouting
{
    /// <summary>
    /// Whether online payments are switched on at all: the single collector's credentials are loaded, or the marketplace
    /// app is configured for OAuth. The app shows "pay online" only when this is true.
    /// </summary>
    bool OnlinePaymentsConfigured { get; }

    /// <summary>The account that collects a club's payments (checkout and refunds).</summary>
    Task<Result<PaymentRoute>> RouteForClubAsync(Guid clubId, CancellationToken ct);

    /// <summary>
    /// The access token that can read a notified payment. <paramref name="collectorUserId"/> is the "user_id" of the
    /// notification (the Mercado Pago account the payment belongs to), when it has one. Null: not ours, ignore it.
    /// </summary>
    Task<string?> TokenForNotificationAsync(string? collectorUserId, CancellationToken ct);
}

public static class PaymentRoutingMode
{
    public const string SingleCollector = "SingleCollector";
    public const string ClubOAuth = "ClubOAuth";
}
