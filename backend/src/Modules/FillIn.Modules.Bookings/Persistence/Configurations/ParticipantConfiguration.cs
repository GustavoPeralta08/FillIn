using FillIn.Modules.Bookings.Domain;
using FillIn.Shared.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FillIn.Modules.Bookings.Persistence.Configurations;

internal sealed class ParticipantConfiguration : IEntityTypeConfiguration<Participant>
{
    public void Configure(EntityTypeBuilder<Participant> participant)
    {
        participant.ToTable("participants", t =>
        {
            t.HasCheckConstraint("ck_participants_amount", "amount >= 0");
            t.HasCheckConstraint("ck_participants_payment_status",
                EnumText.CheckIn<ParticipantPaymentStatus>("payment_status"));
        });

        participant.Property(p => p.Amount).IsMoney();
        participant.Property(p => p.PaymentStatus).StoredAsText<ParticipantPaymentStatus>();

        // A player joins a booking only once.
        participant.HasIndex(p => new { p.BookingId, p.UserId })
            .IsUnique()
            .HasDatabaseName(BookingConstraints.OneSlotPerPlayer);
        participant.HasIndex(p => p.UserId);
    }
}
