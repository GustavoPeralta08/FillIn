using FillIn.Modules.Clubs.Persistence;
using FillIn.Modules.Notifications.Contracts;
using FillIn.Modules.Payments.Application;
using FillIn.Modules.Payments.Domain;
using FillIn.Modules.Payments.Persistence;
using FillIn.Testing;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FillIn.Modules.Payments.Tests;

/// <summary>Each club's Mercado Pago token (about 180 days) is renewed by the background job before it expires.</summary>
[Collection(ApiCollection.Name)]
public sealed class TokenRenewalTests(PaymentsApiFactory factory)
{
    [Fact]
    public async Task A_token_close_to_expiring_is_renewed_and_checkouts_use_the_new_one()
    {
        var (club, sellerId, oldToken) = await factory.CreateClubWithMercadoPagoAsync();
        await SetExpiryAsync(club.ClubId, DaysFromNow(10));
        var before = await ConnectionAsync(club.ClubId);

        await RenewAsync();

        var after = await ConnectionAsync(club.ClubId);
        Assert.True(after.ExpiresAt > DaysFromNow(170));                                   // a fresh ~180 days
        Assert.NotNull(after.RenewedAt);
        Assert.Equal(0, after.RenewalFailures);
        Assert.NotEqual(before.EncryptedAccessToken, after.EncryptedAccessToken);
        Assert.StartsWith("APP_USR-renewed-", Unprotect(after.EncryptedAccessToken));
        Assert.StartsWith("TG-renewed-", Unprotect(after.EncryptedRefreshToken));

        var player = await factory.CreatePlayerAsync();
        var booking = await player.BookAsync(club.CourtId, PaymentTestData.TurnStart(factory, 0));
        await factory.PayAsync(player, booking.Id, sellerId);
        Assert.NotEqual(oldToken, factory.MercadoPago.Preferences.Last().SellerToken);     // the new token is the one used
        Assert.StartsWith("APP_USR-renewed-", factory.MercadoPago.Preferences.Last().SellerToken);
    }

    [Fact]
    public async Task A_token_with_plenty_of_time_left_is_left_alone()
    {
        var (club, _, _) = await factory.CreateClubWithMercadoPagoAsync();
        var before = await ConnectionAsync(club.ClubId);

        await RenewAsync();

        var after = await ConnectionAsync(club.ClubId);
        Assert.Equal(before.EncryptedAccessToken, after.EncryptedAccessToken);
        Assert.Null(after.RenewedAt);
    }

    [Fact]
    public async Task Renewing_again_later_works_because_the_new_refresh_token_was_saved()
    {
        var (club, _, _) = await factory.CreateClubWithMercadoPagoAsync();

        await SetExpiryAsync(club.ClubId, DaysFromNow(5));
        await RenewAsync();
        var first = Unprotect((await ConnectionAsync(club.ClubId)).EncryptedAccessToken);
        await SetExpiryAsync(club.ClubId, DaysFromNow(5));
        await RenewAsync();

        var second = Unprotect((await ConnectionAsync(club.ClubId)).EncryptedAccessToken);
        Assert.NotEqual(first, second);
        Assert.Equal(0, (await ConnectionAsync(club.ClubId)).RenewalFailures);
    }

    [Fact]
    public async Task A_refused_renewal_is_retried_later_with_backoff_and_the_old_token_keeps_working_meanwhile()
    {
        var (club, _, _) = await factory.CreateClubWithMercadoPagoAsync();
        await SetExpiryAsync(club.ClubId, DaysFromNow(10));
        var before = await ConnectionAsync(club.ClubId);

        factory.MercadoPago.FailRenewals = true;
        try
        {
            await RenewAsync();
            var failed = await ConnectionAsync(club.ClubId);
            Assert.Equal(1, failed.RenewalFailures);
            Assert.NotNull(failed.NextRenewalAttemptAt);
            Assert.Equal(before.EncryptedAccessToken, failed.EncryptedAccessToken);       // nothing lost
            Assert.True(await ClubIsConnectedAsync(club.ClubId));                           // still has 10 days

            await RenewAsync();                                                             // inside the backoff: not even tried
            Assert.Equal(1, (await ConnectionAsync(club.ClubId)).RenewalFailures);
        }
        finally
        {
            factory.MercadoPago.FailRenewals = false;
        }

        factory.Clock.Advance(TimeSpan.FromHours(1));                                       // past the 15-minute first backoff
        await RenewAsync();

        var renewed = await ConnectionAsync(club.ClubId);
        Assert.Equal(0, renewed.RenewalFailures);
        Assert.Null(renewed.NextRenewalAttemptAt);
        Assert.NotEqual(before.EncryptedAccessToken, renewed.EncryptedAccessToken);
    }

    [Fact]
    public async Task A_token_that_expires_without_renewing_disconnects_the_club_and_tells_its_owner()
    {
        var (club, _, _) = await factory.CreateClubWithMercadoPagoAsync();
        await SetExpiryAsync(club.ClubId, factory.Clock.GetUtcNow().UtcDateTime.AddDays(-1));

        factory.MercadoPago.FailRenewals = true;
        try
        {
            await RenewAsync();
        }
        finally
        {
            factory.MercadoPago.FailRenewals = false;
        }

        Assert.False(await ClubIsConnectedAsync(club.ClubId));
        var center = await (await club.Owner.GetAsync("/api/notifications")).ReadAsync<NotificationListResponse>();
        Assert.Contains(center.Items, n => n.Title == "Reconectá Mercado Pago" && n.Url == "/cobros");
        var status = await (await club.Owner.GetAsync($"/api/payments/mercadopago/connection?clubId={club.ClubId}")).ReadAsync<MercadoPagoConnectionResponse>();
        Assert.False(status.Connected);
    }

    private DateTime DaysFromNow(int days) => factory.Clock.GetUtcNow().UtcDateTime.AddDays(days);

    private async Task RenewAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<MercadoPagoTokenRenewal>().RenewDueAsync(CancellationToken.None);
    }

    private async Task<MercadoPagoConnection> ConnectionAsync(Guid clubId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<PaymentsDbContext>().MercadoPagoConnections.AsNoTracking()
            .SingleAsync(c => c.ClubId == clubId);
    }

    private async Task SetExpiryAsync(Guid clubId, DateTime expiresAt)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<PaymentsDbContext>().MercadoPagoConnections
            .Where(c => c.ClubId == clubId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.ExpiresAt, expiresAt));
    }

    private async Task<bool> ClubIsConnectedAsync(Guid clubId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ClubsDbContext>().Clubs.AsNoTracking()
            .Where(c => c.Id == clubId).Select(c => c.MpAccountConnected).SingleAsync();
    }

    private string Unprotect(string value)
    {
        using var scope = factory.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<SellerTokens>().Unprotect(value);
    }
}
