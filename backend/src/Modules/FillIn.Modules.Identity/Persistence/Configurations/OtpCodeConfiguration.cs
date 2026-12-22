using FillIn.Modules.Identity.Domain;
using FillIn.Shared.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FillIn.Modules.Identity.Persistence.Configurations;

internal sealed class OtpCodeConfiguration : IEntityTypeConfiguration<OtpCode>
{
    public void Configure(EntityTypeBuilder<OtpCode> otp)
    {
        otp.ToTable("otp_codes", t =>
        {
            t.HasCheckConstraint("ck_otp_codes_channel", EnumText.CheckIn<OtpChannel>("channel"));
            t.HasCheckConstraint("ck_otp_codes_attempts", "attempts >= 0");
            t.HasCheckConstraint("ck_otp_codes_expiry", "expires_at > created_at");
        });

        otp.Property(o => o.Channel).StoredAsText<OtpChannel>();
        otp.Property(o => o.CodeHash).HasMaxLength(64);

        otp.HasOne<User>().WithMany().HasForeignKey(o => o.UserId).OnDelete(DeleteBehavior.Cascade);

        otp.HasIndex(o => new { o.UserId, o.Channel, o.CreatedAt });
    }
}
