using FillIn.Modules.Bookings.Domain;
using FillIn.Modules.Bookings.Persistence;
using FillIn.Shared;
using FillIn.Shared.Contracts;
using FillIn.Shared.Persistence;
using FillIn.Shared.Results;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;

namespace FillIn.Modules.Bookings.Application;

/// <summary>Bookings-side implementation of open matches: the data and its concurrency.</summary>
internal sealed class OpenMatchBookings(
    BookingsDbContext db,
    BookingService bookings,
    BookingCancellation cancellation,
    IOptions<BookingOptions> options,
    TimeProvider clock,
    IClubsCatalog clubs,
    IUserNotifier notifier) : IOpenMatchBookings
{
    public async Task<Result<OpenMatchBooking>> CreateAsync(NewOpenMatchBooking request, CancellationToken ct = default)
    {
        var resolved = await bookings.ResolveTurnAsync(request.CourtId, request.StartsAt, ct);
        if (!resolved.IsSuccess)
        {
            return resolved.Error;
        }

        var (court, period) = resolved.Value;
        if (request.TotalSlots < 2 || request.TotalSlots > court.PlayerCapacity
            || request.FreeSlots < 1 || request.FreeSlots >= request.TotalSlots)
        {
            return BookingErrors.InvalidMatchSlots(court.PlayerCapacity);
        }

        if (request.Category is not null && court.Sport != Sport.Padel)
        {
            return BookingErrors.CategoryOnlyForPadel;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        if (request.FillDeadlineUtc <= now)
        {
            return BookingErrors.TooLateToOpen;
        }

        var costPerPerson = BookingService.ShareOf(period.Price, request.TotalSlots);
        var booking = new Booking
        {
            CourtId = request.CourtId,
            StartsAt = period.StartUtc,
            EndsAt = period.EndUtc,
            // Club requires the deposit online: held until the organizer pays. Otherwise confirmed now.
            // Either way the match is never released for not filling: it stays booked and is played.
            Status = court.ClubRequiresOnlinePayment ? BookingStatus.Held : BookingStatus.Confirmed,
            HoldExpiresAt = court.ClubRequiresOnlinePayment ? now + options.Value.HoldDuration : null,
            JoinClosesAt = request.FillDeadlineUtc,
            Source = BookingSource.App,
            PaymentMode = request.PayByAlias ? PaymentMode.Alias : PaymentMode.Split,
            IsOpenMatch = true,
            Category = request.Category,
            Price = period.Price,
            DepositPercentage = Deposit.EffectivePercentage(court.ClubDepositPercentage),
            CancellationNoticeHours = court.ClubCancellationNoticeHours,
            TotalSlots = (short)request.TotalSlots,
            FreeSlots = (short)request.FreeSlots,
            OrganizerId = request.OrganizerId,
            CreatedAt = now,
        };

        // Split: the organizer pays for the players they bring (everyone but the free slots).
        // Alias: the organizer pays the whole court; joiners owe them their share.
        booking.Participants.Add(new Participant
        {
            UserId = request.OrganizerId,
            Amount = request.PayByAlias ? period.Price : costPerPerson * (request.TotalSlots - request.FreeSlots),
        });

        var inserted = await bookings.InsertAsync(booking, ct);
        return inserted.IsSuccess ? ToContract(booking) : inserted.Error;
    }

    public async Task<IReadOnlyList<OpenMatchBooking>> FindOpenAsync(
        DateTime fromUtc, DateTime toUtc, PadelCategory? category, int limit, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var start = fromUtc > now ? fromUtc : now;

        // A match without category is open to every level, so it matches any category filter.
        var matches = await db.Bookings.AsNoTracking()
            .Where(b => b.IsOpenMatch
                        && b.Status == BookingStatus.Confirmed
                        && b.FreeSlots > 0
                        && b.JoinClosesAt > now
                        && b.StartsAt >= start
                        && b.StartsAt < toUtc)
            .Where(b => category == null || b.Category == null || b.Category == category)
            .OrderBy(b => b.StartsAt).ThenBy(b => b.Id)
            .Take(limit)
            .ToListAsync(ct);

        return matches.Select(ToContract).ToList();
    }

    public async Task<OpenMatchDetails?> GetAsync(Guid bookingId, CancellationToken ct = default)
    {
        var booking = await db.Bookings.AsNoTracking()
            .Include(b => b.Participants)
            .SingleOrDefaultAsync(b => b.Id == bookingId && b.IsOpenMatch, ct);
        if (booking is null)
        {
            return null;
        }

        var players = booking.Participants
            .OrderBy(p => p.UserId == booking.OrganizerId ? 0 : 1)
            .ThenBy(p => p.Id) // version 7: join order
            .Select(p => new OpenMatchPlayer(p.UserId, p.PaymentStatus switch
            {
                ParticipantPaymentStatus.Paid => OpenMatchPaymentStatus.Paid,
                ParticipantPaymentStatus.ClaimsPaid => OpenMatchPaymentStatus.ClaimsPaid,
                _ => OpenMatchPaymentStatus.Pending,
            }, p.Amount))
            .ToList();

        return new OpenMatchDetails(ToContract(booking), booking.Status == BookingStatus.Cancelled, players);
    }

    public async Task<Result<OpenMatchBooking>> JoinAsync(Guid bookingId, Guid userId, CancellationToken ct = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var booking = await LockAsync(bookingId, ct);
        if (booking is null)
        {
            return BookingErrors.MatchNotFound;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        if (booking.Status == BookingStatus.Confirmed && booking.FreeSlots == 0)
        {
            return BookingErrors.MatchFull;
        }

        // Not yet confirmed (the organizer hasn't paid the deposit), cancelled, or past its join time.
        if (booking.Status != BookingStatus.Confirmed || booking.JoinClosesAt <= now || booking.StartsAt <= now)
        {
            return BookingErrors.MatchClosed;
        }

        if (booking.OrganizerId == userId
            || await db.Participants.AnyAsync(p => p.BookingId == bookingId && p.UserId == userId, ct))
        {
            return BookingErrors.AlreadyJoined;
        }

        booking.FreeSlots--;

        db.Participants.Add(new Participant
        {
            BookingId = bookingId,
            UserId = userId,
            // Joining needs no payment: the share can be paid in the app, to the organizer, or in cash.
            Amount = BookingService.ShareOf(booking.Price, booking.TotalSlots),
        });

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation(BookingConstraints.OneSlotPerPlayer))
        {
            return BookingErrors.AlreadyJoined;
        }

        await transaction.CommitAsync(ct);

        if (booking.FreeSlots == 0)
        {
            // Everyone in the match hears it's on.
            var club = (await clubs.GetCourtSummariesAsync([booking.CourtId], ct)).SingleOrDefault()?.ClubName ?? "el club";
            var everyone = await db.Participants.AsNoTracking()
                .Where(p => p.BookingId == bookingId).Select(p => p.UserId).ToListAsync(ct);
            await notifier.NotifyAsync(everyone.Select(u => BookingNotices.MatchComplete(booking, u, club, now)).ToList(), ct);
        }

        return ToContract(booking);
    }

    public async Task<Result<OpenMatchBooking>> LeaveAsync(Guid bookingId, Guid userId, CancellationToken ct = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var booking = await LockAsync(bookingId, ct);
        if (booking is null)
        {
            return BookingErrors.MatchNotFound;
        }

        if (booking.OrganizerId == userId)
        {
            return BookingErrors.OrganizerCannotLeave;
        }

        var participant = await db.Participants.SingleOrDefaultAsync(p => p.BookingId == bookingId && p.UserId == userId, ct);
        if (participant is null)
        {
            return BookingErrors.NotJoined;
        }

        // After the join deadline the roster is settled: no more changes.
        var now = clock.GetUtcNow().UtcDateTime;
        if (booking.Status == BookingStatus.Cancelled || booking.JoinClosesAt <= now || booking.StartsAt <= now)
        {
            return BookingErrors.TooLateToLeave;
        }

        if (participant.PaymentStatus != ParticipantPaymentStatus.Pending)
        {
            return BookingErrors.AlreadyPaid;
        }

        db.Participants.Remove(participant);
        booking.FreeSlots++;

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return ToContract(booking);
    }

    /// <summary>
    /// Reads the open match and locks its row until the transaction ends, so joins and leaves
    /// on the same match run one after the other (two players can't take the last slot).
    /// </summary>
    public async Task<Result<OpenMatchCancellation>> CancelAsync(Guid bookingId, Guid organizerId, CancellationToken ct = default)
    {
        var cancelled = await cancellation.CancelAsync(bookingId, organizerId, openMatch: true, ct);
        return cancelled.IsSuccess
            ? new OpenMatchCancellation(cancelled.Value.Id, cancelled.Value.RefundedAmount, cancelled.Value.RefundsPending, cancelled.Value.Message)
            : cancelled.Error;
    }

    private async Task<Booking?> LockAsync(Guid bookingId, CancellationToken ct)
    {
        var booking = await db.LockBookingAsync(bookingId, ct);
        return booking is { IsOpenMatch: true } ? booking : null;
    }

    private static OpenMatchBooking ToContract(Booking b) => new(
        b.Id,
        b.CourtId,
        b.OrganizerId,
        b.StartsAt,
        b.EndsAt,
        b.FreeSlots == 0,
        b.Category,
        b.TotalSlots,
        b.FreeSlots,
        b.Price,
        BookingService.ShareOf(b.Price, b.TotalSlots),
        b.JoinClosesAt ?? b.StartsAt,
        b.PaymentMode == PaymentMode.Alias);
}
