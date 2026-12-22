using FillIn.Modules.Bookings.Contracts;
using FillIn.Modules.Bookings.Domain;
using FillIn.Modules.Bookings.Persistence;
using FillIn.Shared;
using FillIn.Shared.Contracts;
using FillIn.Shared.Persistence;
using FillIn.Shared.Results;
using FillIn.Shared.Time;
using Microsoft.EntityFrameworkCore;

namespace FillIn.Modules.Bookings.Application;

/// <summary>
/// The club panel's occupancy calendar: for each court of the club, its turns placed on each day,
/// the bookings that occupy it (held or confirmed) and its blocks. Free turns are the turns that
/// nothing overlaps; the panel works that out.
/// </summary>
internal sealed class ClubAgendaService(
    BookingsDbContext db,
    IClubsCatalog clubs,
    IUserDirectory users,
    TimeProvider clock)
{
    public const int MaxDays = 7;

    public async Task<Result<ClubAgendaResponse>> GetAsync(
        Guid clubAdminId, Guid clubId, DateOnly? from, int? days, CancellationToken ct)
    {
        var today = CordobaTime.Today(clock);
        var first = from ?? today;
        var count = days ?? MaxDays;
        if (count is < 1 or > MaxDays || Math.Abs(first.DayNumber - today.DayNumber) > 366)
        {
            return BookingErrors.InvalidAgendaRange;
        }

        var club = await clubs.GetClubCourtsAsync(clubId, ct);
        if (club is null) return BookingErrors.ClubNotFound;
        if (club.OwnerUserId != clubAdminId) return BookingErrors.NotYourClubAgenda;

        var courtIds = club.Courts.Select(c => c.CourtId).ToList();
        var fromUtc = CordobaTime.ToUtc(first, TimeOnly.MinValue);
        var toUtc = CordobaTime.ToUtc(first.AddDays(count), TimeOnly.MinValue);

        // Turns of each day (one query per weekday shown).
        var turns = courtIds.ToDictionary(id => id, _ => new List<AgendaTurn>());
        for (var date = first; date < first.AddDays(count); date = date.AddDays(1))
        {
            var byCourt = await clubs.GetTurnsByCourtAsync(courtIds, date.DayOfWeek, ct);
            foreach (var (courtId, courtTurns) in byCourt)
            {
                turns[courtId].AddRange(courtTurns.Select(t => TurnPeriod.Of(date, t)).Select(p =>
                    new AgendaTurn(CordobaTime.ToLocal(p.StartUtc), CordobaTime.ToLocal(p.EndUtc), p.Price)));
            }
        }

        var occupied = await ActiveBookings(db, clock, courtIds, fromUtc, toUtc)
            .Include(b => b.Participants)
            .ToListAsync(ct);
        var bookings = occupied.Where(b => b.Source != BookingSource.Block).ToList();
        var blocks = occupied.Where(b => b.Source == BookingSource.Block).ToList();
        var organizers = bookings.Where(b => b.Source == BookingSource.App).Select(b => b.OrganizerId).Distinct().ToList();
        var names = organizers.Count == 0 ? new Dictionary<Guid, UserCard>() : await users.GetUsersAsync(organizers, ct);


        var courts = club.Courts.Select(c => new AgendaCourt(
                c.CourtId, c.CourtName, c.Sport, c.Format, c.Indoor,
                turns[c.CourtId],
                bookings.Where(b => b.CourtId == c.CourtId)
                    .Select(b => ToAgenda(b, WhoOf(b, names)))
                    .ToList(),
                blocks.Where(b => b.CourtId == c.CourtId)
                    .Select(b => new AgendaBlock(b.Id, CordobaTime.ToLocal(b.StartsAt), CordobaTime.ToLocal(b.EndsAt), EnumText.ToDb(b.BlockReason!.Value)))
                    .ToList()))
            .ToList();

        return new ClubAgendaResponse(first, first.AddDays(count - 1), courts);
    }

    /// <summary>The club marks a manual (pay-at-the-club) booking as collected, or takes the mark back.</summary>
    public async Task<Result<AgendaBooking>> SetPaidAtClubAsync(
        Guid clubAdminId, Guid bookingId, bool paid, CancellationToken ct)
    {
        var booking = await db.Bookings.Include(b => b.Participants).SingleOrDefaultAsync(b => b.Id == bookingId, ct);
        if (booking is null || booking.Status == BookingStatus.Cancelled) return BookingErrors.BookingNotFound;

        var court = await clubs.GetCourtAsync(booking.CourtId, ct);
        if (court is null) return BookingErrors.BookingNotFound;
        if (court.ClubOwnerUserId != clubAdminId) return BookingErrors.NotYourClub;
        if (booking.Source == BookingSource.Block) return BookingErrors.BookingNotFound;
        if (booking.PaymentMode != PaymentMode.Offline) return BookingErrors.NotPaidAtClub;

        booking.PaidAtClubAt = paid ? booking.PaidAtClubAt ?? clock.GetUtcNow().UtcDateTime : null;
        await db.SaveChangesAsync(ct);
        return ToAgenda(booking, WhoOf(booking, new Dictionary<Guid, UserCard>()));
    }

    /// <summary>Bookings that occupy these courts in [fromUtc, toUtc): confirmed, or held and not expired. By start.</summary>
    internal static IQueryable<Booking> ActiveBookings(
        BookingsDbContext db, TimeProvider clock, IReadOnlyCollection<Guid> courtIds, DateTime fromUtc, DateTime toUtc)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return db.Bookings.AsNoTracking()
            .Where(b => courtIds.Contains(b.CourtId)
                && (b.Status == BookingStatus.Confirmed || (b.Status == BookingStatus.Held && b.HoldExpiresAt > now))
                && b.StartsAt < toUtc && b.EndsAt > fromUtc)
            .OrderBy(b => b.StartsAt);
    }

    private static AgendaBooking ToAgenda(Booking b, string who)
    {
        var (paid, state) = CourtPayments.Of(b);
        return new AgendaBooking(
            b.Id,
            CordobaTime.ToLocal(b.StartsAt),
            CordobaTime.ToLocal(b.EndsAt),
            b.Status,
            b.Source,
            b.PaymentMode,
            b.IsOpenMatch,
            b.Price,
            paid,
            state,
            who,
            b.Source == BookingSource.Manual ? 0 : b.Participants.Count,
            b.TotalSlots,
            b.HoldExpiresAt is { } hold ? CordobaTime.ToLocal(hold) : null);
    }

    private static string WhoOf(Booking b, IReadOnlyDictionary<Guid, UserCard> names)
        => b.Source == BookingSource.Manual
            ? b.CustomerName ?? "Reserva manual"
            : names.GetValueOrDefault(b.OrganizerId)?.Name ?? "Jugador de FillIn";
}

/// <summary>How much of the court is paid, from the club's side.</summary>
internal static class CourtPayments
{
    public static (decimal Paid, CourtPayment State) Of(Booking b)
    {
        if (b.PaymentMode == PaymentMode.Offline)
        {
            return b.PaidAtClubAt is null ? (0m, CourtPayment.AtClub) : (b.Price, CourtPayment.Paid);
        }

        // What came in through Mercado Pago is the club's deposit; without one it is the whole price.
        var deposit = Deposit.Of(b.DepositPercentage, b.Price);
        var organizerPaid = b.Participants.Any(p => p.UserId == b.OrganizerId && p.PaymentStatus == ParticipantPaymentStatus.Paid);
        var paid = b.RemainderPaidAt is not null ? deposit
            // Full and alias: the organizer pays the whole court (in alias the others pay the organizer).
            : b.PaymentMode != PaymentMode.Split ? (organizerPaid ? deposit : 0m)
            : Math.Min(deposit, b.Participants.Where(p => p.PaymentStatus == ParticipantPaymentStatus.Paid)
                .Sum(p => Deposit.Of(b.DepositPercentage, p.Amount)));

        var state = paid < deposit ? (paid > 0 ? CourtPayment.Partial : CourtPayment.Pending)
            : deposit < b.Price ? CourtPayment.DepositPaid
            : CourtPayment.Paid;
        return (paid, state);
    }

    public static string Spanish(CourtPayment state) => state switch
    {
        CourtPayment.Paid => "pagada",
        CourtPayment.DepositPaid => "seña paga, saldo en el club",
        CourtPayment.Partial => "pago parcial",
        CourtPayment.Pending => "pago pendiente",
        _ => "a cobrar en el club",
    };
}

/// <summary>The club's bookings for its calendar feed (ICS), rendered by the Clubs module.</summary>
internal sealed class ClubBookingsFeed(BookingsDbContext db, TimeProvider clock) : IClubBookingsFeed
{
    public async Task<IReadOnlyList<FeedBooking>> GetBookingsAsync(
        IReadOnlyCollection<Guid> courtIds, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
    {
        if (courtIds.Count == 0) return [];

        var bookings = await ClubAgendaService.ActiveBookings(db, clock, courtIds, fromUtc, toUtc)
            .Include(b => b.Participants)
            .ToListAsync(cancellationToken);

        // Player names stay out of the feed: it leaves FillIn. Manual bookings keep what the club typed.
        return bookings.Select(b =>
        {
            if (b.Source == BookingSource.Block)
            {
                return new FeedBooking(b.Id, b.CourtId, b.StartsAt, b.EndsAt, b.BlockReason switch
                {
                    BlockReason.Maintenance => "Mantenimiento",
                    BlockReason.Event => "Evento",
                    _ => "Reserva manual",
                });
            }

            var what = b.Source == BookingSource.Manual
                ? $"Reserva manual{(b.CustomerName is { } name ? $" · {name}" : "")}"
                : b.IsOpenMatch ? "Partido abierto (FillIn)" : "Reserva FillIn";
            return new FeedBooking(b.Id, b.CourtId, b.StartsAt, b.EndsAt, $"{what} · {CourtPayments.Spanish(CourtPayments.Of(b).State)}");
        }).ToList();
    }
}
