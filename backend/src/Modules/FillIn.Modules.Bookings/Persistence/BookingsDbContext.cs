using FillIn.Modules.Bookings.Domain;
using Microsoft.EntityFrameworkCore;

namespace FillIn.Modules.Bookings.Persistence;

public class BookingsDbContext(DbContextOptions<BookingsDbContext> options) : DbContext(options)
{
    public const string Schema = "bookings";

    public DbSet<Booking> Bookings => Set<Booking>();
    public DbSet<Participant> Participants => Set<Participant>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        // Lets GiST index scalar columns (court_id uuid) next to the range, for the exclusion constraint.
        modelBuilder.HasPostgresExtension("btree_gist");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BookingsDbContext).Assembly);
    }
}
