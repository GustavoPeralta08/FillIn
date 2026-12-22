using FillIn.Modules.Identity.Domain;
using FillIn.Shared;
using FillIn.Shared.Persistence;
using FillIn.Shared.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace FillIn.Modules.Identity.Persistence;

public class IdentityModuleDbContext(DbContextOptions<IdentityModuleDbContext> options)
    : IdentityDbContext<User, Role, Guid>(options)
{
    public const string Schema = "identity";

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<OtpCode> OtpCodes => Set<OtpCode>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        // Identity's own mapping first, then our overrides on top of it.
        base.OnModelCreating(builder);
        builder.HasDefaultSchema(Schema);

        builder.Entity<User>(user =>
        {
            user.ToTable("users", t =>
            {
                t.HasCheckConstraint("ck_users_email_or_phone", "num_nonnulls(email, phone) >= 1");
                t.HasCheckConstraint("ck_users_padel_category",
                    $"padel_category IS NULL OR {EnumText.CheckIn<PadelCategory>("padel_category")}");
            });

            user.Property(u => u.Name).HasMaxLength(120).IsRequired();
            user.Property(u => u.PhoneNumber).HasColumnName("phone").HasMaxLength(16); // E.164
            user.Property(u => u.EmailConfirmed).HasColumnName("email_verified");
            user.Property(u => u.PhoneNumberConfirmed).HasColumnName("phone_verified");
            user.Property(u => u.PadelCategory).StoredAsText<PadelCategory>();
            user.Property(u => u.PaymentAlias).HasMaxLength(22);
            user.Property(u => u.AvatarKey).HasMaxLength(200);
            user.Property(u => u.CreatedAt).HasDefaultValueSql("now()");

            // Identity creates these indexes as non-unique; FillIn needs one account per email/phone.
            user.HasIndex(u => u.NormalizedEmail).IsUnique().HasDatabaseName("ux_users_normalized_email");
            user.HasIndex(u => u.NormalizedUserName).HasDatabaseName("ux_users_normalized_user_name");
            user.HasIndex(u => u.PhoneNumber).IsUnique().HasDatabaseName("ux_users_phone");
        });

        builder.Entity<Role>(role =>
        {
            role.ToTable("roles");
            role.HasIndex(r => r.NormalizedName).HasDatabaseName("ux_roles_normalized_name");
            // Reference data, not sample data: registration assigns "player", so the roles must exist.
            role.HasData(RoleSeed);
        });

        builder.Entity<IdentityUserRole<Guid>>().ToTable("user_roles");
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins"); // Google / Apple accounts go here.
        builder.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens");
        builder.Entity<IdentityRoleClaim<Guid>>().ToTable("role_claims");

        builder.ApplyConfigurationsFromAssembly(typeof(IdentityModuleDbContext).Assembly);
    }

    // Fixed ids and stamps so the migration is deterministic.
    private static readonly Role[] RoleSeed =
    [
        NewRole("0193c000-0000-7000-8000-000000000001", RoleNames.Player),
        NewRole("0193c000-0000-7000-8000-000000000002", RoleNames.ClubAdmin),
        NewRole("0193c000-0000-7000-8000-000000000003", RoleNames.Coach),
        NewRole("0193c000-0000-7000-8000-000000000004", RoleNames.PlatformAdmin),
    ];

    private static Role NewRole(string id, string name) => new()
    {
        Id = Guid.Parse(id),
        Name = name,
        NormalizedName = name.ToUpperInvariant(),
        ConcurrencyStamp = id,
    };
}
