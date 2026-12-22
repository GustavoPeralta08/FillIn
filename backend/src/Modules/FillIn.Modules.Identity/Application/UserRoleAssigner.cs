using FillIn.Modules.Identity.Domain;
using FillIn.Shared.Contracts;
using Microsoft.AspNetCore.Identity;

namespace FillIn.Modules.Identity.Application;

internal sealed class UserRoleAssigner(UserManager<User> userManager) : IUserRoleAssigner
{
    public async Task EnsureRoleAsync(Guid userId, string role, CancellationToken cancellationToken = default)
    {
        var user = await userManager.FindByIdAsync(userId.ToString())
            ?? throw new InvalidOperationException($"User {userId} does not exist.");

        if (await userManager.IsInRoleAsync(user, role))
        {
            return;
        }

        var result = await userManager.AddToRoleAsync(user, role);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not add role '{role}' to user {userId}: {string.Join(", ", result.Errors.Select(e => e.Code))}");
        }
    }
}
