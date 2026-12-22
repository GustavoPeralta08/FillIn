using FillIn.Modules.Clubs.Domain;
using FillIn.Shared.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FillIn.Modules.Clubs.Persistence.Configurations;

internal sealed class ClubConfiguration : IEntityTypeConfiguration<Club>
{
    public void Configure(EntityTypeBuilder<Club> club)
    {
        club.ToTable("clubs", t =>
        {
            t.HasCheckConstraint("ck_clubs_status", EnumText.CheckIn<ClubStatus>("status"));
            t.HasCheckConstraint("ck_clubs_deposit_percentage", "deposit_percentage BETWEEN 0 AND 100");
            t.HasCheckConstraint("ck_clubs_cancellation_notice_hours", "cancellation_notice_hours >= 0");
        });

        club.Property(c => c.Name).HasMaxLength(120);
        club.Property(c => c.Address).HasMaxLength(200);
        club.Property(c => c.Area).HasMaxLength(80);
        club.Property(c => c.Status).StoredAsText<ClubStatus>();
        club.Property(c => c.DepositPercentage).HasPrecision(5, 2);
        club.Property(c => c.RequiresOnlinePayment).HasDefaultValue(true);

        // Restrict: courts are referenced by bookings (another module), so they are never hard-deleted.
        club.HasMany(c => c.Courts).WithOne(c => c.Club).HasForeignKey(c => c.ClubId)
            .OnDelete(DeleteBehavior.Restrict);
        club.HasMany(c => c.ExternalCalendars).WithOne(e => e.Club).HasForeignKey(e => e.ClubId)
            .OnDelete(DeleteBehavior.Cascade);

        club.Property(c => c.CalendarFeedTokenHash).HasMaxLength(64);
        club.Property(c => c.CreatedAt).HasDefaultValueSql("now()");

        club.HasIndex(c => c.OwnerUserId);
        club.HasIndex(c => c.Area);
        club.HasIndex(c => c.CalendarFeedTokenHash).IsUnique();
    }
}
