using FillIn.Shared.Results;

namespace FillIn.Shared.Contracts;

/// <summary>
/// Implemented by the Bookings module: what a user has to pay for a booking, and applying an
/// approved payment. Applying is idempotent: applying the same payment twice changes nothing.
/// </summary>
public interface IBookingPayments
{
    /// <summary>
    /// The charge the user can pay now: the whole court (full and alias modes, organizer only)
    /// or their own share (split mode). Errors are ready to show.
    /// </summary>
    Task<Result<BookingCharge>> GetChargeAsync(Guid bookingId, Guid payerUserId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks the charge as paid: the booking (full/alias: confirms a regular booking) or the
    /// participant's slot (split). Exactly one of the ids is set.
    /// </summary>
    Task<PaymentApplication> ApplyApprovedPaymentAsync(
        Guid? bookingId, Guid? participantId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Mercado Pago refunded a payment that was applied (the club refunded it from Mercado Pago, or a
    /// chargeback): the slot or booking is no longer paid. Idempotent.
    /// </summary>
    Task ApplyRefundAsync(RefundedCharge charge, CancellationToken cancellationToken = default);
}

/// <summary>A payment Mercado Pago refunded. Exactly one of the ids is set, like in the payment itself.</summary>
public sealed record RefundedCharge(Guid? BookingId, Guid? ParticipantId, Guid PayerUserId, decimal Amount);

/// <param name="ParticipantId">Set for split payments (the payer's own share); null when paying the whole booking.</param>
/// <param name="PayBeforeUtc">The booking stops being payable after this (end of the hold).</param>
public sealed record BookingCharge(
    Guid BookingId,
    Guid? ParticipantId,
    Guid CourtId,
    DateTime StartsAtUtc,
    decimal Amount,
    DateTime PayBeforeUtc);

public enum PaymentApplication
{
    Applied,
    /// <summary>It had already been applied: nothing changed.</summary>
    AlreadyApplied,
    /// <summary>The booking was released or the player left: the money must be refunded.</summary>
    NoLongerPayable,
}
