using FillIn.Modules.Bookings.Domain;
using FillIn.Shared;

namespace FillIn.Modules.Bookings.Contracts;

/// <param name="Date">Local Córdoba date.</param>
public sealed record AvailabilityResponse(Guid CourtId, DateOnly Date, IReadOnlyList<AvailabilitySlot> Slots);

/// <summary>One turn of the day. Times carry Córdoba's offset (-03:00).</summary>
public sealed record AvailabilitySlot(DateTimeOffset StartsAt, DateTimeOffset EndsAt, decimal Price, bool Available);

/// <param name="Date">Local Córdoba date searched.</param>
public sealed record CourtSearchResponse(DateOnly Date, IReadOnlyList<CourtSearchResult> Results);

/// <summary>A court with its free turns in the searched window (only available ones).</summary>
public sealed record CourtSearchResult(SearchCourt Court, SearchClub Club, IReadOnlyList<AvailabilitySlot> Slots);

/// <param name="Images">Photo URLs, cover first. Empty when the club hasn't uploaded any.</param>
public sealed record SearchCourt(Guid Id, string Name, Sport Sport, FootballFormat? Format, bool Indoor, IReadOnlyList<string> Images);

public sealed record SearchClub(Guid Id, string Name, string Area, string Address);

/// <summary>One of the player's bookings, with what the app shows about the court and club.</summary>
public sealed record BookingDetailResponse(BookingResponse Booking, SearchCourt Court, SearchClub Club);

/// <summary>
/// One line of the player's history: a booking or open match they're in, with what they owe
/// and how that payment stands.
/// </summary>
/// <param name="MyAmount">What I pay (organizer: what they cover; 0 when paid at the club).</param>
/// <param name="Players">Players sharing the cost (TotalSlots).</param>
public sealed record MyBookingItem(
    Guid Id,
    SearchCourt Court,
    SearchClub Club,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    BookingStatus Status,
    PaymentMode PaymentMode,
    bool IsOpenMatch,
    bool IsOrganizer,
    PadelCategory? Category,
    decimal Price,
    int Players,
    decimal MyAmount,
    ParticipantPaymentStatus MyPaymentStatus,
    DateTimeOffset? HoldExpiresAt);

public enum BookingsWhen { Upcoming, Past }

/// <summary><paramref name="StartsAt"/> must be the start of one of the court's turns (from availability).</summary>
public sealed record CreateBookingRequest(Guid? CourtId, DateTimeOffset? StartsAt, PaymentMode? PaymentMode);

/// <summary>For the club: any period (it doesn't have to match a turn), confirmed right away, paid at the club.</summary>
public sealed record ManualBookingRequest(
    Guid? CourtId,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt,
    string? CustomerName,
    decimal? Price,
    bool PaidAtClub = false);

public sealed record BookingResponse(
    Guid Id,
    Guid CourtId,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    BookingStatus Status,
    BookingSource Source,
    PaymentMode PaymentMode,
    decimal Price,
    DateTimeOffset? HoldExpiresAt,
    string? CustomerName,
    bool IsOpenMatch);

/// <param name="Amount">What this participant owes, in ARS (the organizer's row: what they pay for the court).</param>
public sealed record ParticipantResponse(Guid UserId, bool IsOrganizer, decimal Amount, ParticipantPaymentStatus PaymentStatus);

// ---- Payment plan (regular bookings) ----

/// <summary>The organizer picks how the court is paid. <paramref name="Players"/>: how many split it (split and alias).</summary>
public sealed record SetPaymentPlanRequest(PaymentMode? PaymentMode, int? Players);

/// <summary>Kind of charge the user can pay now through Mercado Pago.</summary>
public enum ChargeKind { Court, Share, Remainder }

/// <param name="PayBefore">After this the charge can't be paid (end of the hold, or the split deadline).</param>
public sealed record PayableCharge(ChargeKind Kind, decimal Amount, DateTimeOffset PayBefore);

/// <summary>A player of the booking as the others see them.</summary>
public sealed record PaymentPlayer(
    Guid UserId, string Name, bool IsOrganizer, bool IsMe, decimal Amount, ParticipantPaymentStatus PaymentStatus, string? AvatarUrl = null);

/// <summary>Everything the payment screen shows, from the point of view of the user asking.</summary>
/// <param name="SharePerPerson">Price divided by <paramref name="Players"/>, rounded up to the cent.</param>
/// <param name="MaxPlayers">The court's capacity (padel 4, football 5/7/11: 10/14/22).</param>
/// <param name="CanChangePlan">Organizer, still held and nobody paid or claimed yet.</param>
/// <param name="PayeeAlias">Alias mode: where the others transfer their share (the organizer's alias).</param>
/// <param name="InviteCode">Organizer only, split and alias: the code of the link to share.</param>
/// <param name="SplitDeadline">Split: the others pay through the app until then; afterwards the organizer pays the rest.</param>
/// <param name="Remainder">Split: what the court still needs (price minus shares paid).</param>
/// <param name="MyCharge">What I can pay now through Mercado Pago; null when nothing.</param>
/// <param name="MyChargeBlockedReason">Why I can't pay now, ready to show (e.g. the organizer pays first).</param>
public sealed record BookingPaymentResponse(
    BookingResponse Booking,
    SearchCourt Court,
    SearchClub Club,
    int Players,
    int MinPlayers,
    int MaxPlayers,
    decimal SharePerPerson,
    bool IsOrganizer,
    bool CanChangePlan,
    IReadOnlyList<PaymentPlayer> Participants,
    int PlacesLeft,
    string? PayeeAlias,
    string? InviteCode,
    DateTimeOffset? SplitDeadline,
    decimal? Remainder,
    PayableCharge? MyCharge,
    string? MyChargeBlockedReason,
    DepositInfo Deposit,
    CancellationPolicyInfo CancellationPolicy);

/// <summary>What is charged online and what is left to pay at the club.</summary>
/// <param name="Percentage">100 when the club asks no deposit (everything is paid online).</param>
/// <param name="OnlineTotal">The whole court's deposit: what is paid through Mercado Pago in all.</param>
/// <param name="BalanceAtClub">Price minus <paramref name="OnlineTotal"/>: paid at the club.</param>
public sealed record DepositInfo(decimal Percentage, decimal OnlineTotal, decimal BalanceAtClub);

/// <summary>The club's rule, as it applied when the booking was made.</summary>
/// <param name="NoticeHours">Cancelling at least this long before the turn is refunded; later keeps the deposit.</param>
/// <param name="RefundableUntil">The moment that notice ends (null once the booking is cancelled).</param>
/// <param name="RefundableNow">True when cancelling right now would be refunded.</param>
public sealed record CancellationPolicyInfo(int NoticeHours, DateTimeOffset RefundableUntil, bool RefundableNow);

/// <summary>What someone sees when they open an invite link, before joining.</summary>
public sealed record BookingInviteResponse(
    Guid BookingId,
    SearchCourt Court,
    SearchClub Club,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    PaymentMode PaymentMode,
    int Players,
    decimal SharePerPerson,
    int PlacesLeft,
    string OrganizerName,
    bool AlreadyIn,
    bool Joinable);

/// <summary>The club's agenda: its courts with their turns, bookings and blocks over 1 to 7 days.</summary>
/// <param name="From">First local day shown.</param>
/// <param name="To">Last local day shown (inclusive).</param>
public sealed record ClubAgendaResponse(DateOnly From, DateOnly To, IReadOnlyList<AgendaCourt> Courts);

public sealed record AgendaCourt(
    Guid Id,
    string Name,
    Sport Sport,
    FootballFormat? Format,
    bool Indoor,
    IReadOnlyList<AgendaTurn> Turns,
    IReadOnlyList<AgendaBooking> Bookings,
    IReadOnlyList<AgendaBlock> Blocks);

/// <summary>A turn of the court's schedule placed on a day (local times).</summary>
public sealed record AgendaTurn(DateTimeOffset StartsAt, DateTimeOffset EndsAt, decimal Price);

/// <param name="Who">The customer the club typed (manual) or the organizer's name (app).</param>
/// <param name="PaidAmount">What has been paid for the court so far, in ARS.</param>
/// <param name="Players">Players in the booking so far (app bookings); 0 for manual ones.</param>
public sealed record AgendaBooking(
    Guid Id,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    BookingStatus Status,
    BookingSource Source,
    PaymentMode PaymentMode,
    bool IsOpenMatch,
    decimal Price,
    decimal PaidAmount,
    CourtPayment Payment,
    string Who,
    int Players,
    int TotalSlots,
    DateTimeOffset? HoldExpiresAt);

/// <param name="Reason">maintenance, event or manual_booking.</param>
public sealed record AgendaBlock(Guid Id, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string Reason);

/// <summary>Where the court's money stands, from the club's point of view.</summary>
public enum CourtPayment
{
    /// <summary>The whole court is paid (Mercado Pago, or collected at the club).</summary>
    Paid,
    /// <summary>The club's deposit is paid online; the rest is collected at the club.</summary>
    DepositPaid,
    /// <summary>Split booking: some shares are paid, not all.</summary>
    Partial,
    /// <summary>Booked in the app, nothing paid yet (payment in progress or players still paying).</summary>
    Pending,
    /// <summary>Manual booking still to collect at the club.</summary>
    AtClub,
}

public sealed record PaidAtClubRequest(bool Paid);

/// <param name="Reason">maintenance, event or manual_booking.</param>
public sealed record BlockRequest(DateTimeOffset? StartsAt, DateTimeOffset? EndsAt, BlockReason? Reason);

public sealed record BlockResponse(Guid Id, Guid CourtId, DateTime StartsAt, DateTime EndsAt, BlockReason Reason);

/// <summary>What the cancellation did with the money of the person who cancelled.</summary>
public enum CancellationRefund
{
    /// <summary>They had paid nothing.</summary>
    None,
    /// <summary>They are getting their payment back through Mercado Pago.</summary>
    Refunded,
    /// <summary>Cancelled after the club's notice: the club keeps the deposit.</summary>
    KeptByClub,
}

/// <param name="RefundsPending">Refunds Mercado Pago couldn't make right now; cancelling again retries them.</param>
/// <param name="Message">Ready to show (es-AR).</param>
public sealed record CancelBookingResponse(
    Guid Id, BookingStatus Status, CancellationRefund Refund, decimal RefundedAmount, int RefundsPending, string Message);
