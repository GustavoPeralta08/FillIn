using FillIn.Shared;
using FillIn.Modules.Clubs.Domain;
using FillIn.Shared.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FillIn.Modules.Clubs.Persistence.Configurations;

internal sealed class CourtConfiguration : IEntityTypeConfiguration<Court>
{
    public void Configure(EntityTypeBuilder<Court> court)
    {
        court.ToTable("courts", t =>
        {
            t.HasCheckConstraint("ck_courts_sport", EnumText.CheckIn<Sport>("sport"));
            // Padel courts have no format; football courts must have one.
            t.HasCheckConstraint("ck_courts_format_matches_sport",
                $"(sport = 'padel' AND format IS NULL) OR " +
                $"(sport = 'football' AND format IS NOT NULL AND {EnumText.CheckIn<FootballFormat>("format")})");
        });

        court.Property(c => c.Name).HasMaxLength(60);
        court.Property(c => c.Sport).StoredAsText<Sport>();
        court.Property(c => c.Format).StoredAsText<FootballFormat>();

        court.HasMany(c => c.PriceSlots).WithOne(p => p.Court).HasForeignKey(p => p.CourtId)
            .OnDelete(DeleteBehavior.Cascade);
        court.HasMany(c => c.Images).WithOne(i => i.Court).HasForeignKey(i => i.CourtId)
            .OnDelete(DeleteBehavior.Cascade);
        court.HasIndex(c => new { c.ClubId, c.Name })
            .IsUnique()
            .HasDatabaseName(ClubsConstraints.UniqueActiveCourtName)
            .HasFilter("archived_at IS NULL");
    }
}
