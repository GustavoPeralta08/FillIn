using System.Security.Cryptography;
using FillIn.Modules.Bookings.Contracts;
using FillIn.Modules.Bookings.Domain;
using FillIn.Modules.Bookings.Persistence;
using FillIn.Shared;
using FillIn.Shared.Contracts;
using FillIn.Shared.Results;
using FillIn.Shared.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Bookings.Application;

/// <summary>
/// How a regular booking is paid: full (the organizer pays it all), split (each player pays their
/// share; the organizer covers what's missing after the deadline) or alias (the organizer pays the
/// court and the others transfer their share to the organizer's alias). Others join with a link.
/// </summary>
internal sealed class PaymentPlanService(
    BookingsDbContext db,
    IClubsCatalog clubs,
    IUserDirectory users,
    HoldReleaser holds,
    IOptions<BookingOptions> options,
    TimeProvider clock)
{
    private const int MinPlayers = 2;

    public async Task<Result<BookingPaymentResponse>> GetAsync(Guid bookingId, Guid userId, CancellationToken ct)
    {
        await ReleaseIfExpiredAsync(bookingId, ct);
        var booking = await db.Bookings.AsNoTracking().Include(b => b.Participants)
            .SingleOrDefaultAsync(b => b.Id == bookingId, ct);
        if (booking is null || booking.Participants.All(p => p.UserId != userId)) return BookingErrors.BookingNotFound;

        return await ToResponseAsync(booking, userId, ct);
    }

    public async Task<Result<BookingPaymentResponse>> SetPlanAsync(
        Guid bookingId, Guid userId, SetPaymentPlanRequest request, CancellationToken ct)
    {
        if (request.PaymentMode is not { } mode || mode is not (PaymentMode.Full or PaymentMode.Split or PaymentMode.Alias))
            return BookingErrors.InvalidPlanMode;

        await ReleaseIfExpiredAsync(bookingId, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var booking = await db.LockBookingAsync(bookingId, ct);
        if (booking is null) return BookingErrors.BookingNotFound;
        await db.Entry(booking).Collection(b => b.Participants).LoadAsync(ct);
        if (booking.Participants.All(p => p.UserId != userId)) return BookingErrors.BookingNotFound;
        if (booking.OrganizerId != userId) return BookingErrors.OnlyOrganizerChangesPlan;

        var now = clock.GetUtcNow().UtcDateTime;
        if (booking.Status != BookingStatus.Held || booking.HoldExpiresAt <= now) return BookingErrors.NotPayable;
        if (!CanChangePlan(booking)) return BookingErrors.PlanLocked;

        var court = await clubs.GetCourtAsync(booking.CourtId, ct);
        if (court is null) return BookingErrors.CourtNotFound;

        var players = request.Players ?? booking.TotalSlots;
        var min = Math.Max(MinPlayers, booking.Participants.Count);
        if (mode != PaymentMode.Full && (players < min || players > court.PlayerCapacity))
            return BookingErrors.InvalidPlayers(min, court.PlayerCapacity);

        if (mode == PaymentMode.Split && now >= SplitPlan.Deadline(booking, options.Value)) return BookingErrors.SplitTooLate;
        if (mode == PaymentMode.Alias)
        {
            var me = (await users.GetUsersAsync([userId], ct)).GetValueOrDefault(userId);
            if (string.IsNullOrWhiteSpace(me?.PaymentAlias)) return BookingErrors.AliasRequired;
        }

        booking.PaymentMode = mode;
        if (mode != PaymentMode.Full) booking.TotalSlots = (short)players;
        booking.InviteCode ??= mode == PaymentMode.Full ? null : NewInviteCode();

        var share = BookingService.ShareOf(booking.Price, booking.TotalSlots);
        foreach (var participant in booking.Participants)
        {
            participant.Amount = participant.UserId == booking.OrganizerId && mode != PaymentMode.Split ? booking.Price : share;
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await ToResponseAsync(booking, userId, ct);
    }

    /// <summary>Public preview of an invite link (signed-in users also learn whether they are already in).</summary>
    public async Task<Result<BookingInviteResponse>> GetInviteAsync(string code, Guid? userId, CancellationToken ct)
    {
        var booking = await FindByInviteAsync(code, ct);
        if (booking is null) return BookingErrors.InviteNotFound;

        var court = (await clubs.GetCourtSummariesAsync([booking.CourtId], ct)).SingleOrDefault();
        if (court is null) return BookingErrors.InviteNotFound;
        var organizer = (await users.GetUsersAsync([booking.OrganizerId], ct)).GetValueOrDefault(booking.OrganizerId);

        var alreadyIn = userId is { } id && booking.Participants.Any(p => p.UserId == id);
        var placesLeft = Math.Max(0, booking.TotalSlots - booking.Participants.Count);
        return new BookingInviteResponse(
            booking.Id,
            new SearchCourt(court.CourtId, court.CourtName, court.Sport, court.Format, court.Indoor, court.ImageUrls),
            new SearchClub(court.ClubId, court.ClubName, court.ClubArea, court.ClubAddress),
            CordobaTime.ToLocal(booking.StartsAt),
            CordobaTime.ToLocal(booking.EndsAt),
            booking.PaymentMode,
            booking.TotalSlots,
            BookingService.ShareOf(booking.Price, booking.TotalSlots),
            placesLeft,
            organizer?.Name ?? "Quien organizó",
            alreadyIn,
            Joinable: !alreadyIn && placesLeft > 0 && IsOpenToJoin(booking));
    }

    /// <summary>Joins through the link. Joining twice is fine (returns the same view).</summary>
    public async Task<Result<BookingPaymentResponse>> JoinAsync(string code, Guid userId, CancellationToken ct)
    {
        var found = await FindByInviteAsync(code, ct);
        if (found is null) return BookingErrors.InviteNotFound;
        await ReleaseIfExpiredAsync(found.Id, ct);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var booking = await db.LockBookingAsync(found.Id, ct);
        if (booking is null) return BookingErrors.InviteNotFound;
        await db.Entry(booking).Collection(b => b.Participants).LoadAsync(ct);

        if (booking.Participants.All(p => p.UserId != userId))
        {
            if (!IsOpenToJoin(booking)) return BookingErrors.InviteClosed;
            if (booking.Participants.Count >= booking.TotalSlots) return BookingErrors.BookingFull;

            // Through the DbSet, not booking.Participants: a new entity with a preset Guid key that is
            // reached from a tracked parent would be tracked as Modified (UPDATE) instead of Added.
            db.Participants.Add(new Participant
            {
                BookingId = booking.Id,
                UserId = userId,
                Amount = BookingService.ShareOf(booking.Price, booking.TotalSlots),
            });
            await db.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);
        return await ToResponseAsync(booking, userId, ct);
    }

    private async Task<BookingPaymentResponse> ToResponseAsync(Booking booking, Guid userId, CancellationToken ct)
    {
        var court = (await clubs.GetCourtSummariesAsync([booking.CourtId], ct)).Single();
        var capacity = (await clubs.GetCourtAsync(booking.CourtId, ct))?.PlayerCapacity ?? booking.TotalSlots;
        var cards = await users.GetUsersAsync(booking.Participants.Select(p => p.UserId).ToList(), ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var isOrganizer = booking.OrganizerId == userId;
        var regular = !booking.IsOpenMatch;

        var players = booking.Participants
            .OrderByDescending(p => p.UserId == booking.OrganizerId)
            .ThenBy(p => p.Id) // UUIDv7: join order
            .Select(p => new PaymentPlayer(
                p.UserId,
                cards.GetValueOrDefault(p.UserId)?.Name ?? "Jugador",
                p.UserId == booking.OrganizerId,
                p.UserId == userId,
                p.Amount,
                p.PaymentStatus,
                cards.GetValueOrDefault(p.UserId)?.AvatarUrl))
            .ToList();

        var charge = BookingPayments.ChargeFor(booking, userId, options.Value, now);
        PayableCharge? myCharge = null;
        string? blocked = null;
        if (charge.IsSuccess)
        {
            var kind = charge.Value.ParticipantId is not null ? ChargeKind.Share
                : booking.PaymentMode == PaymentMode.Split ? ChargeKind.Remainder
                : ChargeKind.Court;
            myCharge = new PayableCharge(kind, charge.Value.Amount, CordobaTime.ToLocal(charge.Value.PayBeforeUtc));
        }
        else if (charge.Error.Code is not ("nothing_to_pay" or "only_organizer_pays" or "paid_at_the_club"))
        {
            blocked = charge.Error.Message;
        }

        var split = booking.PaymentMode == PaymentMode.Split;
        return new BookingPaymentResponse(
            BookingService.ToResponse(booking),
            new SearchCourt(court.CourtId, court.CourtName, court.Sport, court.Format, court.Indoor, court.ImageUrls),
            new SearchClub(court.ClubId, court.ClubName, court.ClubArea, court.ClubAddress),
            booking.TotalSlots,
            Math.Max(MinPlayers, booking.Participants.Count),
            capacity,
            BookingService.ShareOf(booking.Price, booking.TotalSlots),
            isOrganizer,
            isOrganizer && regular && booking.Status == BookingStatus.Held && booking.HoldExpiresAt > now && CanChangePlan(booking),
            players,
            Math.Max(0, booking.TotalSlots - booking.Participants.Count),
            booking.PaymentMode == PaymentMode.Alias ? cards.GetValueOrDefault(booking.OrganizerId)?.PaymentAlias : null,
            isOrganizer && booking.PaymentMode != PaymentMode.Full ? booking.InviteCode : null,
            split && regular ? CordobaTime.ToLocal(SplitPlan.Deadline(booking, options.Value)) : null,
            split && regular ? SplitPlan.Remainder(booking) : null,
            myCharge,
            blocked,
            new DepositInfo(
                booking.DepositPercentage,
                Deposit.Of(booking.DepositPercentage, booking.Price),
                booking.Price - Deposit.Of(booking.DepositPercentage, booking.Price)),
            CancellationPolicies.Describe(booking, now));
    }

    /// <summary>Nobody paid or claimed yet, so amounts can still change.</summary>
    private static bool CanChangePlan(Booking booking)
        => !booking.IsOpenMatch
           && booking.Source == BookingSource.App
           && booking.RemainderPaidAt is null
           && booking.Participants.All(p => p.PaymentStatus == ParticipantPaymentStatus.Pending);

    private bool IsOpenToJoin(Booking booking)
        => !booking.IsOpenMatch
           && booking.PaymentMode is PaymentMode.Split or PaymentMode.Alias
           && booking.Status != BookingStatus.Cancelled
           && booking.StartsAt > clock.GetUtcNow().UtcDateTime;

    private Task<Booking?> FindByInviteAsync(string code, CancellationToken ct)
        => string.IsNullOrWhiteSpace(code) || code.Length > 32
            ? Task.FromResult<Booking?>(null)
            : db.Bookings.AsNoTracking().Include(b => b.Participants).SingleOrDefaultAsync(b => b.InviteCode == code, ct);

    private async Task ReleaseIfExpiredAsync(Guid bookingId, CancellationToken ct)
    {
        var courtId = await db.Bookings.Where(b => b.Id == bookingId).Select(b => (Guid?)b.CourtId).SingleOrDefaultAsync(ct);
        if (courtId is not null) await holds.ReleaseExpiredAsync(courtId, ct);
    }

    /// <summary>16 URL-safe characters (96 random bits).</summary>
    private static string NewInviteCode()
        => Convert.ToBase64String(RandomNumberGenerator.GetBytes(12)).Replace('+', '-').Replace('/', '_');
}
