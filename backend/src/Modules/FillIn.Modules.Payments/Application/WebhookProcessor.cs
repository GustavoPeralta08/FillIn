using FillIn.Modules.Payments.Domain;
using FillIn.Modules.Payments.MercadoPago;
using FillIn.Modules.Payments.Persistence;
using FillIn.Modules.Payments.Routing;
using FillIn.Shared.Contracts;
using FillIn.Shared.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Payments.Application;

/// <param name="NotificationId">The notification's "id" in the body; null when absent.</param>
/// <param name="SellerUserId">The body's "user_id": the Mercado Pago account the payment belongs to.</param>
/// <param name="DataId">The resource id (payment id), from the "data.id" query parameter.</param>
internal sealed record WebhookInput(
    string? NotificationId,
    string? Type,
    string? SellerUserId,
    string? DataId,
    string? SignatureHeader,
    string? RequestId);

internal enum WebhookOutcome { InvalidSignature, Ignored, Duplicate, Processed }

/// <summary>
/// Processes Mercado Pago payment notifications exactly once:
/// 1. The signature must be valid (else 401, nothing happens).
/// 2. The payment is read from Mercado Pago itself: the notification body is never trusted.
/// 3. Our payment row is locked and the notification id is inserted in the same transaction as
///    the payment update. A repeated notification finds its id already there and does nothing;
///    a simultaneous repeat waits on the lock and then hits the primary key.
/// 4. Applying the payment to the booking is idempotent too, so a retry after a crash
///    (booking updated, notification not saved) changes nothing the second time.
/// </summary>
internal sealed class WebhookProcessor(
    PaymentsDbContext db,
    IBookingPayments bookings,
    IMercadoPagoClient mercadoPago,
    IPaymentRouting routing,
    IOptions<MercadoPagoOptions> options,
    TimeProvider clock,
    IHostEnvironment environment,
    ILogger<WebhookProcessor> logger)
{
    public async Task<WebhookOutcome> ProcessAsync(WebhookInput input, CancellationToken ct)
    {
        if (SkipSignatureInDevelopment())
        {
            logger.LogWarning("Payments:MercadoPago:WebhookSecret is not set: accepting an unsigned notification (Development only)");
        }
        else if (!WebhookSignature.IsValid(input.SignatureHeader, input.RequestId, input.DataId, options.Value.WebhookSecret))
        {
            logger.LogWarning("Rejected Mercado Pago notification with an invalid signature (request {RequestId})", input.RequestId);
            return WebhookOutcome.InvalidSignature;
        }

        // "payment" carries the result. "merchant_order" (the order that groups payments) adds nothing the payment
        // doesn't say, so it is acknowledged (200, no retries) and ignored.
        if (input.Type != "payment" || input.DataId is null)
        {
            return WebhookOutcome.Ignored;
        }

        var notificationId = input.NotificationId ?? $"payment:{input.DataId}:{input.RequestId}";
        if (await db.WebhookNotifications.AnyAsync(n => n.Id == notificationId, ct))
        {
            return WebhookOutcome.Duplicate;
        }

        var sellerToken = await routing.TokenForNotificationAsync(input.SellerUserId, ct);
        if (sellerToken is null)
        {
            logger.LogWarning("Mercado Pago notification {NotificationId} for an unknown collector {SellerUserId}", notificationId, input.SellerUserId);
            return WebhookOutcome.Ignored;
        }

        var mpPayment = await mercadoPago.GetPaymentAsync(sellerToken, input.DataId, ct);
        if (mpPayment is null || !Guid.TryParse(mpPayment.ExternalReference, out var paymentId))
        {
            logger.LogWarning("Mercado Pago payment {MpPaymentId} is unknown or not from FillIn", input.DataId);
            return WebhookOutcome.Ignored;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var payment = await db.LockPaymentAsync(paymentId, ct);
        if (payment is null)
        {
            return WebhookOutcome.Ignored;
        }

        db.WebhookNotifications.Add(new WebhookNotification
        {
            Id = notificationId,
            Topic = input.Type,
            ResourceId = input.DataId,
            ProcessedAt = clock.GetUtcNow().UtcDateTime,
        });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation(PaymentsConstraints.WebhookNotificationsPrimaryKey))
        {
            return WebhookOutcome.Duplicate; // The same notification was processed while we waited for the lock.
        }

        await ApplyAsync(payment, mpPayment, sellerToken, ct);

        payment.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return WebhookOutcome.Processed;
    }

    /// <summary>
    /// Local testing without the app's secret signature. Safe enough for Development only because the notification body
    /// is never trusted: the payment is always read back from Mercado Pago with our own token.
    /// </summary>
    private bool SkipSignatureInDevelopment()
        => environment.IsDevelopment() && string.IsNullOrWhiteSpace(options.Value.WebhookSecret);

    private async Task ApplyAsync(Payment payment, MpPayment mpPayment, string sellerToken, CancellationToken ct)
    {
        var incoming = MapStatus(mpPayment.Status);

        // Final states only move forward: approved → refunded. Older or repeated news is ignored.
        if (payment.Status is PaymentStatus.Approved or PaymentStatus.Refunded)
        {
            if (payment.Status == PaymentStatus.Approved && incoming == PaymentStatus.Refunded && payment.MpPaymentId == mpPayment.Id)
            {
                payment.Status = PaymentStatus.Refunded; // Refunded from Mercado Pago's side.
                await bookings.ApplyRefundAsync(
                    new RefundedCharge(payment.BookingId, payment.ParticipantId, payment.PayerUserId, payment.Amount), ct);
            }

            return;
        }

        payment.MpPaymentId = mpPayment.Id;
        if (incoming != PaymentStatus.Approved)
        {
            payment.Status = incoming;
            return;
        }

        if (mpPayment.TransactionAmount != payment.Amount)
        {
            logger.LogError("Mercado Pago payment {MpPaymentId} amount {Paid} doesn't match payment {PaymentId} amount {Expected}",
                mpPayment.Id, mpPayment.TransactionAmount, payment.Id, payment.Amount);
            return; // Left pending for manual review: never confirm a booking for the wrong amount.
        }

        var applied = await bookings.ApplyApprovedPaymentAsync(payment.BookingId, payment.ParticipantId, ct);
        if (applied == PaymentApplication.NoLongerPayable)
        {
            // Paid after the hold was released (or after the player left): give the money back.
            logger.LogWarning("Refunding payment {PaymentId}: its booking can no longer be paid", payment.Id);
            await mercadoPago.RefundAsync(sellerToken, mpPayment.Id, idempotencyKey: $"refund-{payment.Id}", ct);
            payment.Status = PaymentStatus.Refunded;
            return;
        }

        payment.Status = PaymentStatus.Approved;
    }

    private static PaymentStatus MapStatus(string mercadoPagoStatus) => mercadoPagoStatus switch
    {
        "approved" => PaymentStatus.Approved,
        "rejected" or "cancelled" => PaymentStatus.Rejected,
        "refunded" or "charged_back" => PaymentStatus.Refunded,
        _ => PaymentStatus.Pending, // pending, in_process, authorized, in_mediation
    };
}
