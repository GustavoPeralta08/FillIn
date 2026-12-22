using System.Text;
using FillIn.Modules.Identity.Application;
using FillIn.Modules.Identity.Domain;
using FillIn.Modules.Identity.Endpoints;
using FillIn.Modules.Identity.Options;
using FillIn.Modules.Identity.Persistence;
using FillIn.Shared.Contracts;
using FillIn.Shared.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace FillIn.Modules.Identity;

public static class IdentityModule
{
    public static IServiceCollection AddIdentityModule(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<IdentityModuleDbContext>(options =>
            options.UseModuleDatabase(connectionString, IdentityModuleDbContext.Schema));

        services.AddOptions<JwtOptions>()
            .BindConfiguration(JwtOptions.Section)
            .Validate(o => Encoding.UTF8.GetByteCount(o.SigningKey) >= 32, "Jwt:SigningKey must be at least 32 bytes.")
            .ValidateOnStart();
        services.AddOptions<OtpOptions>().BindConfiguration(OtpOptions.Section);
        services.AddOptions<VerificationOptions>().BindConfiguration(VerificationOptions.Section).ValidateOnStart();
        services.AddSingleton<Microsoft.Extensions.Options.IValidateOptions<VerificationOptions>, VerificationOptionsValidator>();
        services.AddOptions<PasswordResetOptions>().BindConfiguration(PasswordResetOptions.Section)
            .PostConfigure(reset =>
            {
                reset.LinkBase = PasswordResetOptions.Normalize(reset.LinkBase);
                reset.ClubLinkBase = PasswordResetOptions.Normalize(reset.ClubLinkBase);
            })
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<PasswordResetOptions>, PasswordResetOptionsValidator>();
        services.AddOptions<DataProtectionTokenProviderOptions>()
            .Configure<IOptions<PasswordResetOptions>>((token, reset) => token.TokenLifespan = reset.Value.TokenLifetime);
        services.AddOptions<AuthThrottlingOptions>().BindConfiguration(AuthThrottlingOptions.Section);
        services.AddOptions<RefreshCookieOptions>().BindConfiguration(RefreshCookieOptions.Section)
            .Validate(o => Enum.TryParse<Microsoft.AspNetCore.Http.SameSiteMode>(o.SameSite, true, out _), "Auth:RefreshCookie:SameSite must be Strict, Lax or None.")
            .ValidateOnStart();
        services.AddOptions<TwoFactorOptions>().BindConfiguration(TwoFactorOptions.Section);

        services
            .AddIdentityCore<User>(options =>
            {
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                // Email is optional (phone-only accounts); uniqueness is enforced by the database.
                options.User.RequireUniqueEmail = false;
                options.Lockout.AllowedForNewUsers = true;
                // Changing email/phone: Identity's short numeric codes (TOTP), sent to the new address.
                options.Tokens.ChangeEmailTokenProvider = TokenOptions.DefaultEmailProvider;
                options.Tokens.ChangePhoneNumberTokenProvider = TokenOptions.DefaultPhoneProvider;
            })
            .AddTokenProvider<DataProtectorTokenProvider<User>>(TokenOptions.DefaultProvider)
            .AddTokenProvider<EmailTokenProvider<User>>(TokenOptions.DefaultEmailProvider)
            .AddTokenProvider<PhoneNumberTokenProvider<User>>(TokenOptions.DefaultPhoneProvider)
            .AddTokenProvider<AuthenticatorTokenProvider<User>>(TokenOptions.DefaultAuthenticatorProvider)
            .AddRoles<Role>()
            .AddEntityFrameworkStores<IdentityModuleDbContext>()
            .AddSignInManager()
            .AddErrorDescriber<SpanishIdentityErrorDescriber>();

        services.AddOptions<IdentityOptions>()
            .Configure<IOptions<AuthThrottlingOptions>>((identity, throttling) =>
            {
                identity.Lockout.MaxFailedAccessAttempts = throttling.Value.MaxFailedLoginAttempts;
                identity.Lockout.DefaultLockoutTimeSpan = throttling.Value.LockoutDuration;
            });

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((bearer, jwtOptions) =>
            {
                var jwt = jwtOptions.Value;
                bearer.MapInboundClaims = false;
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = jwt.Issuer,
                    ValidAudience = jwt.Audience,
                    IssuerSigningKey = TokenService.SigningKey(jwt),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    NameClaimType = TokenService.NameClaim,
                    RoleClaimType = TokenService.RoleClaim,
                    ClockSkew = TimeSpan.FromSeconds(30),
                };
            });
        services.AddAuthorization();
        services.AddRateLimiter(AuthRateLimiting.Configure);

        services.AddSingleton<RefreshCookie>();
        services.AddScoped<TwoFactorService>();
        services.AddScoped<TokenService>();
        services.AddScoped<AuthService>();
        services.AddScoped<OtpService>();
        services.AddScoped<PasswordResetService>();
        services.AddScoped<ProfileService>();
        services.AddScoped<AvatarService>();
        services.AddScoped<FillIn.Shared.Development.IDevelopmentSeedStep, Development.IdentitySeedStep>();
        services.AddOptions<AvatarOptions>().BindConfiguration(AvatarOptions.Section);
        services.AddScoped<IUserRoleAssigner, UserRoleAssigner>();
        services.AddScoped<IUserDirectory, UserDirectory>();
        services.AddScoped<IUserContacts, UserDirectory>();

        // FillIn admins: granted from configuration at startup (and a seeded account in Development).
        services.AddOptions<AdminBootstrapOptions>().BindConfiguration(AdminBootstrapOptions.Section);
        services.AddHostedService<AdminBootstrapper>();

        return services;
    }

    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapAuthEndpoints();
        app.MapProfileEndpoints();
        return app;
    }
}
