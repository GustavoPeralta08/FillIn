using FillIn.Modules.Clubs.Contracts;
using FillIn.Modules.Clubs.Domain;
using FillIn.Modules.Clubs.Persistence;
using FillIn.Shared;
using FillIn.Shared.Storage;
using Microsoft.EntityFrameworkCore;

namespace FillIn.Modules.Clubs.Application;

/// <summary>Public list of the clubs players can book at (verified, with at least one active court).</summary>
internal sealed class ClubDirectory(ClubsDbContext db, IFileStorage storage)
{
    public async Task<IReadOnlyList<ClubDirectoryEntry>> ListAsync(Sport? sport, CancellationToken ct)
    {
        var clubs = await db.Clubs.AsNoTracking()
            .Where(c => c.ArchivedAt == null && c.Status == ClubStatus.Verified)
            .Select(c => new
            {
                c.Id,
                c.Name,
                c.Area,
                Sports = c.Courts.Where(court => court.ArchivedAt == null).Select(court => court.Sport).Distinct().ToList(),
            })
            .OrderBy(c => c.Name)
            .ToListAsync(ct);

        return clubs
            .Where(c => c.Sports.Count > 0 && (sport is null || c.Sports.Contains(sport.Value)))
            .Select(c => new ClubDirectoryEntry(c.Id, c.Name, c.Area, c.Sports.Order().ToList()))
            .ToList();
    }

    /// <summary>One court with its club and photos, or null when it doesn't exist, is archived or its club isn't verified.</summary>
    public async Task<CourtDetailResponse?> GetCourtAsync(Guid courtId, CancellationToken ct)
    {
        var court = await db.Courts.AsNoTracking()
            .Include(c => c.Images)
            .Include(c => c.Club)
            .SingleOrDefaultAsync(c => c.Id == courtId && c.ArchivedAt == null
                && c.Club!.ArchivedAt == null && c.Club.Status == ClubStatus.Verified, ct);
        if (court is null) return null;

        return new CourtDetailResponse(
            court.Id, court.Name, court.Sport, court.Format, court.Indoor,
            new CourtDetailClub(court.Club!.Id, court.Club.Name, court.Club.Area, court.Club.Address),
            court.Images.OrderBy(i => i.Position).ThenBy(i => i.Id)
                .Select(i => new CourtImageResponse(i.Id, storage.GetPublicUrl(i.StorageKey))).ToList());
    }
}
