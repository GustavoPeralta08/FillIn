using FillIn.Modules.Clubs.Domain;
using Microsoft.EntityFrameworkCore;

namespace FillIn.Modules.Clubs.Persistence;

public class ClubsDbContext(DbContextOptions<ClubsDbContext> options) : DbContext(options)
{
    public const string Schema = "clubs";

    public DbSet<Club> Clubs => Set<Club>();
    public DbSet<Court> Courts => Set<Court>();
    public DbSet<CourtImage> CourtImages => Set<CourtImage>();
    public DbSet<PriceSlot> PriceSlots => Set<PriceSlot>();
    public DbSet<ExternalCalendar> ExternalCalendars => Set<ExternalCalendar>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        // GiST over scalar columns (court_id, weekday) next to ranges, for the exclusion constraints.
        modelBuilder.HasPostgresExtension("btree_gist");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ClubsDbContext).Assembly);
    }
}
