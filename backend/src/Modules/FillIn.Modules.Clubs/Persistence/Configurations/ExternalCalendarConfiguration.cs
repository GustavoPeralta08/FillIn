using FillIn.Modules.Clubs.Domain;
using FillIn.Shared.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FillIn.Modules.Clubs.Persistence.Configurations;

internal sealed class ExternalCalendarConfiguration : IEntityTypeConfiguration<ExternalCalendar>
{
    public void Configure(EntityTypeBuilder<ExternalCalendar> calendar)
    {
        calendar.ToTable("external_calendars", t =>
            t.HasCheckConstraint("ck_external_calendars_type", EnumText.CheckIn<ExternalCalendarType>("type")));

        calendar.Property(e => e.Type).StoredAsText<ExternalCalendarType>();
        calendar.Property(e => e.Connection).HasMaxLength(2048);
    }
}
