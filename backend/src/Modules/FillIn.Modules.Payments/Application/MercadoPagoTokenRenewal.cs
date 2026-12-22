using FillIn.Shared.Hosting;
using FillIn.Modules.Payments.Domain;
using FillIn.Modules.Payments.MercadoPago;
using FillIn.Modules.Payments.Persistence;
using FillIn.Shared.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Payments.Application;

/// <summary>
/// Keeps every club's Mercado Pago connection alive: a seller token lasts about 180 days, and one that expires
/// stops the club from charging. Tokens with less than TokenRenewal:RenewBefore left are exchanged for new ones
/// (OAuth refresh_token grant). A failed attempt is retried with backoff; if the token expires anyway, the club is
/// marked as disconnected and its owner is told to reconnect.
/// Safe to run on several servers: each connection is locked while it is renewed and re-checked under the lock.
/// </summary>
internal sealed class MercadoPagoTokenRenewal(
    PaymentsDbContext db,
    IMercadoPagoClient mercadoPago,
    SellerTokens sellerTokens,
    IClubPaymentAccounts clubs,
    IUserNotifier notifier,
    IOptions<PaymentOptions> options,
    TimeProvider clock,
    ILogger<MercadoPagoTokenRenewal> logger)
{
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromHours(12);

    /// <returns>How many connections were renewed.</returns>
    public async Task<int> RenewDueAsync(CancellationToken ct)
    {
        var settings = options.Value.TokenRenewal;
        var now = clock.GetUtcNow().UtcDateTime;
        var limit = now + settings.RenewBefore;

        var clubIds = await db.MercadoPagoConnections.AsNoTracking()
            .Where(c => c.ExpiresAt <= limit && (c.NextRenewalAttemptAt == null || c.NextRenewalAttemptAt <= now))
            .OrderBy(c => c.ExpiresAt).ThenBy(c => c.ClubId)
            .Select(c => c.ClubId)
            .Take(settings.BatchSize)
            .ToListAsync(ct);

        var renewed = 0;
        foreach (var clubId in clubIds)
        {
            db.ChangeTracker.Clear();
            if (await RenewAsync(clubId, ct)) renewed++;
        }

        return renewed;
    }

    private async Task<bool> RenewAsync(Guid clubId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var connection = await db.LockConnectionAsync(clubId, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var settings = options.Value.TokenRenewal;

        // Under the lock: another server may have renewed it, or the club reconnected, since the query.
        if (connection is null || connection.ExpiresAt > now + settings.RenewBefore
            || connection.NextRenewalAttemptAt > now)
        {
            return false;
        }

        try
        {
            var token = await mercadoPago.RefreshTokenAsync(sellerTokens.Unprotect(connection.EncryptedRefreshToken), ct);

            connection.EncryptedAccessToken = sellerTokens.Protect(token.AccessToken);
            connection.EncryptedRefreshToken = sellerTokens.Protect(token.RefreshToken);
            connection.PublicKey = token.PublicKey ?? connection.PublicKey;
            connection.ExpiresAt = now.AddSeconds(token.ExpiresInSeconds);
            connection.LiveMode = token.LiveMode;
            connection.RenewedAt = now;
            connection.RenewalFailures = 0;
            connection.NextRenewalAttemptAt = null;
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            logger.LogInformation("Renewed the Mercado Pago token of club {ClubId}", clubId);
            return true;
        }
        catch (Exception ex) when (ex is MercadoPagoException or HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            connection.RenewalFailures++;
            connection.NextRenewalAttemptAt = now + Backoff(connection.RenewalFailures);
            var expired = connection.ExpiresAt <= now;
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            // Never log tokens: the exception text only carries Mercado Pago's error body.
            logger.LogWarning(ex, "Could not renew the Mercado Pago token of club {ClubId} (failure {Failures})",
                clubId, connection.RenewalFailures);
            if (expired) await DisconnectAsync(clubId, connection.ExpiresAt, now, ct);
            return false;
        }
    }

    /// <summary>The token is gone: the club can't charge until its owner connects again.</summary>
    private async Task DisconnectAsync(Guid clubId, DateTime expiredAt, DateTime now, CancellationToken ct)
    {
        await clubs.SetMercadoPagoConnectedAsync(clubId, false, ct);
        var club = await clubs.GetClubAsync(clubId, ct);
        if (club is null) return;

        await notifier.NotifyAsync([new UserNotification(
            club.OwnerUserId,
            NotificationKind.Reminder,
            "Reconectá Mercado Pago",
            $"La conexión de {club.Name} con Mercado Pago venció y no pudimos renovarla. Conectala de nuevo para seguir cobrando online.",
            "/cobros",
            $"mp-reconnect:{clubId}:{expiredAt:yyyyMMdd}")], ct);
        logger.LogError("The Mercado Pago token of club {ClubId} expired and could not be renewed; the club was disconnected", clubId);
    }

    private static TimeSpan Backoff(int failures)
    {
        var backoff = TimeSpan.FromMinutes(15 * Math.Pow(2, Math.Min(failures - 1, 6)));
        return backoff > MaxBackoff ? MaxBackoff : backoff;
    }
}

/// <summary>Runs <see cref="MercadoPagoTokenRenewal"/> every Payments:TokenRenewal:Interval.</summary>
internal sealed class MercadoPagoTokenRenewalBackgroundService(
    IServiceScopeFactory scopes,
    IOptions<PaymentOptions> options,
    TimeProvider clock,
    ILogger<MercadoPagoTokenRenewalBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Each tick waits for the period; nothing runs back to back. Each run gets its own scope (and DbContext).
        using var timer = new PeriodicTimer(SweepInterval.Resolve(options.Value.TokenRenewal.Interval, "Mercado Pago token renewal", logger), clock);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<MercadoPagoTokenRenewal>().RenewDueAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Could not renew Mercado Pago tokens");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
