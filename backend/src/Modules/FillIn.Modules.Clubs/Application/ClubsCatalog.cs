using FillIn.Shared.Storage;
using FillIn.Modules.Clubs.Domain;
using FillIn.Modules.Clubs.Persistence;
using FillIn.Shared;
using FillIn.Shared.Contracts;
using FillIn.Shared.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FillIn.Modules.Clubs.Application;

internal sealed class ClubsCatalog(ClubsDbContext db, IFileStorage storage) : IClubsCatalog
{
    public async Task<CourtInfo?> GetCourtAsync(Guid courtId, CancellationToken cancellationToken = default)
    {
        var court = await ActiveCourts()
            .Where(c => c.Id == courtId)
            .Select(c => new { c.Id, c.ClubId, c.Club!.OwnerUserId, c.Club.Status, c.Sport, c.Format, c.Club.DepositPercentage, c.Club.CancellationNoticeHours, c.Club.RequiresOnlinePayment })
            .SingleOrDefaultAsync(cancellationToken);

        return court is null
            ? null
            : new CourtInfo(court.Id, court.ClubId, court.OwnerUserId, court.Status == ClubStatus.Verified,
                court.Sport, PlayerCapacity(court.Sport, court.Format),
                court.DepositPercentage, court.CancellationNoticeHours, court.RequiresOnlinePayment);
    }

    public async Task<IReadOnlyList<CourtSummary>> GetCourtSummariesAsync(
        IReadOnlyCollection<Guid> courtIds, CancellationToken cancellationToken = default)
        => await SummarizeAsync(ActiveCourts().Where(c => courtIds.Contains(c.Id)), cancellationToken);

    public async Task<IReadOnlyList<CourtSummary>> FindBookableCourtsAsync(
        Sport? sport, Guid? clubId, CancellationToken cancellationToken = default)
    {
        var courts = ActiveCourts().Where(c => c.Club!.Status == ClubStatus.Verified);
        if (sport is { } s) courts = courts.Where(c => c.Sport == s);
        if (clubId is { } id) courts = courts.Where(c => c.ClubId == id);

        return await SummarizeAsync(courts.OrderBy(c => c.Club!.Name).ThenBy(c => c.Name), cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<CourtTurn>>> GetTurnsByCourtAsync(
        IReadOnlyCollection<Guid> courtIds, DayOfWeek weekday, CancellationToken cancellationToken = default)
    {
        var slots = await db.PriceSlots.AsNoTracking()
            .Where(p => courtIds.Contains(p.CourtId) && p.Weekday == weekday)
            .OrderBy(p => p.StartTime)
            .Select(p => new { p.CourtId, Turn = new CourtTurn(p.StartTime, p.EndTime, p.Price) })
            .ToListAsync(cancellationToken);

        return slots
            .GroupBy(s => s.CourtId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<CourtTurn>)g.Select(s => s.Turn).ToList());
    }

    public async Task<IReadOnlyList<CourtTurn>> GetTurnsAsync(
        Guid courtId, DayOfWeek weekday, CancellationToken cancellationToken = default)
        => await db.PriceSlots.AsNoTracking()
            .Where(p => p.CourtId == courtId && p.Weekday == weekday)
            .OrderBy(p => p.StartTime)
            .Select(p => new CourtTurn(p.StartTime, p.EndTime, p.Price))
            .ToListAsync(cancellationToken);

    public async Task<ClubCourts?> GetClubCourtsAsync(Guid clubId, CancellationToken cancellationToken = default)
    {
        var owner = await db.Clubs.AsNoTracking()
            .Where(c => c.Id == clubId && c.ArchivedAt == null)
            .Select(c => (Guid?)c.OwnerUserId)
            .SingleOrDefaultAsync(cancellationToken);
        if (owner is null) return null;

        var courts = await SummarizeAsync(ActiveCourts().Where(c => c.ClubId == clubId).OrderBy(c => c.Name), cancellationToken);
        return new ClubCourts(clubId, owner.Value, courts);
    }

    /// <summary>Court summaries in the order of <paramref name="courts"/>, with their photo URLs (cover first).</summary>
    private async Task<List<CourtSummary>> SummarizeAsync(IQueryable<Court> courts, CancellationToken cancellationToken)
    {
        var rows = await courts.Select(c => new
        {
            c.Id, c.Name, c.Sport, c.Format, c.Indoor, c.ClubId,
            ClubName = c.Club!.Name, c.Club.Area, c.Club.Address,
            Verified = c.Club.Status == ClubStatus.Verified,
            ImageKeys = c.Images.OrderBy(i => i.Position).ThenBy(i => i.Id).Select(i => i.StorageKey).ToList(),
        }).ToListAsync(cancellationToken);

        return rows.Select(r => new CourtSummary(
            r.Id, r.Name, r.Sport, r.Format, r.Indoor, r.ClubId, r.ClubName, r.Area, r.Address, r.Verified,
            r.ImageKeys.Select(storage.GetPublicUrl).ToList())).ToList();
    }

    private IQueryable<Court> ActiveCourts()
        => db.Courts.AsNoTracking().Where(c => c.ArchivedAt == null && c.Club!.ArchivedAt == null);

    private static int PlayerCapacity(Sport sport, FootballFormat? format) => (sport, format) switch
    {
        (Sport.Padel, _) => 4,
        (_, FootballFormat.F5) => 10,
        (_, FootballFormat.F7) => 14,
        _ => 22,
    };
}
