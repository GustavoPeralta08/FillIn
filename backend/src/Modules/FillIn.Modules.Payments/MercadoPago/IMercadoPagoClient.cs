namespace FillIn.Modules.Payments.MercadoPago;

/// <summary>The Mercado Pago REST calls FillIn uses. Seller calls use the club's access token.</summary>
public interface IMercadoPagoClient
{
    /// <summary>OAuth: exchanges the authorization code from the redirect for the seller's tokens.</summary>
    Task<MpOAuthToken> ExchangeAuthorizationCodeAsync(string code, CancellationToken ct);

    /// <summary>
    /// OAuth: trades the seller's refresh token for a new token pair. The refresh token is single-use: the new one
    /// replaces it, so the result must be saved before anything else.
    /// </summary>
    Task<MpOAuthToken> RefreshTokenAsync(string refreshToken, CancellationToken ct);

    /// <summary>Creates a Checkout Pro preference in the seller's account.</summary>
    Task<MpPreference> CreatePreferenceAsync(string sellerAccessToken, MpPreferenceRequest request, string idempotencyKey, CancellationToken ct);

    /// <summary>The payment, or null if Mercado Pago doesn't know it.</summary>
    Task<MpPayment?> GetPaymentAsync(string sellerAccessToken, string paymentId, CancellationToken ct);

    /// <summary>Full refund. The same idempotency key never refunds twice.</summary>
    Task RefundAsync(string sellerAccessToken, string paymentId, string idempotencyKey, CancellationToken ct);
}

public sealed record MpOAuthToken(
    string AccessToken,
    string RefreshToken,
    string? PublicKey,
    long UserId,
    int ExpiresInSeconds,
    bool LiveMode);

/// <param name="ExternalReference">Our payment id: how the webhook finds the payment.</param>
/// <param name="MarketplaceFee">FillIn's commission, in ARS, kept from the seller's amount. Null: no split (single collector).</param>
/// <param name="ExpiresAt">After this the checkout refuses to pay (end of the booking hold).</param>
public sealed record MpPreferenceRequest(
    string ExternalReference,
    string Title,
    decimal UnitPrice,
    decimal? MarketplaceFee,
    DateTimeOffset ExpiresAt,
    string? NotificationUrl,
    string SuccessUrl,
    string FailureUrl,
    string PendingUrl);

public sealed record MpPreference(string Id, string InitPoint, string SandboxInitPoint);

/// <param name="Status">Mercado Pago status: approved, pending, in_process, rejected, cancelled, refunded, charged_back…</param>
public sealed record MpPayment(string Id, string Status, string? ExternalReference, decimal TransactionAmount);

public sealed class MercadoPagoException(string message) : Exception(message);
