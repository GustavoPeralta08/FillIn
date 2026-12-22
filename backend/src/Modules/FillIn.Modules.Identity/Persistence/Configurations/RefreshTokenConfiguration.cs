using FillIn.Modules.Identity.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FillIn.Modules.Identity.Persistence.Configurations;

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> token)
    {
        token.ToTable("refresh_tokens", t => t.HasCheckConstraint("ck_refresh_tokens_expiry", "expires_at > created_at"));

        token.Property(t => t.TokenHash).HasMaxLength(64);
        token.Property(t => t.Version).IsRowVersion();
        // Sessions that existed before this column were full sessions.
        token.Property(t => t.IncludesTwoFactorRoles).HasDefaultValue(true);

        token.HasOne<User>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);

        token.HasIndex(t => t.TokenHash).IsUnique();
        token.HasIndex(t => t.UserId);
    }
}
