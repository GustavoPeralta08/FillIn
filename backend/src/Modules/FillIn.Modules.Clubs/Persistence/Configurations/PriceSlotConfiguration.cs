using FillIn.Modules.Clubs.Domain;
using FillIn.Shared.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FillIn.Modules.Clubs.Persistence.Configurations;

internal sealed class PriceSlotConfiguration : IEntityTypeConfiguration<PriceSlot>
{
    public void Configure(EntityTypeBuilder<PriceSlot> slot)
    {
        slot.ToTable("price_slots", t =>
        {
            t.HasCheckConstraint("ck_price_slots_weekday", "weekday BETWEEN 0 AND 6");
            t.HasCheckConstraint("ck_price_slots_time_window", "start_time < end_time OR end_time = '00:00'");
            t.HasCheckConstraint("ck_price_slots_price", "price >= 0");
        });

        // System.DayOfWeek: 0 = Sunday ... 6 = Saturday.
        slot.Property(p => p.Weekday).HasConversion<short>();
        slot.Property(p => p.Price).IsMoney();

        // No two slots of the same court and weekday overlap: EXCLUSION constraint, see ClubsConstraints.
        slot.HasIndex(p => new { p.CourtId, p.Weekday });
    }
}
