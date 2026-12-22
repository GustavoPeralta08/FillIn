namespace FillIn.Modules.Identity.Options;

/// <summary>"Admin" section: who the FillIn admins (platform_admin) are. There is no screen to grant the role.</summary>
public sealed class AdminBootstrapOptions
{
    public const string Section = "Admin";

    /// <summary>
    /// Existing accounts that get platform_admin at startup (any environment). To add one in production: the person
    /// signs up normally, you add their email here (Admin__BootstrapEmails__0=…) and restart the API.
    /// </summary>
    public string[] BootstrapEmails { get; set; } = [];

    /// <summary>Development only: an admin account created (or reset) at startup. Set it in user-secrets.</summary>
    public DevAccountSettings DevAccount { get; set; } = new();

    public sealed class DevAccountSettings
    {
        public string? Email { get; set; }
        public string? Password { get; set; }
        public string Name { get; set; } = "Admin FillIn";
    }
}
