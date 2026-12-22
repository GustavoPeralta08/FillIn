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
}
