namespace FillIn.Modules.Identity.Options;

public sealed class JwtOptions
{
    public const string Section = "Jwt";

    public string Issuer { get; set; } = "fillin-api";
    public string Audience { get; set; } = "fillin-app";

    /// <summary>HMAC-SHA256 key, at least 32 bytes. Secret: user-secrets in dev, env var / vault in prod.</summary>
    public string SigningKey { get; set; } = string.Empty;

    public TimeSpan AccessTokenLifetime { get; set; } = TimeSpan.FromMinutes(15);
    public TimeSpan RefreshTokenLifetime { get; set; } = TimeSpan.FromDays(30);
}
