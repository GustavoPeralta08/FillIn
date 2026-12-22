using FillIn.Modules.Matches.Contracts;
using FillIn.Shared;

namespace FillIn.Modules.Matches.Application;

/// <summary>
/// Joining a match above your own level is allowed (friends play up), but the player is told first.
/// This is only information: it never blocks anyone.
/// </summary>
internal static class LevelCheck
{
    public const string AboveYourLevelCode = "above_your_level";

    /// <summary>A warning when the match is for a higher category than the player's; otherwise null.</summary>
    public static MatchWarning? WarningFor(PadelCategory? matchCategory, PadelCategory? playerCategory)
        => matchCategory is { } required && playerCategory is { } own && required > own
            ? new MatchWarning(AboveYourLevelCode,
                $"Este partido es de {Label(required)} y tu categoría es {Label(own)}. Podés anotarte igual, pero puede ser más parejo para el resto.")
            : null;

    internal static string Label(PadelCategory category) => category switch
    {
        PadelCategory.Seventh => "7ma",
        PadelCategory.Sixth => "6ta",
        PadelCategory.Fifth => "5ta",
        PadelCategory.Fourth => "4ta",
        PadelCategory.Third => "3ra",
        _ => "2da",
    };
}
