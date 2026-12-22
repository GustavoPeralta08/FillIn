using FillIn.Modules.Bookings.Domain;
using FillIn.Modules.Bookings.Persistence;
using FillIn.Shared;
using FillIn.Shared.Contracts;
using FillIn.Shared.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Bookings.Application;

/// <summary>Bookings side of payments: who owes what, and marking it paid (idempotently).</summary>
internal sealed class BookingPayments(
    BookingsDbContext db,
    IOptions<BookingOptions> options,
    TimeProvider clock,
    IClubsCatalog clubs,
    IUserNotifier notifier)
    : IBookingPayments
{
    public async Task<Result<BookingCharge>> GetChargeAsync(Guid bookingId, Guid payerUserId, CancellationToken ct = default)
    {
        var booking = await db.Bookings.AsNoTracking()
            .Include(b => b.Participants)
            .SingleOrDefaultAsync(b => b.Id == bookingId, ct);
        if (booking is null)
        {
            return BookingErrors.BookingNotFound;
        }

        return ChargeFor(booking, payerUserId, options.Value, clock.GetUtcNow().UtcDateTime);
    }

    /// <summary>What <paramref name="userId"/> can pay now through Mercado Pago, with the rules of each mode.</summary>
    internal static Result<BookingCharge> ChargeFor(Booking booking, Guid userId, BookingOptions options, DateTime now)
    {
        var participant = booking.Participants.SingleOrDefault(p => p.UserId == userId);
        if (participant is null)
        {
            return BookingErrors.NotAParticipant;
        }

        // Held: pay before the hold ends. Confirmed: shares can still be paid until the turn.
        var payBefore = booking.Status == BookingStatus.Held ? booking.HoldExpiresAt!.Value : booking.StartsAt;
        if (booking.Status == BookingStatus.Cancelled || payBefore <= now || booking.StartsAt <= now)
        {
            return BookingErrors.NotPayable;
        }

        var isOrganizer = booking.OrganizerId == userId;
        switch (booking.PaymentMode)
        {
            case PaymentMode.Offline:
                return BookingErrors.PaidAtTheClub;

            case PaymentMode.Full or PaymentMode.Alias when !isOrganizer:
                return BookingErrors.OnlyOrganizerPaysCourt;

            case PaymentMode.Full or PaymentMode.Alias:
                if (participant.PaymentStatus == ParticipantPaymentStatus.Paid) return BookingErrors.NothingToPay;
                return Court(booking, Deposit.Of(booking.DepositPercentage, booking.Price), payBefore);

            case PaymentMode.Split when booking.IsOpenMatch:
                if (participant.PaymentStatus == ParticipantPaymentStatus.Paid) return BookingErrors.NothingToPay;
                // Paying is optional for a joiner, but only once the match is booked (the organizer paid the deposit
                // when the club asks for it). It stays open until the turn.
                if (!isOrganizer && booking.Status != BookingStatus.Confirmed) return BookingErrors.OrganizerPaysFirst;
                return Share(booking, participant, payBefore);

            default:
                return RegularSplitCharge(booking, participant, isOrganizer, options, now, payBefore);
        }
    }

    /// <summary>
    /// Regular split booking: the organizer pays their share within the hold (that confirms the turn),
    /// the others pay theirs until the split deadline, and after it the organizer pays what is missing.
    /// </summary>
    private static Result<BookingCharge> RegularSplitCharge(
        Booking booking, Participant participant, bool isOrganizer, BookingOptions options, DateTime now, DateTime payBefore)
    {
        if (booking.RemainderPaidAt is not null) return BookingErrors.CourtAlreadyCovered;

        var deadline = SplitPlan.Deadline(booking, options);
        if (!isOrganizer)
        {
            if (participant.PaymentStatus == ParticipantPaymentStatus.Paid) return BookingErrors.NothingToPay;
            if (booking.Status != BookingStatus.Confirmed) return BookingErrors.OrganizerPaysFirst;
            if (now >= deadline) return BookingErrors.SplitDeadlinePassed;
            return Share(booking, participant, deadline);
        }

        if (participant.PaymentStatus != ParticipantPaymentStatus.Paid)
        {
            return Share(booking, participant, payBefore);
        }

        var remainder = SplitPlan.Remainder(booking);
        if (now < deadline || remainder <= 0) return BookingErrors.NothingToPay;
        return Court(booking, remainder, booking.StartsAt);
    }

    private static BookingCharge Court(Booking booking, decimal amount, DateTime payBefore)
        => new(booking.Id, ParticipantId: null, booking.CourtId, booking.StartsAt, amount, payBefore);

    private static BookingCharge Share(Booking booking, Participant participant, DateTime payBefore)
        => new(booking.Id, participant.Id, booking.CourtId, booking.StartsAt,
            Deposit.Of(booking.DepositPercentage, participant.Amount), payBefore);

    public async Task ApplyRefundAsync(RefundedCharge charge, CancellationToken ct = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var targetBookingId = charge.BookingId
            ?? await db.Participants.Where(p => p.Id == charge.ParticipantId).Select(p => (Guid?)p.BookingId).SingleOrDefaultAsync(ct);
        if (targetBookingId is null) return;   // the participant is gone: nothing to mark

        var booking = await db.LockBookingAsync(targetBookingId.Value, ct);
        if (booking is null || booking.Status == BookingStatus.Cancelled) return;   // a cancellation already handled it
        await db.Entry(booking).Collection(b => b.Participants).LoadAsync(ct);

        var changed = false;
        if (charge.ParticipantId is { } participantId)
        {
            var participant = booking.Participants.SingleOrDefault(p => p.Id == participantId);
            if (participant is { PaymentStatus: ParticipantPaymentStatus.Paid })
            {
                participant.PaymentStatus = ParticipantPaymentStatus.Pending;
                changed = true;
            }
        }
        else
        {
            // The court payment (full/alias) or the organizer's remainder (split) went back.
            var organizer = booking.Participants.SingleOrDefault(p => p.UserId == booking.OrganizerId);
            if (organizer is { PaymentStatus: ParticipantPaymentStatus.Paid } && (booking.PaymentMode != PaymentMode.Split || booking.RemainderPaidAt is not null))
            {
                organizer.PaymentStatus = ParticipantPaymentStatus.Pending;
                changed = true;
            }

            if (booking.RemainderPaidAt is not null)
            {
                booking.RemainderPaidAt = null;
                changed = true;
            }
        }

        if (!changed) return;   // repeated news: already marked

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        var now = clock.GetUtcNow().UtcDateTime;
        var club = (await clubs.GetCourtSummariesAsync([booking.CourtId], ct)).SingleOrDefault()?.ClubName ?? "el club";
        await notifier.NotifyAsync([BookingNotices.Refunded(booking, charge.PayerUserId, club, now, charge.Amount)], ct);
    }

    public async Task<PaymentApplication> ApplyApprovedPaymentAsync(
        Guid? bookingId, Guid? participantId, CancellationToken ct = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var targetBookingId = bookingId
            ?? await db.Participants.Where(p => p.Id == participantId).Select(p => (Guid?)p.BookingId).SingleOrDefaultAsync(ct);
        if (targetBookingId is null)
        {
            return PaymentApplication.NoLongerPayable; // The participant left before paying.
        }

        // Locked: the hold release, joins/leaves and plan changes can't happen while we apply the payment.
        var booking = await db.LockBookingAsync(targetBookingId.Value, ct);
        if (booking is null || booking.Status == BookingStatus.Cancelled)
        {
            return PaymentApplication.NoLongerPayable;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var regularSplit = booking.PaymentMode == PaymentMode.Split && !booking.IsOpenMatch;
        var organizer = await db.Participants.SingleOrDefaultAsync(p => p.BookingId == booking.Id && p.UserId == booking.OrganizerId, ct);

        if (participantId is null)
        {
            // The whole court (full/alias), or in a regular split booking the rest the organizer covers
            // (also a court payment started before the organizer switched to split).
            if (organizer is null) return PaymentApplication.NoLongerPayable;
            if (regularSplit)
            {
                if (booking.RemainderPaidAt is not null) return PaymentApplication.AlreadyApplied;
                booking.RemainderPaidAt = now;
                organizer.PaymentStatus = ParticipantPaymentStatus.Paid;
            }
            else
            {
                if (organizer.PaymentStatus == ParticipantPaymentStatus.Paid) return PaymentApplication.AlreadyApplied;
                organizer.PaymentStatus = ParticipantPaymentStatus.Paid;
            }
        }
        else
        {
            var payer = await db.Participants.SingleOrDefaultAsync(p => p.Id == participantId, ct);
            if (payer is null) return PaymentApplication.NoLongerPayable;
            if (payer.PaymentStatus == ParticipantPaymentStatus.Paid) return PaymentApplication.AlreadyApplied;

            // A share only counts in split mode. In a regular booking it is refunded if the organizer
            // switched modes meanwhile, already covered the court, or the deadline passed.
            if (booking.PaymentMode != PaymentMode.Split) return PaymentApplication.NoLongerPayable;
            if (regularSplit && payer.UserId != booking.OrganizerId
                && (booking.RemainderPaidAt is not null || now >= SplitPlan.Deadline(booking, options.Value)))
            {
                return PaymentApplication.NoLongerPayable;
            }

            payer.PaymentStatus = ParticipantPaymentStatus.Paid;
        }

        // A booking held for the deposit is confirmed once the organizer paid (the court, or their share in split).
        var confirmedNow = false;
        if (booking.Status == BookingStatus.Held && organizer?.PaymentStatus == ParticipantPaymentStatus.Paid)
        {
            booking.Status = BookingStatus.Confirmed;
            booking.HoldExpiresAt = null;
            confirmedNow = true;
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        if (confirmedNow)
        {
            var club = (await clubs.GetCourtSummariesAsync([booking.CourtId], ct)).SingleOrDefault()?.ClubName ?? "el club";
            await notifier.NotifyAsync([BookingNotices.Confirmed(booking, booking.OrganizerId, club, now)], ct);
        }

        return PaymentApplication.Applied;
    }
}

/// <summary>Amounts and dates of a regular split booking.</summary>
internal static class SplitPlan
{
    public static DateTime Deadline(Booking booking, BookingOptions options) => booking.StartsAt - options.SplitPaymentDeadline;

    /// <summary>
    /// What the court still needs online: the deposit of the whole court minus the deposits of the shares
    /// already paid (never negative). Without a club deposit this is the price minus the shares paid.
    /// </summary>
    public static decimal Remainder(Booking booking)
        => booking.RemainderPaidAt is not null
            ? 0m
            : Math.Max(0m, Deposit.Of(booking.DepositPercentage, booking.Price) - booking.Participants
                .Where(p => p.PaymentStatus == ParticipantPaymentStatus.Paid)
                .Sum(p => Deposit.Of(booking.DepositPercentage, p.Amount)));
}
