namespace FillIn.Modules.Clubs;

public sealed class CourtImageOptions
{
    public const string Section = "Clubs:Images";

    /// <summary>Largest photo accepted, in bytes (5 MB).</summary>
    public int MaxBytes { get; set; } = 5 * 1024 * 1024;

    /// <summary>Photos per court.</summary>
    public int MaxPerCourt { get; set; } = 10;
}
