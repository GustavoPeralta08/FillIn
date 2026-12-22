using FillIn.Modules.Bookings.Contracts;
using FillIn.Modules.Bookings.Domain;
using FillIn.Modules.Bookings.Persistence;
using FillIn.Shared.Contracts;
using FillIn.Shared.Results;
using Microsoft.EntityFrameworkCore;

namespace FillIn.Modules.Bookings.Application;

/// <summary>
/// The organizer cancels a booking or an open match. The turn is free again at once (a cancelled booking
/// no longer takes part in the no-overlap constraint) and whoever paid online is refunded through Payments:
/// <list type="bullet">
/// <item>Regular booking: the club's policy decides for everyone. Cancelling at least the club's notice before
/// the turn refunds everything paid; later, the club keeps the deposit.</item>
/// <item>Open match: joiners are always refunded in full (they did not cancel); the organizer's own payment
/// follows the policy.</item>
/// </list>
/// Cancelling again is safe: it retries refunds that failed, judged by the time of the first cancellation.
/// </summary>
internal sealed class BookingCancellation(
    BookingsDbContext db,
    IClubsCatalog clubs,
    IPaymentRefunds refunds,
    IUserNotifier notifier,
    TimeProvider clock)
{
    public async Task<Result<CancelBookingResponse>> CancelAsync(
        Guid bookingId, Guid userId, bool openMatch, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var booking = await db.LockBookingAsync(bookingId, ct);
        if (booking is null || booking.Source == BookingSource.Block) return NotFound(openMatch);   // blocks are deleted, not cancelled
        if (booking.IsOpenMatch != openMatch) return openMatch ? BookingErrors.MatchNotFound : BookingErrors.IsOpenMatch;
        await db.Entry(booking).Collection(b => b.Participants).LoadAsync(ct);

        // Strangers get "not found" so ids can't be probed; players in it are told only the organizer can.
        if (booking.OrganizerId != userId)
        {
            if (booking.Participants.All(p => p.UserId != userId)) return NotFound(openMatch);
            return openMatch ? BookingErrors.OnlyOrganizerCancelsMatch : BookingErrors.OnlyOrganizerCancelsBooking;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var retry = booking.Status == BookingStatus.Cancelled && booking.CancelledAt is not null;
        if (!retry)
        {
            if (booking.Status == BookingStatus.Cancelled) return BookingErrors.AlreadyCancelled;   // released unpaid
            if (booking.StartsAt <= now) return BookingErrors.CannotCancelStarted;

            booking.Status = BookingStatus.Cancelled;
            booking.CancelledAt = now;
            await db.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);
        return await RefundAsync(booking, userId, openMatch, ct);
    }

    private async Task<CancelBookingResponse> RefundAsync(Booking booking, Guid organizerId, bool openMatch, CancellationToken ct)
    {
        var cancelledAt = booking.CancelledAt!.Value;
        var refundable = CancellationPolicies.IsRefundable(booking, cancelledAt);

        // Who is refunded: the organizer by policy; the others by policy too, except in an open match.
        var refundedParticipants = booking.Participants
            .Where(p => p.UserId == organizerId ? refundable : refundable || openMatch)
            .Select(p => p.Id)
            .ToList();
        var outcome = refundedParticipants.Count == 0 && !refundable
            ? new RefundOutcome([], 0)
            : await refunds.RefundAsync(new RefundRequest(booking.Id, refundable, refundedParticipants), ct);

        var mine = outcome.Refunded.Where(r => r.PayerUserId == organizerId).Sum(r => r.Amount);
        var organizerPaid = booking.Participants.Any(p => p.UserId == organizerId && p.PaymentStatus == ParticipantPaymentStatus.Paid);

        // Remember who got their money back (the sweep for released matches relies on this too).
        var refundedUsers = outcome.Refunded.Select(r => r.PayerUserId).ToHashSet();
        foreach (var participant in booking.Participants.Where(p => p.PaymentStatus == ParticipantPaymentStatus.Paid && refundedUsers.Contains(p.UserId)))
        {
            participant.PaymentStatus = ParticipantPaymentStatus.Refunded;
        }

        await db.SaveChangesAsync(ct);
        var kind = mine > 0 ? CancellationRefund.Refunded
            : organizerPaid && !refundable ? CancellationRefund.KeptByClub
            : CancellationRefund.None;

        await NotifyOthersAsync(booking, organizerId, outcome, ct);

        var what = openMatch ? "el partido" : "la reserva";
        var message = kind switch
        {
            CancellationRefund.Refunded => $"Cancelaste {what}. Te devolvemos {BookingNotices.Ars(mine)} por Mercado Pago.",
            CancellationRefund.KeptByClub => $"Cancelaste {what} con menos de {booking.CancellationNoticeHours} horas de anticipación: "
                                             + "según la política del club, la seña no se devuelve.",
            _ => $"Cancelaste {what}.",
        };
        if (outcome.Failed > 0)
        {
            message += " Una devolución no se pudo hacer ahora: volvé a cancelar en unos minutos para reintentarla.";
        }

        return new CancelBookingResponse(booking.Id, booking.Status, kind, mine, outcome.Failed, message);
    }

    /// <summary>The other players hear it was cancelled, with their refund when they get one. Once each.</summary>
    private async Task NotifyOthersAsync(Booking booking, Guid organizerId, RefundOutcome outcome, CancellationToken ct)
    {
        var others = booking.Participants.Where(p => p.UserId != organizerId).Select(p => p.UserId).Distinct().ToList();
        if (others.Count == 0) return;

        var club = (await clubs.GetCourtSummariesAsync([booking.CourtId], ct)).SingleOrDefault()?.ClubName ?? "el club";
        var now = clock.GetUtcNow().UtcDateTime;
        await notifier.NotifyAsync(others
            .Select(u => BookingNotices.Cancelled(booking, u, club, now, outcome.Refunded.Where(r => r.PayerUserId == u).Sum(r => r.Amount)))
            .ToList(), ct);
    }

    private static Error NotFound(bool openMatch) => openMatch ? BookingErrors.MatchNotFound : BookingErrors.BookingNotFound;
}
