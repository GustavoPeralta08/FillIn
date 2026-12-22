namespace FillIn.Shared.Contracts;

/// <summary>
/// Implemented by the Identity module: what other players may see about a user (name, profile photo and the
/// payment alias they chose to share), without reading Identity's tables.
/// </summary>
public interface IUserDirectory
{
    /// <summary>The users that exist among <paramref name="userIds"/>, by id.</summary>
    Task<IReadOnlyDictionary<Guid, UserCard>> GetUsersAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default);
}

/// <param name="PaymentAlias">Mercado Pago alias or CBU/CVU; null when they didn't set one.</param>
/// <param name="PadelCategory">Their padel level; null until they choose one (needed for padel open matches).</param>
/// <param name="AvatarUrl">Their profile photo's URL; null shows the placeholder.</param>
public sealed record UserCard(Guid Id, string Name, string? PaymentAlias, PadelCategory? PadelCategory, string? AvatarUrl = null);
