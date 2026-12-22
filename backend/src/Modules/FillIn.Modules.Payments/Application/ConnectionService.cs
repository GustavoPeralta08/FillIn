using System.Security.Cryptography;
using FillIn.Modules.Payments.Domain;
using FillIn.Modules.Payments.MercadoPago;
using FillIn.Modules.Payments.Persistence;
using FillIn.Shared.Contracts;
using FillIn.Shared.Results;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Payments.Application;

/// <summary>
/// OAuth connection of a club's Mercado Pago account (marketplace). The club_admin is sent to
/// Mercado Pago, authorizes FillIn, and comes back to our callback with a code we exchange for
/// the seller's tokens.
/// </summary>
internal sealed class ConnectionService(
    PaymentsDbContext db,
    IClubPaymentAccounts clubs,
    IMercadoPagoClient mercadoPago,
    SellerTokens sellerTokens,
    IDataProtectionProvider dataProtection,
    IOptions<MercadoPagoOptions> options,
    IOptions<PaymentOptions> paymentOptions,
    TimeProvider clock)
{
    private static readonly TimeSpan StateLifetime = TimeSpan.FromMinutes(15);

    // The OAuth "state" is a signed, encrypted, expiring "clubId:userId": no table needed, and
    // nobody can forge it to attach their Mercado Pago account to someone else's club.
    private readonly ITimeLimitedDataProtector _state = dataProtection
        .CreateProtector("FillIn.Payments.MercadoPago.OAuthState.v1")
        .ToTimeLimitedDataProtector();

    /// <summary>Whether the club's Mercado Pago account is connected, and how (for the club panel).</summary>
    public async Task<Result<MercadoPagoConnectionResponse>> GetStatusAsync(Guid clubId, Guid userId, CancellationToken ct)
    {
        var club = await clubs.GetClubAsync(clubId, ct);
        if (club is null) return PaymentErrors.ClubNotFound;
        if (club.OwnerUserId != userId) return PaymentErrors.NotYourClub;

        var connection = await db.MercadoPagoConnections.FindAsync([clubId], ct);
        var fee = paymentOptions.Value.PlatformFeePercent;
        return connection is null || !club.MpAccountConnected
            ? new MercadoPagoConnectionResponse(false, null, null, null, fee, null)
            : new MercadoPagoConnectionResponse(true, connection.ConnectedAt, connection.LiveMode, connection.MpUserId, fee, connection.ExpiresAt);
    }

    public async Task<Result<string>> GetAuthorizationUrlAsync(Guid clubId, Guid userId, CancellationToken ct)
    {
        var club = await clubs.GetClubAsync(clubId, ct);
        if (club is null) return PaymentErrors.ClubNotFound;
        if (club.OwnerUserId != userId) return PaymentErrors.NotYourClub;

        var settings = options.Value;
        var state = _state.Protect($"{clubId:N}:{userId:N}", StateLifetime);
        return $"{settings.AuthorizationUrl}?client_id={Uri.EscapeDataString(settings.ClientId)}" +
               $"&response_type=code&platform_id=mp&state={Uri.EscapeDataString(state)}" +
               $"&redirect_uri={Uri.EscapeDataString(settings.RedirectUri)}";
    }

    /// <summary>Handles the redirect back from Mercado Pago. Returns the connected club's id.</summary>
    public async Task<Result<Guid>> CompleteAsync(string? code, string? state, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(state) || !TryReadState(state, out var clubId, out var userId))
        {
            return PaymentErrors.InvalidOAuthState;
        }

        var club = await clubs.GetClubAsync(clubId, ct);
        if (club is null) return PaymentErrors.ClubNotFound;
        if (club.OwnerUserId != userId) return PaymentErrors.NotYourClub;

        MpOAuthToken token;
        try
        {
            token = await mercadoPago.ExchangeAuthorizationCodeAsync(code, ct);
        }
        catch (MercadoPagoException)
        {
            return PaymentErrors.MercadoPagoUnavailable;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var connection = await db.MercadoPagoConnections.FindAsync([clubId], ct);
        if (connection is null)
        {
            connection = new MercadoPagoConnection
            {
                ClubId = clubId,
                EncryptedAccessToken = string.Empty,
                EncryptedRefreshToken = string.Empty,
            };
            db.MercadoPagoConnections.Add(connection);
        }

        connection.MpUserId = token.UserId;
        connection.EncryptedAccessToken = sellerTokens.Protect(token.AccessToken);
        connection.EncryptedRefreshToken = sellerTokens.Protect(token.RefreshToken);
        connection.PublicKey = token.PublicKey;
        connection.ExpiresAt = now.AddSeconds(token.ExpiresInSeconds);
        connection.LiveMode = token.LiveMode;
        connection.RenewalFailures = 0;
        connection.NextRenewalAttemptAt = null;
        connection.ConnectedByUserId = userId;
        connection.ConnectedAt = now;
        await db.SaveChangesAsync(ct);

        // The token is renewed before it expires by MercadoPagoTokenRenewal (background job).
        await clubs.SetMercadoPagoConnectedAsync(clubId, true, ct);
        return clubId;
    }

    private bool TryReadState(string state, out Guid clubId, out Guid userId)
    {
        clubId = userId = Guid.Empty;
        try
        {
            var parts = _state.Unprotect(state).Split(':');
            return parts.Length == 2 && Guid.TryParse(parts[0], out clubId) && Guid.TryParse(parts[1], out userId);
        }
        catch (CryptographicException)
        {
            return false; // Tampered or expired.
        }
    }
}

/// <param name="LiveMode">False for Mercado Pago test (sandbox) accounts: they can't receive real money.</param>
/// <param name="PlatformFeePercent">What FillIn keeps of each online payment, in percent.</param>
public sealed record MercadoPagoConnectionResponse(
    bool Connected,
    DateTime? ConnectedAt,
    bool? LiveMode,
    long? MpUserId,
    decimal PlatformFeePercent,
    DateTime? TokenExpiresAt);
