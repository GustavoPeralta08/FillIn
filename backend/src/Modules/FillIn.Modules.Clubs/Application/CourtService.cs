using FillIn.Shared;
using FillIn.Modules.Clubs.Contracts;
using FillIn.Modules.Clubs.Domain;
using FillIn.Modules.Clubs.Persistence;
using FillIn.Shared.Persistence;
using FillIn.Shared.Results;
using FillIn.Shared.Storage;
using Microsoft.EntityFrameworkCore;

namespace FillIn.Modules.Clubs.Application;

internal sealed class CourtService(ClubsDbContext db, ClubAccess access, IFileStorage storage, TimeProvider clock)
{
    public async Task<Result<CourtResponse>> CreateAsync(Guid clubId, Guid userId, CourtRequest request, CancellationToken ct)
    {
        var club = await access.GetManagedClubAsync(clubId, userId, ct);
        if (!club.IsSuccess)
        {
            return club.Error;
        }

        var court = new Court { ClubId = clubId, Name = string.Empty };
        var invalid = Apply(court, request);
        if (invalid is not null)
        {
            return invalid;
        }

        db.Courts.Add(court);
        return await SaveAsync(court, ct);
    }

    public async Task<Result<IReadOnlyList<CourtResponse>>> ListAsync(Guid clubId, Guid userId, CancellationToken ct)
    {
        var club = await access.GetManagedClubAsync(clubId, userId, ct);
        if (!club.IsSuccess)
        {
            return club.Error;
        }

        var courts = await db.Courts
            .AsNoTracking()
            .Include(c => c.Images)
            .Where(c => c.ClubId == clubId && c.ArchivedAt == null)
            .OrderBy(c => c.Name)
            .ToListAsync(ct);
        return courts.Select(ToResponse).ToList();
    }

    public async Task<Result<CourtResponse>> UpdateAsync(
        Guid clubId, Guid courtId, Guid userId, CourtRequest request, CancellationToken ct)
    {
        var court = await access.GetManagedCourtAsync(clubId, courtId, userId, ct);
        if (!court.IsSuccess)
        {
            return court.Error;
        }

        await db.Entry(court.Value).Collection(c => c.Images).LoadAsync(ct);
        var invalid = Apply(court.Value, request);
        return invalid ?? await SaveAsync(court.Value, ct);
    }

    /// <summary>Soft delete. Its price slots stay, for history.</summary>
    public async Task<Result> ArchiveAsync(Guid clubId, Guid courtId, Guid userId, CancellationToken ct)
    {
        var court = await access.GetManagedCourtAsync(clubId, courtId, userId, ct);
        if (!court.IsSuccess)
        {
            return court.Error;
        }

        // TODO (Bookings step): refuse, or cancel and refund, when the court has future bookings.
        court.Value.ArchivedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    private async Task<Result<CourtResponse>> SaveAsync(Court court, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation(ClubsConstraints.UniqueActiveCourtName))
        {
            return ClubErrors.CourtNameTaken;
        }

        return ToResponse(court);
    }

    private static Error? Apply(Court court, CourtRequest request)
    {
        var name = request.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 60) return ClubErrors.InvalidCourtName;
        if (request.Sport is not { } sport) return ClubErrors.SportRequired;
        var formatIsValid = sport == Sport.Padel ? request.Format is null : request.Format is not null;
        if (!formatIsValid) return ClubErrors.InvalidCourtFormat;

        court.Name = name;
        court.Sport = sport;
        court.Format = request.Format;
        court.Indoor = request.Indoor ?? false;
        return null;
    }

    private CourtResponse ToResponse(Court court)
        => new(court.Id, court.ClubId, court.Name, court.Sport, court.Format, court.Indoor,
            court.Images.OrderBy(i => i.Position).ThenBy(i => i.Id)
                .Select(i => new CourtImageResponse(i.Id, storage.GetPublicUrl(i.StorageKey))).ToList());
}
