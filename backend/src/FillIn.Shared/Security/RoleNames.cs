namespace FillIn.Shared.Security;

/// <summary>The roles a user can hold (a user can have several). Used by every module to authorize.</summary>
public static class RoleNames
{
    public const string Player = "player";
    public const string ClubAdmin = "club_admin";
    public const string Coach = "coach";
    public const string PlatformAdmin = "platform_admin";

    public static readonly IReadOnlyList<string> All = [Player, ClubAdmin, Coach, PlatformAdmin];
}
