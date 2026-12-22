using System.Net;
using System.Net.Http.Json;
using FillIn.Modules.Bookings.Contracts;
using FillIn.Modules.Bookings.Domain;
using FillIn.Modules.Clubs.Contracts;
using FillIn.Testing;

namespace FillIn.Modules.Payments.Tests;

/// <summary>The club's deposit (seña): only that part is charged online; the rest is paid at the club.</summary>
[Collection(ApiCollection.Name)]
public sealed class DepositTests(PaymentsApiFactory factory)
{
    [Fact]
    public async Task Checkout_charges_only_the_deposit_and_the_fee_is_on_that_amount()
    {
        var (club, sellerId, _) = await factory.CreateClubWithMercadoPagoAsync(depositPercentage: 30m);
        var player = await factory.CreatePlayerAsync();
        var booking = await player.BookAsync(club.CourtId, PaymentTestData.TurnStart(factory, 0));

        var checkout = await player.CheckoutOkAsync(booking.Id);

        Assert.Equal(9_000m, checkout.Amount);                       // 30 % of $30.000
        var preference = factory.MercadoPago.Preferences.Single(p => p.Request.ExternalReference == checkout.PaymentId.ToString());
        Assert.Equal(9_000m, preference.Request.UnitPrice);
        Assert.Equal(450m, preference.Request.MarketplaceFee);       // 5 % of what is charged
        Assert.Equal(30_000m, booking.Price);                        // the booking still costs the whole turn

        var plan = await player.PlanAsync(booking.Id);
        Assert.Equal(30m, plan.Deposit.Percentage);
        Assert.Equal(9_000m, plan.Deposit.OnlineTotal);
        Assert.Equal(21_000m, plan.Deposit.BalanceAtClub);
        Assert.Equal(9_000m, plan.MyCharge!.Amount);
    }

    [Fact]
    public async Task Paying_the_deposit_confirms_the_booking_and_the_agenda_shows_the_balance_at_the_club()
    {
        var (club, sellerId, _) = await factory.CreateClubWithMercadoPagoAsync(depositPercentage: 30m);
        var player = await factory.CreatePlayerAsync();
        var booking = await player.BookAsync(club.CourtId, PaymentTestData.TurnStart(factory, 0));

        await factory.PayAsync(player, booking.Id, sellerId);

        Assert.Equal(BookingStatus.Confirmed, await factory.BookingStatusAsync(booking.Id));
        var date = PaymentTestData.TurnStart(factory, 0).ToString("yyyy-MM-dd");
        var agenda = await (await club.Owner.GetAsync($"/api/clubs/{club.ClubId}/agenda?from={date}&days=1")).ReadAsync<ClubAgendaResponse>();
        var shown = agenda.Courts.Single().Bookings.Single(b => b.Id == booking.Id);
        Assert.Equal(9_000m, shown.PaidAmount);
        Assert.Equal(CourtPayment.DepositPaid, shown.Payment);
        Assert.Equal(30_000m, shown.Price);
    }

    [Fact]
    public async Task A_club_with_no_deposit_set_charges_the_full_turn()
    {
        var (club, _, _) = await factory.CreateClubWithMercadoPagoAsync(depositPercentage: 0m);
        var player = await factory.CreatePlayerAsync();
        var booking = await player.BookAsync(club.CourtId, PaymentTestData.TurnStart(factory, 0));

        var checkout = await player.CheckoutOkAsync(booking.Id);

        Assert.Equal(30_000m, checkout.Amount);
        var plan = await player.PlanAsync(booking.Id);
        Assert.Equal(100m, plan.Deposit.Percentage);
        Assert.Equal(0m, plan.Deposit.BalanceAtClub);
    }

    [Fact]
    public async Task A_booking_keeps_the_deposit_it_was_made_with_when_the_club_changes_it()
    {
        var (club, _, _) = await factory.CreateClubWithMercadoPagoAsync(depositPercentage: 30m);
        var player = await factory.CreatePlayerAsync();
        var booking = await player.BookAsync(club.CourtId, PaymentTestData.TurnStart(factory, 0));

        var update = await club.Owner.PutAsJsonAsync($"/api/clubs/{club.ClubId}",
            new ClubRequest("Club de Prueba", "Av. Hipólito Yrigoyen 123", "Nueva Córdoba", 50m, 48), ApiTestExtensions.Json);
        update.EnsureSuccessStatusCode();

        var checkout = await player.CheckoutOkAsync(booking.Id);
        Assert.Equal(9_000m, checkout.Amount);
        Assert.Equal(24, (await player.PlanAsync(booking.Id)).CancellationPolicy.NoticeHours);

        var other = await factory.CreatePlayerAsync();
        var next = await other.BookAsync(club.CourtId, PaymentTestData.TurnStart(factory, 1));
        Assert.Equal(50m, (await other.PlanAsync(next.Id)).Deposit.Percentage);   // new bookings use the new deposit
    }

    [Fact]
    public async Task Split_shares_are_charged_as_deposits_and_the_remainder_follows()
    {
        var (club, sellerId, _) = await factory.CreateClubWithMercadoPagoAsync(depositPercentage: 30m);
        var organizer = await factory.CreatePlayerAsync();
        var guest = await factory.CreatePlayerAsync();
        var booking = await organizer.BookAsync(club.CourtId, PaymentTestData.TurnStart(factory, 0));
        var plan = await organizer.SetPlanAsync(booking.Id, PaymentMode.Split, players: 2);
        Assert.Equal(15_000m, plan.SharePerPerson);
        Assert.Equal(4_500m, plan.MyCharge!.Amount);                    // 30 % of their $15.000 share

        var organizerPayment = await factory.PayAsync(organizer, booking.Id, sellerId);
        Assert.Equal(4_500m, organizerPayment.Amount);
        Assert.Equal(BookingStatus.Confirmed, await factory.BookingStatusAsync(booking.Id));

        (await guest.PostAsync($"/api/booking-invites/{plan.InviteCode}/join", null)).EnsureSuccessStatusCode();
        var afterOrganizer = await organizer.PlanAsync(booking.Id);
        Assert.Equal(4_500m, afterOrganizer.Remainder);                  // $9.000 of deposit in all, $4.500 paid

        var guestPayment = await factory.PayAsync(guest, booking.Id, sellerId);
        Assert.Equal(4_500m, guestPayment.Amount);
        Assert.Equal(0m, (await organizer.PlanAsync(booking.Id)).Remainder);
    }
}
