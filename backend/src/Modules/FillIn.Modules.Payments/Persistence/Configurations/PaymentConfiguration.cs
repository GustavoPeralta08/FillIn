using FillIn.Modules.Payments.Domain;
using FillIn.Shared.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FillIn.Modules.Payments.Persistence.Configurations;

internal sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> payment)
    {
        payment.ToTable("payments", t =>
        {
            t.HasCheckConstraint("ck_payments_single_target", "num_nonnulls(booking_id, participant_id) = 1");
            t.HasCheckConstraint("ck_payments_amount", "amount > 0");
            t.HasCheckConstraint("ck_payments_platform_fee", "platform_fee >= 0 AND platform_fee <= amount");
            t.HasCheckConstraint("ck_payments_status", EnumText.CheckIn<PaymentStatus>("status"));
        });

        payment.Property(p => p.Amount).IsMoney();
        payment.Property(p => p.PlatformFee).IsMoney();
        payment.Property(p => p.MpPreferenceId).HasMaxLength(64);
        payment.Property(p => p.MpPaymentId).HasMaxLength(64);
        payment.Property(p => p.Status).StoredAsText<PaymentStatus>();
        payment.Property(p => p.CreatedAt).HasDefaultValueSql("now()");
        payment.Property(p => p.Version).IsRowVersion();

        // One row per Mercado Pago payment.
        payment.HasIndex(p => p.MpPaymentId).IsUnique();
        payment.HasIndex(p => p.BookingId);
        payment.HasIndex(p => p.ParticipantId);
        payment.HasIndex(p => p.PayerUserId);
    }
}
