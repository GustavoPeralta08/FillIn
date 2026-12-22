namespace FillIn.Shared.Contracts;

/// <summary>Implemented by the Identity module: lets other modules grant a role without touching its tables.</summary>
public interface IUserRoleAssigner
{
    /// <summary>Adds the role if the user doesn't have it yet. Takes effect in the next access token.</summary>
    Task EnsureRoleAsync(Guid userId, string role, CancellationToken cancellationToken = default);
}
