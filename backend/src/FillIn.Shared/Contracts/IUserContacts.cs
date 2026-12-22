namespace FillIn.Shared.Contracts;

/// <summary>
/// Implemented by the Identity module: how to reach a user (email and phone). Only for back-office screens that
/// need it (the FillIn admin reviewing a club); players never see other users' contact data.
/// </summary>
public interface IUserContacts
{
    Task<IReadOnlyDictionary<Guid, UserContact>> GetContactsAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default);
}

public sealed record UserContact(Guid Id, string Name, string? Email, string? Phone);
