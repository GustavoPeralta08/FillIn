using FillIn.Modules.Clubs.Domain;
using FillIn.Modules.Clubs.Persistence;
using FillIn.Shared.Results;
using Microsoft.EntityFrameworkCore;

namespace FillIn.Modules.Clubs.Application;

/// <summary>
/// The single place that decides whether a user may manage a club: only its owner can.
/// Every service loads clubs and courts through here, so no endpoint can skip the check.
/// </summary>
internal sealed class ClubAccess(ClubsDbContext db)
{
    public async Task<Result<Club>> GetManagedClubAsync(Guid clubId, Guid userId, CancellationToken ct)
    {
        var club = await db.Clubs.SingleOrDefaultAsync(c => c.Id == clubId && c.ArchivedAt == null, ct);
        if (club is null)
        {
            return ClubErrors.ClubNotFound;
        }

        return club.OwnerUserId == userId ? club : ClubErrors.NotYourClub;
    }

    public async Task<Result<Court>> GetManagedCourtAsync(Guid clubId, Guid courtId, Guid userId, CancellationToken ct)
    {
        var club = await GetManagedClubAsync(clubId, userId, ct);
        if (!club.IsSuccess)
        {
            return club.Error;
        }

        var court = await db.Courts.SingleOrDefaultAsync(
            c => c.Id == courtId && c.ClubId == clubId && c.ArchivedAt == null, ct);
        return court is null ? ClubErrors.CourtNotFound : court;
    }
}
