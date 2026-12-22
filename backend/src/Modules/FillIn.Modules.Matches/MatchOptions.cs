namespace FillIn.Modules.Matches;

public sealed class MatchOptions
{
    public const string Section = "Matches";

    /// <summary>
    /// Players can join or leave through the app until this long before the match starts. A match that
    /// hasn't filled is NOT cancelled: it is played anyway (spots can be filled outside the app).
    /// </summary>
    public TimeSpan FillDeadlineBeforeStart { get; set; } = TimeSpan.FromHours(2);

    /// <summary>Days ahead searched when no date is given.</summary>
    public int DefaultSearchDays { get; set; } = 7;

    public int MaxSearchResults { get; set; } = 50;
}
