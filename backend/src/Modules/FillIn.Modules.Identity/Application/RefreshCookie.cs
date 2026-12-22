using FillIn.Modules.Identity.Contracts;
using FillIn.Modules.Identity.Options;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Identity.Application;

/// <summary>
/// Web apps keep the refresh token in an httpOnly cookie (scripts can't read it, so an XSS can't steal the session);
/// native apps keep it in the device's secure store and use the response body. A request says which it is with the
/// <c>X-FillIn-Client: web</c> header. That header is also the CSRF defence for the cookie: a cross-site form can't send
/// a custom header, and a cross-origin script can't without a CORS preflight the API refuses.
/// </summary>
internal sealed class RefreshCookie(IOptions<RefreshCookieOptions> options)
{
    public const string ClientHeader = "X-FillIn-Client";
    public const string WebClient = "web";

    private readonly RefreshCookieOptions _options = options.Value;

    public bool IsWebClient(HttpRequest request)
        => string.Equals(request.Headers[ClientHeader], WebClient, StringComparison.OrdinalIgnoreCase);

    /// <summary>The refresh token of a request: the body for native clients, the cookie for web clients (never otherwise).</summary>
    public string? Read(HttpRequest request, string? bodyToken)
    {
        if (!string.IsNullOrWhiteSpace(bodyToken)) return bodyToken;
        return IsWebClient(request) ? request.Cookies[_options.Name] : null;
    }

    /// <summary>
    /// What the client receives: web clients get the cookie and a body without the refresh token; native clients get the
    /// token in the body, as before.
    /// </summary>
    public AuthTokensResponse Deliver(HttpContext http, AuthTokensResponse tokens)
    {
        if (!IsWebClient(http.Request)) return tokens;

        http.Response.Cookies.Append(_options.Name, tokens.RefreshToken!, Build(tokens.RefreshTokenExpiresAt));
        return tokens with { RefreshToken = null };
    }

    public void Clear(HttpContext http)
    {
        if (IsWebClient(http.Request)) http.Response.Cookies.Delete(_options.Name, Build(null));
    }

    private CookieOptions Build(DateTime? expiresAtUtc) => new()
    {
        HttpOnly = true,
        Secure = true,
        IsEssential = true,
        SameSite = Enum.Parse<SameSiteMode>(_options.SameSite, ignoreCase: true),
        Path = _options.Path,
        Domain = string.IsNullOrWhiteSpace(_options.Domain) ? null : _options.Domain,
        Expires = expiresAtUtc is { } expires ? new DateTimeOffset(DateTime.SpecifyKind(expires, DateTimeKind.Utc)) : null,
    };
}
