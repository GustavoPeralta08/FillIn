using FillIn.Modules.Bookings.Domain;
using Microsoft.EntityFrameworkCore;

namespace FillIn.Modules.Bookings.Persistence;

internal static class BookingLocks
{
    /// <summary>
    /// Reads a booking and locks its row until the current transaction ends, so changes to the
    /// same booking (joins, leaves, payments, hold release) run one after the other.
    /// Must be called inside a transaction.
    /// </summary>
    public static async Task<Booking?> LockBookingAsync(this BookingsDbContext db, Guid bookingId, CancellationToken ct)
    {
        var rows = await db.Bookings
            .FromSql($"SELECT *, xmin FROM bookings.bookings WHERE id = {bookingId} FOR UPDATE")
            .ToListAsync(ct);
        return rows.SingleOrDefault();
    }
}
