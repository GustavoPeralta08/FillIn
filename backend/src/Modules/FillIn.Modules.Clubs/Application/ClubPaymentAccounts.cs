using FillIn.Modules.Clubs.Persistence;
using FillIn.Shared.Contracts;
using Microsoft.EntityFrameworkCore;

namespace FillIn.Modules.Clubs.Application;

internal sealed class ClubPaymentAccounts(ClubsDbContext db) : IClubPaymentAccounts
{
    public async Task<ClubPaymentInfo?> GetClubAsync(Guid clubId, CancellationToken cancellationToken = default)
        => await db.Clubs.AsNoTracking()
            .Where(c => c.Id == clubId && c.ArchivedAt == null)
            .Select(c => new ClubPaymentInfo(c.Id, c.OwnerUserId, c.Name, c.MpAccountConnected))
            .SingleOrDefaultAsync(cancellationToken);

    public Task SetMercadoPagoConnectedAsync(Guid clubId, bool connected, CancellationToken cancellationToken = default)
        => db.Clubs
            .Where(c => c.Id == clubId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.MpAccountConnected, connected), cancellationToken);
}
