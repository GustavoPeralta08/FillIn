namespace FillIn.Modules.Identity.Options;

public sealed class AuthThrottlingOptions
{
    public const string Section = "AuthThrottling";

    /// <summary>Failed password attempts before the account is locked (per account).</summary>
    public int MaxFailedLoginAttempts { get; set; } = 5;

    public TimeSpan LockoutDuration { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Requests per minute to the /api/auth endpoints, per client IP.</summary>
    public int RequestsPerMinutePerIp { get; set; } = 10;

    /// <summary>
    /// Requests per minute to refresh/logout, per client IP. Looser: every open tab refreshes silently, and many players
    /// can share one IP (a club's Wi-Fi). A refresh token is long and single-use, so it can't be guessed anyway.
    /// </summary>
    public int SessionRequestsPerMinutePerIp { get; set; } = 120;
}
