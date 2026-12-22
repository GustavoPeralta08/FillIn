namespace FillIn.Modules.Identity.Options;

/// <summary>"Auth:RefreshCookie": the httpOnly cookie that carries the refresh token for the web apps.</summary>
public sealed class RefreshCookieOptions
{
    public const string Section = "Auth:RefreshCookie";

    public string Name { get; set; } = "fillin_rt";

    /// <summary>Only the auth endpoints ever need it, so the browser sends it nowhere else.</summary>
    public string Path { get; set; } = "/api/auth";

    /// <summary>
    /// Strict (default) when the web app and the API share a site (app.fillin.com + api.fillin.com).
    /// None only if they are on different sites; then CORS must list the web origin.
    /// </summary>
    public string SameSite { get; set; } = "Strict";

    /// <summary>Optional, e.g. ".fillin.com" to share the cookie between subdomains. Leave empty for the API's own host.</summary>
    public string? Domain { get; set; }
}
