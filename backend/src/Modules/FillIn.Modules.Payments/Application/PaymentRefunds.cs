using FillIn.Modules.Payments.Domain;
using FillIn.Modules.Payments.MercadoPago;
using FillIn.Modules.Payments.Persistence;
using FillIn.Modules.Payments.Routing;
using FillIn.Shared.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FillIn.Modules.Payments.Application;

/// <summary>
/// Refunds approved payments on request of the Bookings module (cancellations). Each payment is locked
/// while it is refunded, so a cancellation retry and a Mercado Pago notification can't refund it twice;
/// Mercado Pago also gets an idempotency key per payment.
/// </summary>
internal sealed class PaymentRefunds(
    PaymentsDbContext db,
    IMercadoPagoClient mercadoPago,
    IPaymentRouting routing,
    TimeProvider clock,
    ILogger<PaymentRefunds> logger) : IPaymentRefunds
{
    public async Task<RefundOutcome> RefundAsync(RefundRequest request, CancellationToken ct = default)
    {
        var participantIds = request.ParticipantIds.ToList();
        var candidates = await db.Payments.AsNoTracking()
            .Where(p => p.Status == PaymentStatus.Approved
                        && ((request.IncludeCourtPayments && p.BookingId == request.BookingId)
                            || (p.ParticipantId != null && participantIds.Contains(p.ParticipantId.Value))))
            .Select(p => p.Id)
            .ToListAsync(ct);

        var refunded = new List<RefundedPayment>();
        var failed = 0;
        foreach (var paymentId in candidates)
        {
            var result = await RefundOneAsync(paymentId, ct);
            if (result is null) failed++;
            else if (result.Amount > 0) refunded.Add(result);
        }

        return new RefundOutcome(refunded, failed);
    }

    /// <returns>The refund, a zero-amount result when there was nothing to do, or null when Mercado Pago failed.</returns>
    private async Task<RefundedPayment?> RefundOneAsync(Guid paymentId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var payment = await db.LockPaymentAsync(paymentId, ct);
        if (payment is null || payment.Status != PaymentStatus.Approved || payment.MpPaymentId is null)
        {
            return new RefundedPayment(Guid.Empty, 0m);   // someone else refunded it meanwhile
        }

        var route = await routing.RouteForClubAsync(payment.ClubId, ct);
        if (!route.IsSuccess)
        {
            logger.LogError("Cannot refund payment {PaymentId}: {Reason}", payment.Id, route.Error.Code);
            return null;
        }

        try
        {
            await mercadoPago.RefundAsync(route.Value.AccessToken, payment.MpPaymentId,
                idempotencyKey: $"refund-{payment.Id}", ct);
        }
        catch (MercadoPagoException ex)
        {
            logger.LogError(ex, "Mercado Pago could not refund payment {PaymentId}", payment.Id);
            return null;
        }

        payment.Status = PaymentStatus.Refunded;
        payment.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new RefundedPayment(payment.PayerUserId, payment.Amount);
    }
}
