namespace FillIn.Modules.Identity.Options;

public sealed class OtpOptions
{
    public const string Section = "Otp";

    public TimeSpan CodeLifetime { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>Minimum wait between two codes for the same user and channel.</summary>
    public TimeSpan ResendCooldown { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>Wrong guesses allowed per code before a new one must be requested.</summary>
    public int MaxAttempts { get; set; } = 5;
}
