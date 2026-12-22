using FillIn.Modules.Bookings.Contracts;
using FillIn.Modules.Bookings.Domain;
using FillIn.Modules.Bookings.Persistence;
using FillIn.Shared.Contracts;
using FillIn.Shared.Results;
using FillIn.Shared.Time;
using Microsoft.EntityFrameworkCore;

namespace FillIn.Modules.Bookings.Application;

/// <summary>The player's history: bookings and open matches they're in, upcoming or past.</summary>
internal sealed class MyBookingsService(BookingsDbContext db, IClubsCatalog clubs, TimeProvider clock)
{
    public const int MaxItems = 50;

    /// <remarks>
    /// Upcoming: not over yet and not cancelled (a hold still waiting for payment included), soonest first.
    /// Past: already played, most recent first. Cancelled ones (expired holds, released matches) are left out.
    /// </remarks>
    public async Task<Result<IReadOnlyList<MyBookingItem>>> ListAsync(Guid userId, BookingsWhen when, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var query = db.Participants.AsNoTracking()
            .Where(p => p.UserId == userId && p.Booking!.Status != BookingStatus.Cancelled)
            .Select(p => new { Participant = p, p.Booking });

        query = when == BookingsWhen.Upcoming
            ? query.Where(x => x.Booking!.EndsAt > now
                               && (x.Booking.Status == BookingStatus.Confirmed || x.Booking.HoldExpiresAt > now))
                .OrderBy(x => x.Booking!.StartsAt).ThenBy(x => x.Booking!.Id)
            : query.Where(x => x.Booking!.EndsAt <= now && x.Booking.Status == BookingStatus.Confirmed)
                .OrderByDescending(x => x.Booking!.StartsAt).ThenBy(x => x.Booking!.Id);

        var rows = await query.Take(MaxItems).ToListAsync(ct);
        var courts = (await clubs.GetCourtSummariesAsync(rows.Select(r => r.Booking!.CourtId).Distinct().ToList(), ct))
            .ToDictionary(c => c.CourtId);

        var items = new List<MyBookingItem>(rows.Count);
        foreach (var row in rows)
        {
            var b = row.Booking!;
            if (!courts.TryGetValue(b.CourtId, out var court)) continue;
            items.Add(new MyBookingItem(
                b.Id,
                new SearchCourt(court.CourtId, court.CourtName, court.Sport, court.Format, court.Indoor, court.ImageUrls),
                new SearchClub(court.ClubId, court.ClubName, court.ClubArea, court.ClubAddress),
                CordobaTime.ToLocal(b.StartsAt),
                CordobaTime.ToLocal(b.EndsAt),
                b.Status,
                b.PaymentMode,
                b.IsOpenMatch,
                b.OrganizerId == userId,
                b.Category,
                b.Price,
                b.TotalSlots,
                b.PaymentMode == PaymentMode.Offline ? 0m : row.Participant.Amount,
                row.Participant.PaymentStatus,
                b.HoldExpiresAt is { } hold && b.Status == BookingStatus.Held ? CordobaTime.ToLocal(hold) : null));
        }

        return items;
    }
}
