using FillIn.Shared.Results;

namespace FillIn.Shared.Contracts;

/// <summary>
/// Open matches are bookings with free slots. The Bookings module owns that data and does the
/// locking; the Matches module uses this contract and owns the match rules on top.
/// Errors come back ready to show (Spanish message + stable code).
/// </summary>
public interface IOpenMatchBookings
{
    /// <summary>
    /// Books the turn starting at <c>StartsAt</c> as an open match. A club that requires the deposit online
    /// holds it until the organizer pays; otherwise it is confirmed at once. It is never released for not
    /// filling: it runs at its time (spots may be filled outside the app). <c>FillDeadlineUtc</c> is only the
    /// last moment players can join or leave through the app.
    /// </summary>
    Task<Result<OpenMatchBooking>> CreateAsync(NewOpenMatchBooking request, CancellationToken cancellationToken = default);

    /// <summary>Matches still looking for players that start in [fromUtc, toUtc), soonest first.</summary>
    Task<IReadOnlyList<OpenMatchBooking>> FindOpenAsync(
        DateTime fromUtc, DateTime toUtc, PadelCategory? category, int limit, CancellationToken cancellationToken = default);

    /// <summary>The open match with its players, or null when it isn't an open match.</summary>
    Task<OpenMatchDetails?> GetAsync(Guid bookingId, CancellationToken cancellationToken = default);

    /// <summary>Takes one free slot for the user. Joining needs no payment.</summary>
    Task<Result<OpenMatchBooking>> JoinAsync(Guid bookingId, Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Gives the user's slot back: the match looks for a player again.</summary>
    Task<Result<OpenMatchBooking>> LeaveAsync(Guid bookingId, Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The organizer cancels the match: the court is free again, everyone is told, and whoever paid is
    /// refunded (joiners always; the organizer according to the club's cancellation policy).
    /// </summary>
    Task<Result<OpenMatchCancellation>> CancelAsync(Guid bookingId, Guid organizerId, CancellationToken cancellationToken = default);
}

/// <param name="RefundedAmount">What the organizer got back (0 when they paid nothing or the policy keeps it).</param>
/// <param name="RefundsPending">Refunds Mercado Pago couldn't make now; cancelling again retries them.</param>
/// <param name="Message">Ready to show (es-AR).</param>
public sealed record OpenMatchCancellation(Guid BookingId, decimal RefundedAmount, int RefundsPending, string Message);

/// <param name="TotalSlots">Players in the match, organizer included.</param>
/// <param name="FreeSlots">Players still needed. The organizer brings the rest.</param>
/// <param name="PayByAlias">True: players transfer to the organizer's alias. False: split payment through Mercado Pago.</param>
public sealed record NewOpenMatchBooking(
    Guid OrganizerId,
    Guid CourtId,
    DateTimeOffset StartsAt,
    PadelCategory? Category,
    int TotalSlots,
    int FreeSlots,
    bool PayByAlias,
    DateTime FillDeadlineUtc);

public sealed record OpenMatchBooking(
    Guid BookingId,
    Guid CourtId,
    Guid OrganizerId,
    DateTime StartsAtUtc,
    DateTime EndsAtUtc,
    bool IsFull,
    PadelCategory? Category,
    int TotalSlots,
    int FreeSlots,
    decimal Price,
    decimal CostPerPerson,
    DateTime FillDeadlineUtc,
    bool PayByAlias);

public enum OpenMatchPaymentStatus { Pending, ClaimsPaid, Paid }

/// <param name="Amount">What this player pays (the organizer: for everyone they bring, or the court by alias).</param>
public sealed record OpenMatchPlayer(Guid UserId, OpenMatchPaymentStatus PaymentStatus, decimal Amount);

/// <param name="IsCancelled">Cancelled by the organizer, or its court hold expired unpaid.</param>
/// <param name="Players">Organizer first, then in join order.</param>
public sealed record OpenMatchDetails(OpenMatchBooking Match, bool IsCancelled, IReadOnlyList<OpenMatchPlayer> Players);
