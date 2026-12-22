using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Identity.Options;

public sealed class PasswordResetOptions
{
    public const string Section = "PasswordReset";

    /// <summary>How long the emailed/SMS link works. One use only (the token is tied to the password).</summary>
    public TimeSpan TokenLifetime { get; set; } = TimeSpan.FromHours(1);

    /// <summary>Page of the player app that takes the new password; the link adds ?identifier=…&amp;token=….</summary>
    public string LinkBase { get; set; } = "http://localhost:4200/restablecer";

    /// <summary>Same page in the club panel, for requests sent with App = club.</summary>
    public string ClubLinkBase { get; set; } = "http://localhost:4300/restablecer";

    /// <summary>
    /// Production builds these from PLAYER_APP_URL / CLUB_APP_URL + "/restablecer": a trailing slash in the app URL
    /// would give "https://app…//restablecer". Repeated and trailing slashes in the path are dropped.
    /// </summary>
    internal static string Normalize(string linkBase)
    {
        if (!Uri.TryCreate(linkBase?.Trim(), UriKind.Absolute, out var uri)) return linkBase ?? string.Empty;
        var path = Regex.Replace(uri.AbsolutePath, "/{2,}", "/").TrimEnd('/');
        return $"{uri.GetLeftPart(UriPartial.Authority)}{path}";
    }
}

/// <summary>Both link bases must be absolute http(s) URLs, or every reset email would carry a broken link.</summary>
internal sealed class PasswordResetOptionsValidator : IValidateOptions<PasswordResetOptions>
{
    public ValidateOptionsResult Validate(string? name, PasswordResetOptions options)
    {
        var failures = new List<string>();
        if (!IsHttpUrl(options.LinkBase)) failures.Add("PasswordReset:LinkBase must be an absolute http(s) URL (PLAYER_APP_URL + /restablecer).");
        if (!IsHttpUrl(options.ClubLinkBase)) failures.Add("PasswordReset:ClubLinkBase must be an absolute http(s) URL (CLUB_APP_URL + /restablecer).");
        if (options.TokenLifetime <= TimeSpan.Zero) failures.Add("PasswordReset:TokenLifetime must be positive.");
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static bool IsHttpUrl(string? value)
        => Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}
