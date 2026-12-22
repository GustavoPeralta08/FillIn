using FillIn.Shared.Security;

namespace FillIn.Modules.Identity.Options;

/// <summary>"Auth:TwoFactor": TOTP (authenticator app) at login.</summary>
public sealed class TwoFactorOptions
{
    public const string Section = "Auth:TwoFactor";

    /// <summary>Roles that must have 2FA: without it they can't finish logging in. Players may opt in.</summary>
    public string[] RequiredRoles { get; set; } = [RoleNames.ClubAdmin, RoleNames.PlatformAdmin];

    /// <summary>Name shown in the authenticator app.</summary>
    public string Issuer { get; set; } = "FillIn";

    /// <summary>How long the password step stays valid while the user types the code (or sets 2FA up).</summary>
    public TimeSpan ChallengeLifetime { get; set; } = TimeSpan.FromMinutes(10);

    public int RecoveryCodeCount { get; set; } = 10;
}
