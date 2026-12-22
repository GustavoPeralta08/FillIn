using System.Collections.Concurrent;
using FillIn.Modules.Payments.MercadoPago;

namespace FillIn.Modules.Payments.Tests;

/// <summary>Stands in for Mercado Pago: records what FillIn sends and returns payments the test sets up.</summary>
public sealed class FakeMercadoPagoClient : IMercadoPagoClient
{
    private long _nextSellerId = 900_000;
    private long _nextPaymentId = 50_000_000;

    public ConcurrentDictionary<string, (string Token, long SellerId)> AuthorizationCodes { get; } = new();
    public ConcurrentQueue<(string SellerToken, MpPreferenceRequest Request, string IdempotencyKey)> Preferences { get; } = new();
    public ConcurrentDictionary<string, MpPayment> Payments { get; } = new();
    public ConcurrentQueue<(string PaymentId, string IdempotencyKey)> Refunds { get; } = new();
    private readonly ConcurrentDictionary<string, int> _paymentReads = new();

    /// <summary>A code the OAuth callback can exchange, for a new seller account.</summary>
    public (string Code, string AccessToken, long SellerId) NewSeller()
    {
        var sellerId = Interlocked.Increment(ref _nextSellerId);
        var code = $"TG-code-{sellerId}";
        var token = $"APP_USR-seller-token-{sellerId}";
        AuthorizationCodes[code] = (token, sellerId);
        return (code, token, sellerId);
    }

    /// <summary>Simulates the player paying the last preference created for <paramref name="externalReference"/>.</summary>
    public MpPayment Pay(string externalReference, string status = "approved", decimal? amount = null)
    {
        var preference = Preferences.Last(p => p.Request.ExternalReference == externalReference);
        var payment = new MpPayment(
            Interlocked.Increment(ref _nextPaymentId).ToString(),
            status,
            externalReference,
            amount ?? preference.Request.UnitPrice);
        Payments[payment.Id] = payment;
        return payment;
    }

    public int ReadsOf(string paymentId) => _paymentReads.GetValueOrDefault(paymentId);

    public Task<MpOAuthToken> ExchangeAuthorizationCodeAsync(string code, CancellationToken ct)
        => AuthorizationCodes.TryGetValue(code, out var seller)
            ? Task.FromResult(new MpOAuthToken(seller.Token, $"TG-refresh-{seller.SellerId}", "APP_USR-public", seller.SellerId, 15_552_000, LiveMode: false))
            : throw new MercadoPagoException("invalid_grant");

    /// <summary>Renewals Mercado Pago accepted, by seller refresh token. Tokens are single-use, like the real ones.</summary>
    public int Renewals { get; private set; }

    /// <summary>While true, Mercado Pago refuses to renew tokens.</summary>
    public bool FailRenewals { get; set; }

    private readonly ConcurrentDictionary<string, long> _refreshTokens = new();

    public Task<MpOAuthToken> RefreshTokenAsync(string refreshToken, CancellationToken ct)
    {
        if (FailRenewals) throw new MercadoPagoException("invalid_grant");
        // The refresh token of the OAuth exchange is "TG-refresh-{sellerId}"; renewed ones are "TG-renewed-{n}-{sellerId}".
        var sellerId = long.Parse(refreshToken[(refreshToken.LastIndexOf('-') + 1)..]);
        if (!(refreshToken.StartsWith("TG-refresh-") || _refreshTokens.TryRemove(refreshToken, out _)))
            throw new MercadoPagoException("invalid_grant: refresh token already used");

        var n = ++Renewals;
        var next = $"TG-renewed-{n}-{sellerId}";
        _refreshTokens[next] = sellerId;
        return Task.FromResult(new MpOAuthToken($"APP_USR-renewed-{n}-{sellerId}", next, "APP_USR-public", sellerId, 15_552_000, LiveMode: false));
    }

    public Task<MpPreference> CreatePreferenceAsync(string sellerAccessToken, MpPreferenceRequest request, string idempotencyKey, CancellationToken ct)
    {
        Preferences.Enqueue((sellerAccessToken, request, idempotencyKey));
        var id = $"pref-{request.ExternalReference}";
        return Task.FromResult(new MpPreference(id,
            $"https://www.mercadopago.com.ar/checkout/v1/redirect?pref_id={id}",
            $"https://sandbox.mercadopago.com.ar/checkout/v1/redirect?pref_id={id}"));
    }

    public Task<MpPayment?> GetPaymentAsync(string sellerAccessToken, string paymentId, CancellationToken ct)
    {
        _paymentReads.AddOrUpdate(paymentId, 1, (_, reads) => reads + 1);
        return Task.FromResult(Payments.TryGetValue(paymentId, out var payment) ? payment : null);
    }

    /// <summary>While true, Mercado Pago refuses refunds (to test that a cancellation can be retried).</summary>
    public bool FailRefunds { get; set; }

    public Task RefundAsync(string sellerAccessToken, string paymentId, string idempotencyKey, CancellationToken ct)
    {
        if (FailRefunds) throw new MercadoPagoException("refund_unavailable");
        Refunds.Enqueue((paymentId, idempotencyKey));
        return Task.CompletedTask;
    }
}
