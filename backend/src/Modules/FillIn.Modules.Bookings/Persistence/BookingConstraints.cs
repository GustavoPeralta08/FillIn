namespace FillIn.Modules.Bookings.Persistence;

/// <summary>
/// CRITICAL RULE: a court can never have two bookings with overlapping times.
/// Enforced by PostgreSQL itself, so it holds even under concurrent requests:
/// any booking that is not cancelled (held or confirmed) blocks its [starts_at, ends_at) range.
/// Back-to-back bookings (one ends 20:00, next starts 20:00) are allowed because the range is half-open.
/// A violation raises SQLSTATE 23P01 (exclusion_violation) with this constraint name.
/// </summary>
public static class BookingConstraints
{
    public const string NoOverlapName = "ex_bookings_court_no_overlap";

    /// <summary>Unique index: a player takes at most one slot in a booking.</summary>
    public const string OneSlotPerPlayer = "ux_participants_booking_id_user_id";

    internal const string CreateNoOverlapSql = $"""
        ALTER TABLE bookings.bookings
            ADD CONSTRAINT {NoOverlapName}
            EXCLUDE USING gist (court_id WITH =, period WITH &&)
            WHERE (status <> 'cancelled');
        """;

    internal const string DropNoOverlapSql =
        $"ALTER TABLE bookings.bookings DROP CONSTRAINT IF EXISTS {NoOverlapName};";
}
