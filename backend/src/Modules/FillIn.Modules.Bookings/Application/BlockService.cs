using FillIn.Modules.Bookings.Contracts;
using FillIn.Modules.Bookings.Domain;
using FillIn.Modules.Bookings.Persistence;
using FillIn.Shared.Contracts;
using FillIn.Shared.Persistence;
using FillIn.Shared.Results;
using Microsoft.EntityFrameworkCore;

namespace FillIn.Modules.Bookings.Application;

/// <summary>
/// A block takes a court out of booking for a period (maintenance, an event, or something the club agreed
/// by phone). It is a booking row with source "block" and no participants, so the exclusion constraint on
/// bookings (court + time range) is what stops a block from overlapping a real booking or another block,
/// even when both are created at the same instant. Club ownership comes from the Clubs module's catalog.
/// </summary>
internal sealed class BlockService(BookingsDbContext db, IClubsCatalog clubs, TimeProvider clock)
{
    public async Task<Result<BlockResponse>> CreateAsync(
        Guid clubId, Guid courtId, Guid userId, BlockRequest request, CancellationToken ct)
    {
        var court = await ManagedCourtAsync(clubId, courtId, userId, ct);
        if (!court.IsSuccess) return court.Error;

        var now = clock.GetUtcNow().UtcDateTime;
        var block = new Booking
        {
            CourtId = courtId,
            Source = BookingSource.Block,
            Status = BookingStatus.Confirmed,
            PaymentMode = PaymentMode.Offline,
            Price = 0m,
            TotalSlots = 1,
            FreeSlots = 0,
            OrganizerId = userId,
            CreatedAt = now,
        };
        var invalid = Apply(block, request);
        if (invalid is not null) return invalid;

        // An expired unpaid hold must not keep the court from being blocked.
        await db.Database.ExecuteSqlAsync(
            $"UPDATE bookings.bookings SET status = 'cancelled' WHERE court_id = {courtId} AND status = 'held' AND hold_expires_at <= {now}", ct);

        db.Bookings.Add(block);
        return await SaveAsync(block, ct);
    }

    /// <summary>Blocks of the court that end after <paramref name="from"/> and start before <paramref name="to"/>.</summary>
    public async Task<Result<IReadOnlyList<BlockResponse>>> ListAsync(
        Guid clubId, Guid courtId, Guid userId, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct)
    {
        var court = await ManagedCourtAsync(clubId, courtId, userId, ct);
        if (!court.IsSuccess) return court.Error;

        var start = (from ?? clock.GetUtcNow()).UtcDateTime;
        var end = (to ?? clock.GetUtcNow().AddDays(90)).UtcDateTime;
        var blocks = await db.Bookings.AsNoTracking()
            .Where(b => b.CourtId == courtId && b.Source == BookingSource.Block && b.EndsAt > start && b.StartsAt < end)
            .OrderBy(b => b.StartsAt)
            .ToListAsync(ct);
        return blocks.Select(ToResponse).ToList();
    }

    public async Task<Result<BlockResponse>> UpdateAsync(
        Guid clubId, Guid courtId, Guid blockId, Guid userId, BlockRequest request, CancellationToken ct)
    {
        var block = await ManagedBlockAsync(clubId, courtId, blockId, userId, ct);
        if (!block.IsSuccess) return block.Error;

        var invalid = Apply(block.Value, request);
        return invalid ?? await SaveAsync(block.Value, ct);
    }

    public async Task<Result> DeleteAsync(Guid clubId, Guid courtId, Guid blockId, Guid userId, CancellationToken ct)
    {
        var block = await ManagedBlockAsync(clubId, courtId, blockId, userId, ct);
        if (!block.IsSuccess) return block.Error;

        db.Bookings.Remove(block.Value);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    private async Task<Result<CourtInfo>> ManagedCourtAsync(Guid clubId, Guid courtId, Guid userId, CancellationToken ct)
    {
        var court = await clubs.GetCourtAsync(courtId, ct);
        if (court is null || court.ClubId != clubId) return BookingErrors.CourtNotFound;
        return court.ClubOwnerUserId == userId ? court : BookingErrors.NotYourClub;
    }

    private async Task<Result<Booking>> ManagedBlockAsync(Guid clubId, Guid courtId, Guid blockId, Guid userId, CancellationToken ct)
    {
        var court = await ManagedCourtAsync(clubId, courtId, userId, ct);
        if (!court.IsSuccess) return court.Error;

        var block = await db.Bookings.SingleOrDefaultAsync(
            b => b.Id == blockId && b.CourtId == courtId && b.Source == BookingSource.Block, ct);
        return block is null ? BookingErrors.BlockNotFound : block;
    }

    private async Task<Result<BlockResponse>> SaveAsync(Booking block, CancellationToken ct)
    {
        // The same deadlock retry as bookings: see BookingService.InsertAsync.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await db.SaveChangesAsync(ct);
                return ToResponse(block);
            }
            catch (DbUpdateException ex) when (ex.IsExclusionViolation(BookingConstraints.NoOverlapName))
            {
                db.ChangeTracker.Clear();
                return BookingErrors.BlockOverlaps;
            }
            catch (Exception ex) when (ex.IsDeadlock() && attempt < 3)
            {
                // The failed row is still tracked as pending: save it again.
            }
        }
    }

    private Error? Apply(Booking block, BlockRequest request)
    {
        if (request.StartsAt is not { } startsAt || request.EndsAt is not { } endsAt
            || endsAt <= startsAt || endsAt <= clock.GetUtcNow())
        {
            return BookingErrors.InvalidBlockPeriod;
        }

        if (request.Reason is not { } reason || !Enum.IsDefined(reason))
        {
            return BookingErrors.BlockReasonRequired;
        }

        block.StartsAt = startsAt.UtcDateTime;
        block.EndsAt = endsAt.UtcDateTime;
        block.BlockReason = reason;
        return null;
    }

    private static BlockResponse ToResponse(Booking block)
        => new(block.Id, block.CourtId, block.StartsAt, block.EndsAt, block.BlockReason!.Value);
}
