using FillIn.Modules.Payments.Application;
using FillIn.Modules.Payments.Persistence;
using FillIn.Shared.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Payments.Routing;

/// <summary>
/// TODO(production): this is the real routing, kept ready but OFF by default. Each club connects its own Mercado Pago
/// account with OAuth (ConnectionService); the payment is created with the club's token and Mercado Pago deducts
/// FillIn's fee (marketplace_fee, Payments:PlatformFeePercent) and pays the rest straight to the club.
/// To enable it: set <c>Payments:Routing=ClubOAuth</c>, the OAuth application's ClientId/ClientSecret, the
/// RedirectUri, and have every club connect. No other code changes.
/// </summary>
internal sealed class ClubOAuthRouting(
    PaymentsDbContext db,
    SellerTokens sellerTokens,
    IOptions<PaymentOptions> paymentOptions,
    IOptions<MercadoPago.MercadoPagoOptions> mercadoPagoOptions) : IPaymentRouting
{
    public bool OnlinePaymentsConfigured =>
        !string.IsNullOrWhiteSpace(mercadoPagoOptions.Value.ClientId) && !string.IsNullOrWhiteSpace(mercadoPagoOptions.Value.ClientSecret);

    public async Task<Result<PaymentRoute>> RouteForClubAsync(Guid clubId, CancellationToken ct)
    {
        var connection = await db.MercadoPagoConnections.AsNoTracking().SingleOrDefaultAsync(c => c.ClubId == clubId, ct);
        if (connection is null) return PaymentErrors.ClubNotConnected;
        return new PaymentRoute(
            sellerTokens.Unprotect(connection.EncryptedAccessToken),
            paymentOptions.Value.PlatformFeePercent,
            FeeDeductedByMercadoPago: true);
    }

    public async Task<string?> TokenForNotificationAsync(string? collectorUserId, CancellationToken ct)
    {
        if (!long.TryParse(collectorUserId, out var sellerUserId)) return null;
        var connection = await db.MercadoPagoConnections.AsNoTracking().FirstOrDefaultAsync(c => c.MpUserId == sellerUserId, ct);
        return connection is null ? null : sellerTokens.Unprotect(connection.EncryptedAccessToken);
    }
}
