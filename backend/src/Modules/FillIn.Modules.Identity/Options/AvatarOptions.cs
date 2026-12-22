namespace FillIn.Modules.Identity.Options;

/// <summary>"Profile:Avatar": limits for profile photos.</summary>
public sealed class AvatarOptions
{
    public const string Section = "Profile:Avatar";

    /// <summary>Largest photo accepted, in bytes (2 MB: it's shown small).</summary>
    public int MaxBytes { get; set; } = 2 * 1024 * 1024;
}
