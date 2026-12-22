using System.Net;
using FillIn.Modules.Clubs.Contracts;
using FillIn.Modules.Payments.Application;
using FillIn.Modules.Payments.Persistence;
using FillIn.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FillIn.Modules.Payments.Tests;

[Collection(ApiCollection.Name)]
public sealed class CheckoutAndConnectionTests(PaymentsApiFactory factory)
{
    [Fact]
    public async Task Connecting_mercado_pago_marks_the_club_and_stores_the_token_encrypted()
    {
        var (club, sellerId, sellerToken) = await factory.CreateClubWithMercadoPagoAsync();

        var clubResponse = await (await club.Owner.GetAsync($"/api/clubs/{club.ClubId}")).ReadAsync<ClubResponse>();
        Assert.True(clubResponse.MpAccountConnected);

        await using var scope = factory.Services.CreateAsyncScope();
        var connection = await scope.ServiceProvider.GetRequiredService<PaymentsDbContext>().MercadoPagoConnections
            .SingleAsync(c => c.ClubId == club.ClubId);
        Assert.Equal(sellerId, connection.MpUserId);
        Assert.DoesNotContain(sellerToken, connection.EncryptedAccessToken);
    }

    [Fact]
    public async Task Connection_status_shows_when_and_how_the_account_was_connected()
    {
        var notYet = await factory.CreateVerifiedClubWithCourtAsync();
        var (club, sellerId, _) = await factory.CreateClubWithMercadoPagoAsync();

        var before = await (await notYet.Owner.GetAsync($"/api/payments/mercadopago/connection?clubId={notYet.ClubId}"))
            .ReadAsync<MercadoPagoConnectionResponse>();
        var after = await (await club.Owner.GetAsync($"/api/payments/mercadopago/connection?clubId={club.ClubId}"))
            .ReadAsync<MercadoPagoConnectionResponse>();

        Assert.False(before.Connected);
        Assert.Null(before.ConnectedAt);
        Assert.Equal(5m, before.PlatformFeePercent);
        Assert.True(after.Connected);
        Assert.Equal(sellerId, after.MpUserId);
        Assert.InRange(after.ConnectedAt!.Value, factory.Clock.GetUtcNow().UtcDateTime.AddSeconds(-1), factory.Clock.GetUtcNow().UtcDateTime); // PostgreSQL keeps microseconds
    }

    [Fact]
    public async Task Connection_status_of_another_club_is_forbidden()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var other = await factory.CreateVerifiedClubWithCourtAsync();

        var response = await other.Owner.GetAsync($"/api/payments/mercadopago/connection?clubId={club.ClubId}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Oauth_callback_with_a_forged_state_is_rejected()
    {
        var seller = factory.MercadoPago.NewSeller();

        var response = await factory.CreateClient().GetAsync(
            $"/api/payments/mercadopago/oauth-callback?code={seller.Code}&state=forged");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_oauth_state", await response.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task Checkout_uses_the_sellers_token_marketplace_fee_and_hold_as_expiration()
    {
        var (club, _, sellerToken) = await factory.CreateClubWithMercadoPagoAsync();
        var player = await factory.CreatePlayerAsync();
        var booking = await player.BookAsync(club.CourtId, PaymentTestData.TurnStart(factory, 0));

        var checkout = await player.CheckoutOkAsync(booking.Id);

        var preference = factory.MercadoPago.Preferences.Single(p => p.Request.ExternalReference == checkout.PaymentId.ToString());
        Assert.Equal(sellerToken, preference.SellerToken);
        Assert.Equal(30_000m, preference.Request.UnitPrice);
        Assert.Equal(1_500m, preference.Request.MarketplaceFee);              // 5 %
        Assert.Equal(booking.HoldExpiresAt!.Value, preference.Request.ExpiresAt, TimeSpan.FromMilliseconds(1));   // PostgreSQL keeps microseconds
        Assert.Equal(checkout.PaymentId.ToString(), preference.IdempotencyKey);
        Assert.StartsWith("https://sandbox.mercadopago.com.ar/", checkout.CheckoutUrl);
    }

    [Fact]
    public async Task Club_without_mercado_pago_cannot_charge_online()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var player = await factory.CreatePlayerAsync();
        var booking = await player.BookAsync(club.CourtId, PaymentTestData.TurnStart(factory, 0));

        var response = await player.CheckoutAsync(booking.Id);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("club_not_connected", await response.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task Only_the_organizer_pays_the_court()
    {
        var (club, _, _) = await factory.CreateClubWithMercadoPagoAsync();
        var organizer = await factory.CreatePlayerAsync();
        var stranger = await factory.CreatePlayerAsync();
        var booking = await organizer.BookAsync(club.CourtId, PaymentTestData.TurnStart(factory, 0));

        var response = await stranger.CheckoutAsync(booking.Id);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
