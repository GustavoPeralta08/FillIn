using FillIn.Shared;
using FillIn.Modules.Clubs.Domain;

namespace FillIn.Modules.Clubs.Contracts;

// Request enums and values are nullable so a missing field gives a clear Spanish error
// instead of silently becoming the enum's first value.

public sealed record ClubRequest(
    string? Name,
    string? Address,
    string? Area,
    decimal? DepositPercentage,
    int? CancellationNoticeHours,
    bool? RequiresOnlinePayment = null);   // omitted: unchanged (true for a new club)

public sealed record ClubResponse(
    Guid Id,
    string Name,
    string Address,
    string Area,
    ClubStatus Status,
    bool MpAccountConnected,
    decimal DepositPercentage,
    int CancellationNoticeHours,
    bool RequiresOnlinePayment,
    bool HasCalendarFeed,
    DateTime CreatedAt,
    string? RejectionReason = null,   // only while Rejected
    DateTime? ReviewedAt = null);

/// <param name="Reason">Required to reject: what the club has to fix. Shown to the owner.</param>
public sealed record ClubStatusRequest(ClubStatus? Status, string? Reason = null);

/// <summary>A club in the FillIn admin review list, with who to contact about it.</summary>
public sealed record AdminClubResponse(
    ClubResponse Club,
    string OwnerName,
    string? OwnerEmail,
    string? OwnerPhone,
    int CourtCount);

public sealed record CourtRequest(string? Name, Sport? Sport, FootballFormat? Format, bool? Indoor);

public sealed record CourtResponse(
    Guid Id, Guid ClubId, string Name, Sport Sport, FootballFormat? Format, bool Indoor,
    IReadOnlyList<CourtImageResponse> Images);

/// <param name="Url">Where to load the photo from (the CDN in production). The first image is the cover.</param>
public sealed record CourtImageResponse(Guid Id, string Url);

/// <summary>Public court page: the court, its club and its photos.</summary>
public sealed record CourtDetailResponse(
    Guid Id, string Name, Sport Sport, FootballFormat? Format, bool Indoor,
    CourtDetailClub Club, IReadOnlyList<CourtImageResponse> Images);

public sealed record CourtDetailClub(Guid Id, string Name, string Area, string Address);

/// <summary>Times are local Córdoba time. EndTime "00:00:00" means until midnight.</summary>
public sealed record PriceSlotRequest(DayOfWeek? Weekday, TimeOnly? StartTime, TimeOnly? EndTime, decimal? Price);

/// <summary>The court's whole weekly schedule: it replaces the previous one. An empty list closes the court.</summary>
public sealed record WeeklyScheduleRequest(IReadOnlyList<PriceSlotRequest>? Slots);

public sealed record PriceSlotResponse(Guid Id, DayOfWeek Weekday, TimeOnly StartTime, TimeOnly EndTime, decimal Price);

public sealed record WeeklyScheduleResponse(Guid CourtId, IReadOnlyList<PriceSlotResponse> Slots);

/// <summary>The link is shown only once; generating a new one revokes the previous link.</summary>
public sealed record CalendarFeedResponse(string Url);

/// <summary>A bookable club in the public directory, with the sports of its active courts.</summary>
public sealed record ClubDirectoryEntry(Guid Id, string Name, string Area, IReadOnlyList<Sport> Sports);
