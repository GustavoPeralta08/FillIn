using FillIn.Modules.Bookings.Contracts;
using FillIn.Modules.Bookings.Domain;
using FillIn.Modules.Bookings.Persistence;
using FillIn.Shared;
using FillIn.Shared.Contracts;
using FillIn.Shared.Results;
using FillIn.Shared.Time;
using Microsoft.EntityFrameworkCore;

namespace FillIn.Modules.Bookings.Application;

/// <summary>Courts' turns for one day: price slots minus bookings, blocks and past times.</summary>
internal sealed class AvailabilityService(BookingsDbContext db, IClubsCatalog clubs, TimeProvider clock)
{
    public async Task<Result<AvailabilityResponse>> GetDayAsync(Guid courtId, DateOnly? date, CancellationToken ct)
    {
        var court = await clubs.GetCourtAsync(courtId, ct);
        if (court is null || !court.ClubVerified)
        {
            return BookingErrors.CourtNotFound;
        }

        var day = date ?? CordobaTime.Today(clock);
        var slots = await GetSlotsAsync([courtId], day, ct);
        return new AvailabilityResponse(courtId, day, slots.GetValueOrDefault(courtId, []));
    }

    /// <summary>
    /// Player search: free turns on <paramref name="date"/> of every bookable court that matches the filters.
    /// Only turns starting inside [from, to) are returned (to 00:00 or null: until midnight), and courts
    /// without any are left out.
    /// </summary>
    public async Task<Result<CourtSearchResponse>> SearchAsync(
        string? sport, DateOnly? date, TimeOnly? from, TimeOnly? to, Guid? clubId, CancellationToken ct)
    {
        Sport? sportFilter = null;
        if (sport is not null)
        {
            if (!Enum.TryParse<Sport>(sport, ignoreCase: true, out var parsed)) return BookingErrors.InvalidSport;
            sportFilter = parsed;
        }

        var untilMidnight = to is null || to == TimeOnly.MinValue;
        if (from is not null && !untilMidnight && from >= to) return BookingErrors.InvalidTimeWindow;

        var today = CordobaTime.Today(clock);
        var day = date ?? today;
        if (day < today) return BookingErrors.DateInThePast;

        var courts = await clubs.FindBookableCourtsAsync(sportFilter, clubId, ct);
        if (courts.Count == 0) return new CourtSearchResponse(day, []);

        var slotsByCourt = await GetSlotsAsync(courts.Select(c => c.CourtId).ToList(), day, ct);

        var results = new List<CourtSearchResult>();
        foreach (var court in courts)
        {
            var free = slotsByCourt.GetValueOrDefault(court.CourtId, [])
                .Where(s => s.Available)
                .Where(s => from is null || TimeOnly.FromDateTime(s.StartsAt.DateTime) >= from)
                .Where(s => untilMidnight || TimeOnly.FromDateTime(s.StartsAt.DateTime) < to)
                .ToList();
            if (free.Count == 0) continue;

            results.Add(new CourtSearchResult(
                new SearchCourt(court.CourtId, court.CourtName, court.Sport, court.Format, court.Indoor, court.ImageUrls),
                new SearchClub(court.ClubId, court.ClubName, court.ClubArea, court.ClubAddress),
                free));
        }

        return new CourtSearchResponse(day, results);
    }

    /// <summary>Every turn of these courts on <paramref name="day"/>, flagged available or not.</summary>
    private async Task<Dictionary<Guid, IReadOnlyList<AvailabilitySlot>>> GetSlotsAsync(
        IReadOnlyCollection<Guid> courtIds, DateOnly day, CancellationToken ct)
    {
        var turnsByCourt = await clubs.GetTurnsByCourtAsync(courtIds, day.DayOfWeek, ct);
        var periods = turnsByCourt.ToDictionary(
            kv => kv.Key,
            kv => kv.Value.Select(t => TurnPeriod.Of(day, t)).ToList());
        if (periods.Count == 0) return [];

        var all = periods.Values.SelectMany(p => p).ToList();
        var from = all.Min(t => t.StartUtc);
        var to = all.Max(t => t.EndUtc);
        var now = clock.GetUtcNow().UtcDateTime;
        var ids = periods.Keys.ToList();

        var bookings = (await db.Bookings.AsNoTracking()
                .Where(b => ids.Contains(b.CourtId) && b.StartsAt < to && b.EndsAt > from)
                .Where(b => b.Status == BookingStatus.Confirmed
                            || (b.Status == BookingStatus.Held && b.HoldExpiresAt > now))
                .Select(b => new { b.CourtId, b.StartsAt, b.EndsAt })
                .ToListAsync(ct))
            .ToLookup(b => b.CourtId);

        return periods.ToDictionary(
            kv => kv.Key,
            kv =>
            {
                var courtBookings = bookings[kv.Key];
                return (IReadOnlyList<AvailabilitySlot>)kv.Value.Select(t => new AvailabilitySlot(
                        CordobaTime.ToLocal(t.StartUtc),
                        CordobaTime.ToLocal(t.EndUtc),
                        t.Price,
                        Available: t.StartUtc > now
                                   // Blocks are bookings too, so they are in this list.
                                   && !courtBookings.Any(b => b.StartsAt < t.EndUtc && b.EndsAt > t.StartUtc)))
                    .ToList();
            });
    }
}

/// <summary>A turn placed on a concrete date, in UTC. A turn ending at 00:00 ends at midnight.</summary>
internal sealed record TurnPeriod(DateTime StartUtc, DateTime EndUtc, decimal Price)
{
    public static TurnPeriod Of(DateOnly date, CourtTurn turn)
    {
        var endDate = turn.End == TimeOnly.MinValue ? date.AddDays(1) : date;
        return new TurnPeriod(CordobaTime.ToUtc(date, turn.Start), CordobaTime.ToUtc(endDate, turn.End), turn.Price);
    }
}
