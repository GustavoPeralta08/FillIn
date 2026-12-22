namespace FillIn.Shared.Contracts;

/// <summary>
/// Implemented by the Payments module: gives money back through Mercado Pago. Bookings decides WHO
/// gets a refund (cancellation policy); Payments only knows how to do it. Safe to call again: a
/// payment already refunded is skipped, and Mercado Pago never refunds the same payment twice.
/// </summary>
public interface IPaymentRefunds
{
    Task<RefundOutcome> RefundAsync(RefundRequest request, CancellationToken cancellationToken = default);
}

/// <param name="IncludeCourtPayments">Also refund payments of the whole court (full, alias, or the organizer's remainder).</param>
/// <param name="ParticipantIds">Refund the approved share payments of these participants.</param>
public sealed record RefundRequest(Guid BookingId, bool IncludeCourtPayments, IReadOnlyCollection<Guid> ParticipantIds);

/// <param name="Refunded">Payments refunded by this call, with who paid and how much.</param>
/// <param name="Failed">Payments Mercado Pago could not refund now; calling again retries them.</param>
public sealed record RefundOutcome(IReadOnlyList<RefundedPayment> Refunded, int Failed);

public sealed record RefundedPayment(Guid PayerUserId, decimal Amount);
