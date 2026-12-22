using FillIn.Modules.Bookings.Contracts;
using FillIn.Modules.Bookings.Domain;
using FillIn.Modules.Bookings.Persistence;
using FillIn.Shared;
using FillIn.Shared.Contracts;
using FillIn.Shared.Persistence;
using FillIn.Shared.Results;
using FillIn.Shared.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Bookings.Application;

internal sealed class BookingService(
    BookingsDbContext db,
    IClubsCatalog clubs,
    HoldReleaser holds,
    IOptions<BookingOptions> options,
    TimeProvider clock)
{
    private const decimal MaxPrice = 10_000_000m;
    private static readonly TimeSpan MaxManualDuration = TimeSpan.FromHours(24);

    /// <summary>
    /// A player books one turn. If the club requires an online deposit, the booking starts Held and keeps the
    /// court for Bookings:HoldDuration while the player pays (unpaid, it is released). Otherwise it is
    /// confirmed at once, with no hold, and settled at the club.
    /// </summary>
    public async Task<Result<BookingResponse>> CreateAsync(Guid playerId, CreateBookingRequest request, CancellationToken ct)
    {
        if (request.CourtId is not { } courtId) return BookingErrors.CourtRequired;
        if (request.StartsAt is not { } startsAt) return BookingErrors.StartRequired;

        var resolved = await ResolveTurnAsync(courtId, startsAt, ct);
        if (!resolved.IsSuccess)
        {
            return resolved.Error;
        }

        var (court, period) = resolved.Value;

        // The payment mode only matters when the club asks for the deposit online.
        var paymentMode = PaymentMode.Offline;
        if (court.ClubRequiresOnlinePayment)
        {
            if (request.PaymentMode is not { } requested || requested == PaymentMode.Offline || !Enum.IsDefined(requested))
                return BookingErrors.PaymentModeRequired;
            if (requested == PaymentMode.Split) return BookingErrors.SplitOnlyForOpenMatches;
            paymentMode = requested;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var booking = new Booking
        {
            CourtId = courtId,
            StartsAt = period.StartUtc,
            EndsAt = period.EndUtc,
            Status = court.ClubRequiresOnlinePayment ? BookingStatus.Held : BookingStatus.Confirmed,
            HoldExpiresAt = court.ClubRequiresOnlinePayment ? now + options.Value.HoldDuration : null,
            Source = BookingSource.App,
            PaymentMode = paymentMode,
            Price = period.Price,
            DepositPercentage = Deposit.EffectivePercentage(court.ClubDepositPercentage),
            CancellationNoticeHours = court.ClubCancellationNoticeHours,
            TotalSlots = (short)court.PlayerCapacity,
            FreeSlots = 0,
            OrganizerId = playerId,
            CreatedAt = now,
        };

        // Full and alias: the organizer pays the whole court through Mercado Pago.
        // (Alias: the others pay the organizer back outside the app, tracked per participant.)
        // Settled at the club: nothing to pay in the app (the club marks it collected).
        booking.Participants.Add(new Participant
        {
            UserId = playerId,
            Amount = paymentMode == PaymentMode.Offline ? 0m : period.Price,
        });

        return await InsertAsync(booking, ct);
    }

    /// <summary>
    /// One booking as its organizer or a participant sees it (for the payment and detail screens).
    /// Anyone else gets "not found", so ids can't be probed.
    /// </summary>
    public async Task<Result<BookingDetailResponse>> GetAsync(Guid bookingId, Guid userId, CancellationToken ct)
    {
        // An unpaid hold past its time must show as released even before the background run.
        var courtId = await db.Bookings.Where(b => b.Id == bookingId).Select(b => (Guid?)b.CourtId).SingleOrDefaultAsync(ct);
        if (courtId is null) return BookingErrors.BookingNotFound;
        await holds.ReleaseExpiredAsync(courtId.Value, ct);

        var booking = await db.Bookings.AsNoTracking()
            .Where(b => b.Id == bookingId && b.Source != BookingSource.Block)
            .Where(b => b.OrganizerId == userId || b.Participants.Any(p => p.UserId == userId))
            .SingleOrDefaultAsync(ct);
        if (booking is null) return BookingErrors.BookingNotFound;

        var court = (await clubs.GetCourtSummariesAsync([booking.CourtId], ct)).SingleOrDefault();
        if (court is null) return BookingErrors.CourtNotFound;

        return new BookingDetailResponse(
            ToResponse(booking),
            new SearchCourt(court.CourtId, court.CourtName, court.Sport, court.Format, court.Indoor, court.ImageUrls),
            new SearchClub(court.ClubId, court.ClubName, court.ClubArea, court.ClubAddress));
    }

    /// <summary>The club enters a booking it took outside the app. Confirmed at once; paid at the club.</summary>
    public async Task<Result<BookingResponse>> CreateManualAsync(Guid clubAdminId, ManualBookingRequest request, CancellationToken ct)
    {
        if (request.CourtId is not { } courtId) return BookingErrors.CourtRequired;

        var court = await clubs.GetCourtAsync(courtId, ct);
        if (court is null) return BookingErrors.CourtNotFound;
        if (court.ClubOwnerUserId != clubAdminId) return BookingErrors.NotYourClub;

        var now = clock.GetUtcNow().UtcDateTime;
        if (request.StartsAt is not { } startsAt || request.EndsAt is not { } endsAt
            || endsAt <= startsAt || endsAt - startsAt > MaxManualDuration || endsAt.UtcDateTime <= now)
        {
            return BookingErrors.InvalidPeriod;
        }

        var customerName = string.IsNullOrWhiteSpace(request.CustomerName) ? null : request.CustomerName.Trim();
        if (customerName is { Length: > 120 }) return BookingErrors.InvalidCustomerName;

        var price = request.Price ?? 0m;
        if (price is < 0 or > MaxPrice || decimal.Round(price, 2) != price) return BookingErrors.InvalidPrice;

        var booking = new Booking
        {
            CourtId = courtId,
            StartsAt = startsAt.UtcDateTime,
            EndsAt = endsAt.UtcDateTime,
            Status = BookingStatus.Confirmed,
            Source = BookingSource.Manual,
            PaymentMode = PaymentMode.Offline,
            Price = price,
            CustomerName = customerName,
            PaidAtClubAt = request.PaidAtClub ? now : null,
            TotalSlots = (short)court.PlayerCapacity,
            FreeSlots = 0,
            OrganizerId = clubAdminId,
            CreatedAt = now,
        };

        return await InsertAsync(booking, ct);
    }

    /// <summary>
    /// Checks that the court takes bookings and that <paramref name="startsAt"/> is the start of one
    /// of its turns, in the future. Returns the court and the turn placed on its date.
    /// </summary>
    internal async Task<Result<(CourtInfo Court, TurnPeriod Period)>> ResolveTurnAsync(
        Guid courtId, DateTimeOffset startsAt, CancellationToken ct)
    {
        var court = await clubs.GetCourtAsync(courtId, ct);
        if (court is null || !court.ClubVerified)
        {
            return BookingErrors.CourtNotFound;
        }

        var local = CordobaTime.ToLocal(startsAt);
        var date = DateOnly.FromDateTime(local.DateTime);
        var turn = (await clubs.GetTurnsAsync(courtId, date.DayOfWeek, ct))
            .FirstOrDefault(t => t.Start == TimeOnly.FromDateTime(local.DateTime));
        if (turn is null)
        {
            return BookingErrors.NotATurn;
        }

        var period = TurnPeriod.Of(date, turn);
        if (period.StartUtc <= clock.GetUtcNow().UtcDateTime)
        {
            return BookingErrors.InThePast;
        }

        return (court, period);
    }

    /// <summary>
    /// Inserts the booking and lets PostgreSQL decide: the exclusion constraint rejects any overlap
    /// with a held or confirmed booking of the same court, even between simultaneous requests.
    /// </summary>
    internal async Task<Result<BookingResponse>> InsertAsync(Booking booking, CancellationToken ct)
    {
        // An unpaid hold that already expired must not keep the court, even before the background run.
        await holds.ReleaseExpiredAsync(booking.CourtId, ct);

        // One retry after a deadlock between simultaneous overlapping inserts (see IsDeadlock).
        for (var attempt = 1; ; attempt++)
        {
            db.Bookings.Add(booking);
            try
            {
                await db.SaveChangesAsync(ct);
                return ToResponse(booking);
            }
            catch (DbUpdateException ex) when (ex.IsExclusionViolation(BookingConstraints.NoOverlapName))
            {
                // Blocks are bookings too, so the same constraint stopped us; say which one it was.
                db.ChangeTracker.Clear();
                var blocked = await db.Bookings.AsNoTracking().AnyAsync(b =>
                    b.CourtId == booking.CourtId && b.Source == BookingSource.Block
                    && b.StartsAt < booking.EndsAt && b.EndsAt > booking.StartsAt, ct);
                return blocked ? BookingErrors.SlotBlocked : BookingErrors.SlotTaken;
            }
            catch (Exception ex) when (ex.IsDeadlock() && attempt < 3)
            {
                db.ChangeTracker.Clear();
            }
        }
    }

    /// <summary>Equal share per player, rounded up to the cent so the court is always covered.</summary>
    internal static decimal ShareOf(decimal price, int players)
        => Math.Ceiling(price / players * 100m) / 100m;

    internal static BookingResponse ToResponse(Booking b) => new(
        b.Id,
        b.CourtId,
        CordobaTime.ToLocal(b.StartsAt),
        CordobaTime.ToLocal(b.EndsAt),
        b.Status,
        b.Source,
        b.PaymentMode,
        b.Price,
        b.HoldExpiresAt is { } hold ? CordobaTime.ToLocal(hold) : null,
        b.CustomerName,
        b.IsOpenMatch);
}
