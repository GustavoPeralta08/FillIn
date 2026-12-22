using FillIn.Modules.Bookings.Domain;
using FillIn.Shared;
using FillIn.Shared.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FillIn.Modules.Bookings.Persistence.Configurations;

internal sealed class BookingConfiguration : IEntityTypeConfiguration<Booking>
{
    public void Configure(EntityTypeBuilder<Booking> booking)
    {
        booking.ToTable("bookings", t =>
        {
            t.HasCheckConstraint("ck_bookings_period", "ends_at > starts_at");
            t.HasCheckConstraint("ck_bookings_status", EnumText.CheckIn<BookingStatus>("status"));
            t.HasCheckConstraint("ck_bookings_payment_mode", EnumText.CheckIn<PaymentMode>("payment_mode"));
            t.HasCheckConstraint("ck_bookings_source", EnumText.CheckIn<BookingSource>("source"));
            t.HasCheckConstraint("ck_bookings_price", "price >= 0");
            t.HasCheckConstraint("ck_bookings_customer_name", "source = 'manual' OR customer_name IS NULL");
            t.HasCheckConstraint("ck_bookings_slots", "total_slots > 0 AND free_slots BETWEEN 0 AND total_slots");
            t.HasCheckConstraint("ck_bookings_hold_expiry", "status <> 'held' OR hold_expires_at IS NOT NULL");
            t.HasCheckConstraint("ck_bookings_block_reason",
                $"(source = 'block') = (block_reason IS NOT NULL) AND (block_reason IS NULL OR {EnumText.CheckIn<BlockReason>("block_reason")})");
            t.HasCheckConstraint("ck_bookings_deposit", "deposit_percentage > 0 AND deposit_percentage <= 100");
            t.HasCheckConstraint("ck_bookings_cancellation_notice", "cancellation_notice_hours >= 0");
            t.HasCheckConstraint("ck_bookings_category",
                $"category IS NULL OR (is_open_match AND {EnumText.CheckIn<PadelCategory>("category")})");
        });

        booking.Property(b => b.Period)
            .HasColumnType("tstzrange")
            .HasComputedColumnSql("tstzrange(starts_at, ends_at, '[)')", stored: true);

        booking.Property(b => b.Status).StoredAsText<BookingStatus>();
        booking.Property(b => b.PaymentMode).StoredAsText<PaymentMode>();
        booking.Property(b => b.Source).StoredAsText<BookingSource>();
        booking.Property(b => b.Price).IsMoney();
        booking.Property(b => b.CustomerName).HasMaxLength(120);
        booking.Property(b => b.Category).StoredAsText<PadelCategory>();
        booking.Property(b => b.BlockReason).StoredAsText<BlockReason>();
        booking.Property(b => b.CreatedAt).HasDefaultValueSql("now()");
        booking.Property(b => b.Version).IsRowVersion();
        booking.Property(b => b.InviteCode).HasMaxLength(32);
        booking.Property(b => b.DepositPercentage).HasPrecision(5, 2).HasDefaultValue(100m);

        booking.HasMany(b => b.Participants).WithOne(p => p.Booking).HasForeignKey(p => p.BookingId)
            .OnDelete(DeleteBehavior.Cascade);

        // The no-overlap rule is an EXCLUSION constraint, which EF Core can't model.
        // It is created with raw SQL in the InitialCreate migration (see BookingConstraints).

        booking.HasIndex(b => b.OrganizerId);
        booking.HasIndex(b => b.InviteCode).IsUnique().HasFilter("invite_code IS NOT NULL");
        booking.HasIndex(b => b.StartsAt)
            .HasDatabaseName("ix_bookings_open_matches")
            .HasFilter("is_open_match AND free_slots > 0 AND status <> 'cancelled'");
        booking.HasIndex(b => b.HoldExpiresAt)
            .HasDatabaseName("ix_bookings_held_expiry")
            .HasFilter("status = 'held'");
    }
}
