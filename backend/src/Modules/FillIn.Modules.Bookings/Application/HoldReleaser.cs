using FillIn.Modules.Bookings.Domain;
using FillIn.Modules.Bookings.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FillIn.Modules.Bookings.Application;

/// <summary>
/// Frees courts nobody paid for: a held booking past its time is cancelled and the court is free again.
/// An open match is never released for not filling (it runs at its time), and a joiner is never released
/// for not paying: joining needs no payment. One idempotent UPDATE, safe to run from several servers.
/// </summary>
internal sealed class HoldReleaser(BookingsDbContext db, TimeProvider clock)
{
    /// <param name="courtId">Only this court, or every court when null.</param>
    /// <returns>How many bookings were released.</returns>
    public Task<int> ReleaseExpiredAsync(Guid? courtId, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return db.Bookings
            .Where(b => b.Status == BookingStatus.Held && b.HoldExpiresAt <= now)
            .Where(b => courtId == null || b.CourtId == courtId)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.Status, BookingStatus.Cancelled), ct);
    }
}
