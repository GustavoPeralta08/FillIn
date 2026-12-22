using FillIn.Modules.Payments.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FillIn.Modules.Payments.Persistence.Configurations;

internal sealed class MercadoPagoConnectionConfiguration : IEntityTypeConfiguration<MercadoPagoConnection>
{
    public void Configure(EntityTypeBuilder<MercadoPagoConnection> connection)
    {
        connection.ToTable("mercado_pago_connections");
        connection.HasKey(c => c.ClubId);
        connection.Property(c => c.ClubId).ValueGeneratedNever();
        connection.Property(c => c.EncryptedAccessToken).HasMaxLength(2048);
        connection.Property(c => c.EncryptedRefreshToken).HasMaxLength(2048);
        connection.Property(c => c.PublicKey).HasMaxLength(128);

        // Not unique: one Mercado Pago account may run several clubs.
        connection.HasIndex(c => c.MpUserId);
    }
}
