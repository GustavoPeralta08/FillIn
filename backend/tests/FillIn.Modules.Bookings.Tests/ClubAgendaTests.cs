using System.Net;
using System.Net.Http.Json;
using FillIn.Modules.Bookings.Contracts;
using FillIn.Modules.Bookings.Domain;
using FillIn.Modules.Clubs.Contracts;
using FillIn.Shared.Contracts;
using FillIn.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace FillIn.Modules.Bookings.Tests;

[Collection(ApiCollection.Name)]
public sealed class ClubAgendaTests(FillInApiFactory factory)
{
    private string AgendaUrl(TestClub club, int days = 1)
        => $"/api/clubs/{club.ClubId}/agenda?from={BookingTestData.TestDate(factory):yyyy-MM-dd}&days={days}";

    [Fact]
    public async Task Agenda_shows_turns_bookings_with_their_payment_and_blocks()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var player = await factory.CreatePlayerAsync();

        var pending = await (await player.BookAsync(club.CourtId, BookingTestData.TurnStart(factory, 0))).ReadAsync<BookingResponse>();
        var paid = await (await player.BookAsync(club.CourtId, BookingTestData.TurnStart(factory, 1))).ReadAsync<BookingResponse>();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IBookingPayments>().ApplyApprovedPaymentAsync(paid.Id, null);
        }
        var late = BookingTestData.TurnStart(factory, 2);
        var manual = await (await club.Owner.BookManuallyAsync(club.CourtId, late, late.AddMinutes(90))).ReadAsync<BookingResponse>();
        var blockStart = BookingTestData.At(factory, new TimeOnly(9, 0));
        var block = await club.Owner.PostAsJsonAsync($"/api/clubs/{club.ClubId}/courts/{club.CourtId}/blocks",
            new BlockRequest(blockStart, blockStart.AddHours(2), BlockReason.Maintenance), ApiTestExtensions.Json);
        Assert.Equal(HttpStatusCode.Created, block.StatusCode);

        var response = await club.Owner.GetAsync(AgendaUrl(club));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var agenda = await response.ReadAsync<ClubAgendaResponse>();
        Assert.Equal(BookingTestData.TestDate(factory), agenda.From);
        Assert.Equal(agenda.From, agenda.To);
        var court = Assert.Single(agenda.Courts);
        Assert.Equal(club.CourtId, court.Id);
        Assert.Equal(Scenario.DailyTurns.Length, court.Turns.Count);
        Assert.Equal(BookingTestData.TurnStart(factory, 0), court.Turns[0].StartsAt);

        Assert.Equal(3, court.Bookings.Count);
        var byId = court.Bookings.ToDictionary(b => b.Id);
        Assert.Equal(CourtPayment.Pending, byId[pending.Id].Payment);
        Assert.Equal(BookingStatus.Held, byId[pending.Id].Status);
        Assert.Equal(CourtPayment.Paid, byId[paid.Id].Payment);
        Assert.Equal(paid.Price, byId[paid.Id].PaidAmount);
        Assert.Equal(CourtPayment.AtClub, byId[manual.Id].Payment);
        Assert.Equal("Juan (teléfono)", byId[manual.Id].Who);

        var blocked = Assert.Single(court.Blocks);
        Assert.Equal("maintenance", blocked.Reason);
        Assert.Equal(blockStart, blocked.StartsAt);
    }

    [Fact]
    public async Task Expired_holds_do_not_show_as_booked()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var player = await factory.CreatePlayerAsync();
        await player.BookAsync(club.CourtId, BookingTestData.TurnStart(factory, 0));

        factory.Clock.Advance(TimeSpan.FromMinutes(11));
        var agenda = await (await club.Owner.GetAsync(AgendaUrl(club))).ReadAsync<ClubAgendaResponse>();

        Assert.Empty(Assert.Single(agenda.Courts).Bookings);
    }

    [Fact]
    public async Task Agenda_of_another_club_is_forbidden()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var otherClub = await factory.CreateVerifiedClubWithCourtAsync();

        var response = await otherClub.Owner.GetAsync(AgendaUrl(club));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("not_your_club", await response.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task Agenda_covers_one_to_seven_days()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();

        var week = await (await club.Owner.GetAsync(AgendaUrl(club, 7))).ReadAsync<ClubAgendaResponse>();
        var tooLong = await club.Owner.GetAsync(AgendaUrl(club, 8));

        Assert.Equal(week.From.AddDays(6), week.To);
        Assert.Equal(7 * Scenario.DailyTurns.Length, Assert.Single(week.Courts).Turns.Count);
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal("invalid_agenda_range", await tooLong.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task Club_marks_a_manual_booking_as_collected_and_can_take_it_back()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var turn = BookingTestData.TurnStart(factory, 0);
        var manual = await (await club.Owner.BookManuallyAsync(club.CourtId, turn, turn.AddMinutes(90))).ReadAsync<BookingResponse>();

        var collected = await club.Owner.PutAsJsonAsync($"/api/bookings/{manual.Id}/paid-at-club", new PaidAtClubRequest(true), ApiTestExtensions.Json);
        Assert.Equal(HttpStatusCode.OK, collected.StatusCode);
        Assert.Equal(CourtPayment.Paid, (await collected.ReadAsync<AgendaBooking>()).Payment);

        var undone = await club.Owner.PutAsJsonAsync($"/api/bookings/{manual.Id}/paid-at-club", new PaidAtClubRequest(false), ApiTestExtensions.Json);
        Assert.Equal(CourtPayment.AtClub, (await undone.ReadAsync<AgendaBooking>()).Payment);
    }

    [Fact]
    public async Task Manual_booking_can_be_entered_already_collected()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var turn = BookingTestData.TurnStart(factory, 0);

        await club.Owner.PostAsJsonAsync("/api/bookings/manual",
            new ManualBookingRequest(club.CourtId, turn, turn.AddMinutes(90), "Ana", 30_000m, PaidAtClub: true), ApiTestExtensions.Json);
        var agenda = await (await club.Owner.GetAsync(AgendaUrl(club))).ReadAsync<ClubAgendaResponse>();

        Assert.Equal(CourtPayment.Paid, Assert.Single(Assert.Single(agenda.Courts).Bookings).Payment);
    }

    [Fact]
    public async Task App_bookings_cannot_be_marked_as_collected_and_others_cannot_mark()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var otherClub = await factory.CreateVerifiedClubWithCourtAsync();
        var player = await factory.CreatePlayerAsync();
        var fromApp = await (await player.BookAsync(club.CourtId, BookingTestData.TurnStart(factory, 0))).ReadAsync<BookingResponse>();
        var turn = BookingTestData.TurnStart(factory, 1);
        var manual = await (await club.Owner.BookManuallyAsync(club.CourtId, turn, turn.AddMinutes(90))).ReadAsync<BookingResponse>();

        var appMark = await club.Owner.PutAsJsonAsync($"/api/bookings/{fromApp.Id}/paid-at-club", new PaidAtClubRequest(true), ApiTestExtensions.Json);
        var foreignMark = await otherClub.Owner.PutAsJsonAsync($"/api/bookings/{manual.Id}/paid-at-club", new PaidAtClubRequest(true), ApiTestExtensions.Json);

        Assert.Equal(HttpStatusCode.BadRequest, appMark.StatusCode);
        Assert.Equal("not_paid_at_club", await appMark.ReadErrorCodeAsync());
        Assert.Equal(HttpStatusCode.Forbidden, foreignMark.StatusCode);
    }

    [Fact]
    public async Task Calendar_feed_lists_bookings_without_player_names()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var player = await factory.CreatePlayerAsync();
        await player.BookAsync(club.CourtId, BookingTestData.TurnStart(factory, 0));
        var turn = BookingTestData.TurnStart(factory, 1);
        await club.Owner.BookManuallyAsync(club.CourtId, turn, turn.AddMinutes(90));

        var feed = await (await club.Owner.PostAsync($"/api/clubs/{club.ClubId}/calendar-feed", null)).ReadAsync<CalendarFeedResponse>();
        var folded = await factory.CreateClient().GetStringAsync(new Uri(feed.Url).PathAndQuery);
        var ics = folded.Replace("\r\n ", ""); // undo the 75-octet line folding

        Assert.Contains("Reserva FillIn · pago pendiente", ics);
        Assert.Contains("Reserva manual · Juan (teléfono) · a cobrar en el club", ics);
        Assert.Equal(2, ics.Split("UID:booking-").Length - 1);
    }
}
