using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Payments.MercadoPago;

/// <summary>Mercado Pago REST API over HttpClient (no SDK). Tokens are never logged.</summary>
internal sealed class MercadoPagoClient(HttpClient http, IOptions<MercadoPagoOptions> options) : IMercadoPagoClient
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    public async Task<MpOAuthToken> ExchangeAuthorizationCodeAsync(string code, CancellationToken ct)
    {
        var settings = options.Value;
        var response = await http.PostAsJsonAsync("/oauth/token", new
        {
            ClientId = settings.ClientId,
            ClientSecret = settings.ClientSecret,
            GrantType = "authorization_code",
            Code = code,
            RedirectUri = settings.RedirectUri,
        }, Json, ct);
        var token = await ReadAsync<OAuthTokenDto>(response, "oauth/token", ct);
        return new MpOAuthToken(token.AccessToken, token.RefreshToken, token.PublicKey, token.UserId, token.ExpiresIn, token.LiveMode);
    }

    public async Task<MpOAuthToken> RefreshTokenAsync(string refreshToken, CancellationToken ct)
    {
        var settings = options.Value;
        var response = await http.PostAsJsonAsync("/oauth/token", new
        {
            ClientId = settings.ClientId,
            ClientSecret = settings.ClientSecret,
            GrantType = "refresh_token",
            RefreshToken = refreshToken,
        }, Json, ct);
        var token = await ReadAsync<OAuthTokenDto>(response, "oauth/token (refresh)", ct);
        return new MpOAuthToken(token.AccessToken, token.RefreshToken, token.PublicKey, token.UserId, token.ExpiresIn, token.LiveMode);
    }

    public async Task<MpPreference> CreatePreferenceAsync(
        string sellerAccessToken, MpPreferenceRequest request, string idempotencyKey, CancellationToken ct)
    {
        var body = new
        {
            Items = new[]
            {
                new { Title = request.Title, Quantity = 1, UnitPrice = request.UnitPrice, CurrencyId = "ARS" },
            },
            MarketplaceFee = request.MarketplaceFee,
            ExternalReference = request.ExternalReference,
            NotificationUrl = request.NotificationUrl,
            BackUrls = new { Success = request.SuccessUrl, Failure = request.FailureUrl, Pending = request.PendingUrl },
            AutoReturn = "approved",
            // Approved or rejected right away: a held booking can't wait for "pending" payments.
            BinaryMode = true,
            Expires = true,
            ExpirationDateTo = request.ExpiresAt.ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz", CultureInfo.InvariantCulture),
        };

        using var message = new HttpRequestMessage(HttpMethod.Post, "/checkout/preferences")
        {
            Content = JsonContent.Create(body, options: Json),
        };
        Authorize(message, sellerAccessToken, idempotencyKey);
        var preference = await ReadAsync<PreferenceDto>(await http.SendAsync(message, ct), "checkout/preferences", ct);
        return new MpPreference(preference.Id, preference.InitPoint, preference.SandboxInitPoint);
    }

    public async Task<MpPayment?> GetPaymentAsync(string sellerAccessToken, string paymentId, CancellationToken ct)
    {
        using var message = new HttpRequestMessage(HttpMethod.Get, $"/v1/payments/{Uri.EscapeDataString(paymentId)}");
        Authorize(message, sellerAccessToken, idempotencyKey: null);
        var response = await http.SendAsync(message, ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        var payment = await ReadAsync<PaymentDto>(response, "v1/payments", ct);
        return new MpPayment(payment.Id.ToString(CultureInfo.InvariantCulture), payment.Status, payment.ExternalReference, payment.TransactionAmount);
    }

    public async Task RefundAsync(string sellerAccessToken, string paymentId, string idempotencyKey, CancellationToken ct)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, $"/v1/payments/{Uri.EscapeDataString(paymentId)}/refunds")
        {
            Content = JsonContent.Create(new { }, options: Json),
        };
        Authorize(message, sellerAccessToken, idempotencyKey);
        await ReadAsync<JsonElement>(await http.SendAsync(message, ct), "v1/payments/refunds", ct);
    }

    private static void Authorize(HttpRequestMessage message, string accessToken, string? idempotencyKey)
    {
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        if (idempotencyKey is not null)
        {
            message.Headers.Add("X-Idempotency-Key", idempotencyKey);
        }
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, string endpoint, CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode)
        {
            // The body explains the error and contains no secrets; the request (with tokens) is not logged.
            var error = await response.Content.ReadAsStringAsync(ct);
            throw new MercadoPagoException($"Mercado Pago {endpoint} returned {(int)response.StatusCode}: {error}");
        }

        return await response.Content.ReadFromJsonAsync<T>(Json, ct)
            ?? throw new MercadoPagoException($"Mercado Pago {endpoint} returned an empty body.");
    }

    private sealed record OAuthTokenDto(
        string AccessToken, string RefreshToken, string? PublicKey, long UserId, int ExpiresIn, bool LiveMode);

    private sealed record PreferenceDto(string Id, string InitPoint, string SandboxInitPoint);

    private sealed record PaymentDto(long Id, string Status, string? ExternalReference, decimal TransactionAmount);
}
