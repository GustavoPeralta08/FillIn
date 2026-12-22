using FillIn.Modules.Clubs.Contracts;
using FillIn.Modules.Clubs.Domain;
using FillIn.Modules.Clubs.Persistence;
using FillIn.Shared.Persistence;
using FillIn.Shared.Results;
using Microsoft.EntityFrameworkCore;

namespace FillIn.Modules.Clubs.Application;

/// <summary>
/// A court's weekly schedule. Each price slot is one bookable turn (e.g. Saturday 18:00–19:30,
/// $30.000): players book exactly one turn. Outside its turns the court is closed. The whole week
/// is replaced at once so overlaps can be checked together (and PostgreSQL checks them again).
/// </summary>
internal sealed class ScheduleService(ClubsDbContext db, ClubAccess access)
{
    private const decimal MaxPrice = 10_000_000m;
    private const int MinutesPerDay = 24 * 60;

    public async Task<Result<WeeklyScheduleResponse>> GetAsync(Guid clubId, Guid courtId, Guid userId, CancellationToken ct)
    {
        var court = await access.GetManagedCourtAsync(clubId, courtId, userId, ct);
        if (!court.IsSuccess)
        {
            return court.Error;
        }

        var slots = await db.PriceSlots.AsNoTracking().Where(p => p.CourtId == courtId).ToListAsync(ct);
        return ToResponse(courtId, slots);
    }

    public async Task<Result<WeeklyScheduleResponse>> ReplaceAsync(
        Guid clubId, Guid courtId, Guid userId, WeeklyScheduleRequest request, CancellationToken ct)
    {
        var court = await access.GetManagedCourtAsync(clubId, courtId, userId, ct);
        if (!court.IsSuccess)
        {
            return court.Error;
        }

        if (request.Slots is null)
        {
            return ClubErrors.ScheduleRequired;
        }

        var slots = new List<PriceSlot>(request.Slots.Count);
        for (var i = 0; i < request.Slots.Count; i++)
        {
            var input = request.Slots[i];
            var position = i + 1;
            if (input.Weekday is not { } weekday || !Enum.IsDefined(weekday)
                || input.StartTime is not { } start || input.EndTime is not { } end
                || start.Second != 0 || end.Second != 0
                || StartMinute(start) >= EndMinute(end))
            {
                return ClubErrors.InvalidPriceSlot(position);
            }

            if (input.Price is not { } price || price is < 0 or > MaxPrice || decimal.Round(price, 2) != price)
            {
                return ClubErrors.InvalidPrice(position);
            }

            slots.Add(new PriceSlot { CourtId = courtId, Weekday = weekday, StartTime = start, EndTime = end, Price = price });
        }

        var overlap = FindOverlap(slots);
        if (overlap is not null)
        {
            return overlap;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.PriceSlots.Where(p => p.CourtId == courtId).ExecuteDeleteAsync(ct);
        db.PriceSlots.AddRange(slots);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsExclusionViolation(ClubsConstraints.PriceSlotsNoOverlap))
        {
            // Only reachable if another request changed this schedule at the same time.
            return ClubErrors.ScheduleChangedConcurrently;
        }

        await transaction.CommitAsync(ct);
        return ToResponse(courtId, slots);
    }

    private static Error? FindOverlap(List<PriceSlot> slots)
    {
        foreach (var day in slots.GroupBy(s => s.Weekday))
        {
            var ordered = day.OrderBy(s => StartMinute(s.StartTime)).ToList();
            for (var i = 1; i < ordered.Count; i++)
            {
                if (StartMinute(ordered[i].StartTime) < EndMinute(ordered[i - 1].EndTime))
                {
                    return ClubErrors.PriceSlotsOverlap(day.Key, Describe(ordered[i - 1]), Describe(ordered[i]));
                }
            }
        }

        return null;
    }

    private static int StartMinute(TimeOnly time) => time.Hour * 60 + time.Minute;

    /// <summary>00:00 as an end time means midnight, the end of the day.</summary>
    private static int EndMinute(TimeOnly time) => time == TimeOnly.MinValue ? MinutesPerDay : StartMinute(time);

    private static string Describe(PriceSlot slot) => $"{slot.StartTime:HH\\:mm}–{slot.EndTime:HH\\:mm}";

    private static WeeklyScheduleResponse ToResponse(Guid courtId, IEnumerable<PriceSlot> slots) => new(
        courtId,
        slots
            // Monday first, as Argentine calendars show it.
            .OrderBy(s => ((int)s.Weekday + 6) % 7)
            .ThenBy(s => s.StartTime)
            .Select(s => new PriceSlotResponse(s.Id, s.Weekday, s.StartTime, s.EndTime, s.Price))
            .ToList());
}
