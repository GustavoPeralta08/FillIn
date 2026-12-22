using FillIn.Shared;

namespace FillIn.Modules.Matches.Contracts;

public enum MatchPaymentMode
{
    /// <summary>Each player pays their share through Mercado Pago.</summary>
    Split,
    /// <summary>Players transfer their share to the organizer's payment alias.</summary>
    Alias,
}

public enum MatchStatus { LookingForPlayers, Confirmed }

/// <summary>Information the player should see but that doesn't stop them (e.g. above_your_level).</summary>
public sealed record MatchWarning(string Code, string Message);

/// <param name="StartsAt">Start of one of the court's turns (see availability).</param>
/// <param name="TotalSlots">Players in the match, organizer included. Default: the court's capacity (padel 4).</param>
/// <param name="FreeSlots">Players still needed.</param>
/// <param name="Category">Padel only; null means any level.</param>
public sealed record CreateMatchRequest(
    Guid? CourtId,
    DateTimeOffset? StartsAt,
    int? TotalSlots,
    int? FreeSlots,
    PadelCategory? Category,
    MatchPaymentMode? PaymentMode);

public sealed record MatchResponse(
    Guid Id,
    Guid CourtId,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    MatchStatus Status,
    PadelCategory? Category,
    int TotalSlots,
    int FreeSlots,
    decimal CostPerPerson,
    DateTimeOffset FillDeadline,
    MatchWarning? LevelWarning = null);

/// <param name="RefundedAmount">What the organizer gets back, in ARS (0 when nothing was paid or the club keeps the deposit).</param>
/// <param name="RefundsPending">Refunds that could not be made now; cancelling again retries them.</param>
public sealed record MatchCancelResponse(Guid Id, decimal RefundedAmount, int RefundsPending, string Message);

public sealed record MatchClub(Guid Id, string Name, string Area);

public sealed record MatchCourt(Guid Id, string Name, Sport Sport, FootballFormat? Format, bool Indoor, IReadOnlyList<string> Images);

/// <summary>One search result. Times carry Córdoba's offset (-03:00); cost in ARS.</summary>
public sealed record MatchSearchResult(
    Guid Id,
    MatchClub Club,
    MatchCourt Court,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    PadelCategory? Category,
    int FreeSlots,
    int TotalSlots,
    decimal CostPerPerson,
    MatchPaymentMode PaymentMode);

public enum MatchPlayerPaymentStatus { Pending, ClaimsPaid, Paid }

/// <summary>Whether the signed-in user (or a visitor) can take a slot, and if not, why.</summary>
public enum MatchJoinState
{
    /// <summary>There's a slot; visitors are asked to sign in first.</summary>
    CanJoin,
    Joined,
    Organizer,
    Full,
    /// <summary>Released, past its fill deadline or already started.</summary>
    Closed,
    /// <summary>Padel match and the player hasn't chosen their category.</summary>
    CategoryRequired,
}

/// <param name="Name">Short name ("Juan G.") so the list doesn't expose full names.</param>
/// <param name="PaymentStatus">Only shown to players in the match.</param>
public sealed record MatchPlayer(string Name, bool IsOrganizer, bool IsMe, MatchPlayerPaymentStatus? PaymentStatus, string? AvatarUrl = null);

public sealed record MatchClubDetail(Guid Id, string Name, string Area, string Address);

/// <param name="Amount">What I pay: my share (the organizer: for everyone they bring).</param>
public sealed record MyMatchSlot(decimal Amount, MatchPlayerPaymentStatus PaymentStatus);

/// <param name="OrganizerBrings">Players the organizer brings, themself included.</param>
/// <param name="Players">Organizer first, then who joined through the app.</param>
/// <param name="PayeeAlias">Alias mode, only to players in the match: where to transfer the share.</param>
public sealed record MatchDetailResponse(
    Guid Id,
    MatchClubDetail Club,
    MatchCourt Court,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    MatchStatus Status,
    PadelCategory? Category,
    int TotalSlots,
    int FreeSlots,
    decimal Price,
    decimal CostPerPerson,
    MatchPaymentMode PaymentMode,
    DateTimeOffset FillDeadline,
    string OrganizerName,
    int OrganizerBrings,
    IReadOnlyList<MatchPlayer> Players,
    MatchJoinState JoinState,
    MyMatchSlot? Me,
    string? PayeeAlias,
    MatchWarning? LevelWarning = null);
