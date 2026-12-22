using FillIn.Modules.Matches.Contracts;
using FillIn.Shared;
using FillIn.Shared.Contracts;
using FillIn.Shared.Results;
using FillIn.Shared.Time;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Matches.Application;

/// <summary>
/// Open matches: a booking that is short of players. The booking data and its locking live in
/// the Bookings module (IOpenMatchBookings); club and court data come from IClubsCatalog.
/// </summary>
internal sealed class MatchService(
    IOpenMatchBookings openMatches,
    IClubsCatalog clubs,
    IUserDirectory users,
    IOptions<MatchOptions> options,
    TimeProvider clock)
{
    private readonly MatchOptions _options = options.Value;

    public async Task<Result<MatchResponse>> CreateAsync(Guid organizerId, CreateMatchRequest request, CancellationToken ct)
    {
        if (request.CourtId is not { } courtId) return MatchErrors.CourtRequired;
        if (request.StartsAt is not { } startsAt) return MatchErrors.StartRequired;
        if (request.FreeSlots is not { } freeSlots) return MatchErrors.FreeSlotsRequired;
        if (request.Category is { } category && !Enum.IsDefined(category)) return MatchErrors.InvalidCategory;

        var court = await clubs.GetCourtAsync(courtId, ct);
        if (court is null)
        {
            return MatchErrors.CourtNotFound;
        }

        var created = await openMatches.CreateAsync(new NewOpenMatchBooking(
            organizerId,
            courtId,
            startsAt,
            request.Category,
            request.TotalSlots ?? court.PlayerCapacity,
            freeSlots,
            PayByAlias: request.PaymentMode == MatchPaymentMode.Alias,
            FillDeadlineUtc: startsAt.UtcDateTime - _options.FillDeadlineBeforeStart), ct);

        return created.IsSuccess ? ToResponse(created.Value) : created.Error;
    }

    public async Task<Result<MatchResponse>> JoinAsync(Guid matchId, Guid userId, CancellationToken ct)
    {
        // Padel matches are by level: a player without a category can't join (the UI says so first).
        var details = await openMatches.GetAsync(matchId, ct);
        if (details is null) return MatchErrors.MatchNotFound;
        var court = (await clubs.GetCourtSummariesAsync([details.Match.CourtId], ct)).SingleOrDefault();
        MatchWarning? warning = null;
        if (court?.Sport == Sport.Padel)
        {
            // The player's level comes from Identity through its contract (IUserDirectory).
            var me = (await users.GetUsersAsync([userId], ct)).GetValueOrDefault(userId);
            if (me?.PadelCategory is null) return MatchErrors.CategoryRequired;
            warning = LevelCheck.WarningFor(details.Match.Category, me.PadelCategory);
        }

        var joined = await openMatches.JoinAsync(matchId, userId, ct);
        return joined.IsSuccess ? ToResponse(joined.Value) with { LevelWarning = warning } : joined.Error;
    }

    public async Task<Result<MatchResponse>> LeaveAsync(Guid matchId, Guid userId, CancellationToken ct)
    {
        var left = await openMatches.LeaveAsync(matchId, userId, ct);
        return left.IsSuccess ? ToResponse(left.Value) : left.Error;
    }

    public async Task<Result<MatchCancelResponse>> CancelAsync(Guid matchId, Guid organizerId, CancellationToken ct)
    {
        var cancelled = await openMatches.CancelAsync(matchId, organizerId, ct);
        return cancelled.IsSuccess
            ? new MatchCancelResponse(cancelled.Value.BookingId, cancelled.Value.RefundedAmount, cancelled.Value.RefundsPending, cancelled.Value.Message)
            : cancelled.Error;
    }

    /// <summary>
    /// Match detail, public. With a signed-in user it also says whether they can join, their
    /// slot and payment, and (alias mode, once in) the organizer's alias.
    /// </summary>
    public async Task<Result<MatchDetailResponse>> GetAsync(Guid matchId, Guid? userId, CancellationToken ct)
    {
        var details = await openMatches.GetAsync(matchId, ct);
        if (details is null) return MatchErrors.MatchNotFound;
        var match = details.Match;
        var court = (await clubs.GetCourtSummariesAsync([match.CourtId], ct)).SingleOrDefault();
        if (court is null || !court.ClubVerified) return MatchErrors.MatchNotFound;

        var ids = details.Players.Select(p => p.UserId).Append(userId ?? Guid.Empty).Distinct().ToList();
        var cards = await users.GetUsersAsync(ids, ct);
        var organizer = cards.GetValueOrDefault(match.OrganizerId);
        var mine = userId is { } uid ? details.Players.FirstOrDefault(p => p.UserId == uid) : null;
        var inMatch = mine is not null;

        var now = clock.GetUtcNow().UtcDateTime;
        var closed = details.IsCancelled || match.FillDeadlineUtc <= now || match.StartsAtUtc <= now;
        var joinState = (userId, mine) switch
        {
            (_, not null) when mine.UserId == match.OrganizerId => MatchJoinState.Organizer,
            (_, not null) => MatchJoinState.Joined,
            _ when closed => MatchJoinState.Closed,
            _ when match.FreeSlots == 0 => MatchJoinState.Full,
            ({ } id, _) when court.Sport == Sport.Padel && cards.GetValueOrDefault(id)?.PadelCategory is null
                => MatchJoinState.CategoryRequired,
            _ => MatchJoinState.CanJoin,
        };

        var players = details.Players.Select(p => new MatchPlayer(
            ShortName(cards.GetValueOrDefault(p.UserId)?.Name),
            p.UserId == match.OrganizerId,
            p.UserId == userId,
            inMatch ? ToStatus(p.PaymentStatus) : null,
            cards.GetValueOrDefault(p.UserId)?.AvatarUrl)).ToList();

        var payeeAlias = inMatch && match.PayByAlias && mine!.UserId != match.OrganizerId ? organizer?.PaymentAlias : null;

        return new MatchDetailResponse(
            match.BookingId,
            new MatchClubDetail(court.ClubId, court.ClubName, court.ClubArea, court.ClubAddress),
            new MatchCourt(court.CourtId, court.CourtName, court.Sport, court.Format, court.Indoor, court.ImageUrls),
            CordobaTime.ToLocal(match.StartsAtUtc),
            CordobaTime.ToLocal(match.EndsAtUtc),
            match.IsFull ? MatchStatus.Confirmed : MatchStatus.LookingForPlayers,
            match.Category,
            match.TotalSlots,
            match.FreeSlots,
            match.Price,
            match.CostPerPerson,
            match.PayByAlias ? MatchPaymentMode.Alias : MatchPaymentMode.Split,
            CordobaTime.ToLocal(match.FillDeadlineUtc),
            ShortName(organizer?.Name),
            match.TotalSlots - match.FreeSlots - (details.Players.Count - 1),
            players,
            joinState,
            mine is null ? null : new MyMatchSlot(mine.Amount, ToStatus(mine.PaymentStatus)),
            payeeAlias,
            // Only worth showing to someone who could still join.
            joinState == MatchJoinState.CanJoin && userId is { } viewer && court.Sport == Sport.Padel
                ? LevelCheck.WarningFor(match.Category, cards.GetValueOrDefault(viewer)?.PadelCategory)
                : null);
    }

    /// <summary>"Juan Gómez" → "Juan G."</summary>
    internal static string ShortName(string? name)
    {
        var parts = (name ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length switch
        {
            0 => "Jugador",
            1 => parts[0],
            _ => $"{parts[0]} {char.ToUpperInvariant(parts[^1][0])}.",
        };
    }

    private static MatchPlayerPaymentStatus ToStatus(OpenMatchPaymentStatus status) => status switch
    {
        OpenMatchPaymentStatus.Paid => MatchPlayerPaymentStatus.Paid,
        OpenMatchPaymentStatus.ClaimsPaid => MatchPlayerPaymentStatus.ClaimsPaid,
        _ => MatchPlayerPaymentStatus.Pending,
    };

    /// <param name="date">Local date; when null, the next <see cref="MatchOptions.DefaultSearchDays"/> days.</param>
    /// <param name="from">Earliest local start time of day.</param>
    /// <param name="to">Latest local start time of day (exclusive); 00:00 means until midnight.</param>
    public async Task<Result<IReadOnlyList<MatchSearchResult>>> SearchAsync(
        string? sport, DateOnly? date, TimeOnly? from, TimeOnly? to, string? category, CancellationToken ct)
    {
        Sport? sportFilter = null;
        if (sport is not null)
        {
            if (!Enum.TryParse<Sport>(sport, ignoreCase: true, out var parsedSport)) return MatchErrors.InvalidSport;
            sportFilter = parsedSport;
        }

        PadelCategory? categoryFilter = null;
        if (category is not null)
        {
            if (!Enum.TryParse<PadelCategory>(category, ignoreCase: true, out var parsedCategory)) return MatchErrors.InvalidCategory;
            categoryFilter = parsedCategory;
        }

        var untilMidnight = to is null || to == TimeOnly.MinValue;
        if (from is not null && !untilMidnight && from >= to)
        {
            return MatchErrors.InvalidTimeWindow;
        }

        var firstDay = date ?? CordobaTime.Today(clock);
        var lastDay = date ?? firstDay.AddDays(_options.DefaultSearchDays);
        var fromUtc = CordobaTime.ToUtc(firstDay, TimeOnly.MinValue);
        var toUtc = CordobaTime.ToUtc(lastDay.AddDays(1), TimeOnly.MinValue);

        // Fetch generously: sport and time-of-day are filtered after joining with court data.
        var candidates = await openMatches.FindOpenAsync(fromUtc, toUtc, categoryFilter, limit: 500, ct);
        var courts = (await clubs.GetCourtSummariesAsync(candidates.Select(m => m.CourtId).Distinct().ToList(), ct))
            .ToDictionary(c => c.CourtId);

        var results = new List<MatchSearchResult>();
        foreach (var match in candidates)
        {
            if (!courts.TryGetValue(match.CourtId, out var court) || !court.ClubVerified) continue;
            if (sportFilter is not null && court.Sport != sportFilter) continue;

            var startsAt = CordobaTime.ToLocal(match.StartsAtUtc);
            var startTime = TimeOnly.FromDateTime(startsAt.DateTime);
            if (from is not null && startTime < from) continue;
            if (!untilMidnight && startTime >= to) continue;

            results.Add(new MatchSearchResult(
                match.BookingId,
                new MatchClub(court.ClubId, court.ClubName, court.ClubArea),
                new MatchCourt(court.CourtId, court.CourtName, court.Sport, court.Format, court.Indoor, court.ImageUrls),
                startsAt,
                CordobaTime.ToLocal(match.EndsAtUtc),
                match.Category,
                match.FreeSlots,
                match.TotalSlots,
                match.CostPerPerson,
                match.PayByAlias ? MatchPaymentMode.Alias : MatchPaymentMode.Split));

            if (results.Count == _options.MaxSearchResults) break;
        }

        return results;
    }

    private static MatchResponse ToResponse(OpenMatchBooking match) => new(
        match.BookingId,
        match.CourtId,
        CordobaTime.ToLocal(match.StartsAtUtc),
        CordobaTime.ToLocal(match.EndsAtUtc),
        match.IsFull ? MatchStatus.Confirmed : MatchStatus.LookingForPlayers,
        match.Category,
        match.TotalSlots,
        match.FreeSlots,
        match.CostPerPerson,
        CordobaTime.ToLocal(match.FillDeadlineUtc));
}
