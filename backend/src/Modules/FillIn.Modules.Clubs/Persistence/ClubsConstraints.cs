namespace FillIn.Modules.Clubs.Persistence;

/// <summary>
/// Rules enforced by PostgreSQL that EF Core can't model (EXCLUSION constraints, btree_gist).
/// They are added with raw SQL in the Clubs InitialCreate migration. A violation raises
/// SQLSTATE 23P01 (exclusion_violation) with the constraint name.
/// </summary>
public static class ClubsConstraints
{
    public const string UniqueActiveCourtName = "ux_courts_club_id_name_active";
    public const string PriceSlotsNoOverlap = "ex_price_slots_no_overlap";
    /// <summary>Legacy: blocks moved to Bookings. Kept only so the InitialCreate migration still reads the same.</summary>
    public const string BlocksNoOverlap = "ex_blocks_no_overlap";

    /// <summary>Minutes since midnight; end_time 00:00 means midnight (1440).</summary>
    internal const string CreatePriceSlotsNoOverlapSql = $"""
        ALTER TABLE clubs.price_slots
            ADD CONSTRAINT {PriceSlotsNoOverlap}
            EXCLUDE USING gist (
                court_id WITH =,
                weekday WITH =,
                int4range(
                    (extract(epoch FROM start_time) / 60)::int,
                    CASE WHEN end_time = '00:00' THEN 1440 ELSE (extract(epoch FROM end_time) / 60)::int END,
                    '[)') WITH &&
            );
        """;

    internal const string CreateBlocksNoOverlapSql = $"""
        ALTER TABLE clubs.blocks
            ADD CONSTRAINT {BlocksNoOverlap}
            EXCLUDE USING gist (court_id WITH =, period WITH &&);
        """;

    internal const string DropSql = $"""
        ALTER TABLE clubs.price_slots DROP CONSTRAINT IF EXISTS {PriceSlotsNoOverlap};
        ALTER TABLE clubs.blocks DROP CONSTRAINT IF EXISTS {BlocksNoOverlap};
        """;
}
