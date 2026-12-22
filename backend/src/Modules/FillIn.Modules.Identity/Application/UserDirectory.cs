using FillIn.Modules.Identity.Persistence;
using FillIn.Shared.Contracts;
using FillIn.Shared.Storage;
using Microsoft.EntityFrameworkCore;

namespace FillIn.Modules.Identity.Application;

internal sealed class UserDirectory(IdentityModuleDbContext db, IFileStorage storage) : IUserDirectory, IUserContacts
{
    public async Task<IReadOnlyDictionary<Guid, UserCard>> GetUsersAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default)
    {
        var users = await db.Users.AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, u.Name, u.PaymentAlias, u.PadelCategory, u.AvatarKey })
            .ToListAsync(cancellationToken);
        return users.ToDictionary(
            u => u.Id,
            u => new UserCard(u.Id, u.Name, u.PaymentAlias, u.PadelCategory, u.AvatarKey is null ? null : storage.GetPublicUrl(u.AvatarKey)));
    }

    public async Task<IReadOnlyDictionary<Guid, UserContact>> GetContactsAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default)
        => await db.Users.AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new UserContact(u.Id, u.Name, u.Email, u.PhoneNumber))
            .ToDictionaryAsync(u => u.Id, cancellationToken);
}
