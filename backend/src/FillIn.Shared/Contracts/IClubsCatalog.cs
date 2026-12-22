namespace FillIn.Shared.Contracts;

/// <summary>
/// Read-only view of clubs, courts, schedules and blocks, implemented by the Clubs module.
/// Other modules use it instead of reading the clubs schema.
/// </summary>
public interface IClubsCatalog
{
    /// <summary>The court, or null if it doesn't exist or is archived (it or its club).</summary>
    Task<CourtInfo?> GetCourtAsync(Guid courtId, CancellationToken cancellationToken = default);

    /// <summary>Display data of these courts (active ones only), for listings and search results.</summary>
    Task<IReadOnlyList<CourtSummary>> GetCourtSummariesAsync(
        IReadOnlyCollection<Guid> courtIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Active courts of verified clubs that players can book, optionally of one sport and/or one club.
    /// Ordered by club name, then court name.
    /// </summary>
    Task<IReadOnlyList<CourtSummary>> FindBookableCourtsAsync(
        Sport? sport, Guid? clubId, CancellationToken cancellationToken = default);

    /// <summary>The turns of each of these courts on that weekday, ordered by start time. Courts with none are missing.</summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<CourtTurn>>> GetTurnsByCourtAsync(
        IReadOnlyCollection<Guid> courtIds, DayOfWeek weekday, CancellationToken cancellationToken = default);

    /// <summary>The bookable turns of the court on that weekday, ordered by start time.</summary>
    Task<IReadOnlyList<CourtTurn>> GetTurnsAsync(Guid courtId, DayOfWeek weekday, CancellationToken cancellationToken = default);

    /// <summary>
    /// The club's owner and its active courts (pending clubs too), ordered by name; null if the club
    /// doesn't exist or is archived. For the club's own panel.
    /// </summary>
    Task<ClubCourts?> GetClubCourtsAsync(Guid clubId, CancellationToken cancellationToken = default);
}

/// <param name="PlayerCapacity">Players per booking: padel 4, football 5/7/11-a-side 10/14/22.</param>
/// <param name="ClubDepositPercentage">Deposit the club asks (0 = none set: the full amount is charged).</param>
/// <param name="ClubRequiresOnlinePayment">True: a booking is held and confirmed when the deposit is paid. False: confirmed at once, paid at the club.</param>
/// <param name="ClubCancellationNoticeHours">Cancelling at least this many hours before the turn is refunded.</param>
public sealed record CourtInfo(
    Guid CourtId,
    Guid ClubId,
    Guid ClubOwnerUserId,
    bool ClubVerified,
    Sport Sport,
    int PlayerCapacity,
    decimal ClubDepositPercentage,
    int ClubCancellationNoticeHours,
    bool ClubRequiresOnlinePayment);

public sealed record CourtSummary(
    Guid CourtId,
    string CourtName,
    Sport Sport,
    FootballFormat? Format,
    bool Indoor,
    Guid ClubId,
    string ClubName,
    string ClubArea,
    string ClubAddress,
    bool ClubVerified,
    IReadOnlyList<string> ImageUrls);

/// <summary>Local Córdoba times; End 00:00 means midnight. Price in ARS for the whole turn.</summary>
public sealed record CourtTurn(TimeOnly Start, TimeOnly End, decimal Price);

public sealed record ClubCourts(Guid ClubId, Guid OwnerUserId, IReadOnlyList<CourtSummary> Courts);
