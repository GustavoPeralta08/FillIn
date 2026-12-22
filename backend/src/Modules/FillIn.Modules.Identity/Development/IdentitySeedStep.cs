using FillIn.Modules.Identity.Domain;
using FillIn.Shared.Development;
using FillIn.Shared.Security;
using Microsoft.AspNetCore.Identity;

namespace FillIn.Modules.Identity.Development;

/// <summary>DEVELOPMENT ONLY. The sample accounts: a club owner and a player, both already verified.</summary>
internal sealed class IdentitySeedStep(UserManager<User> users, TimeProvider clock) : IDevelopmentSeedStep
{
    public const string ClubOwnerEmail = "club.demo@fillin.local";
    public const string PlayerEmail = "jugador.demo@fillin.local";

    public int Order => 10;

    public async Task RunAsync(DevelopmentSeedContext context, CancellationToken ct)
    {
        var owner = await EnsureUserAsync(ClubOwnerEmail, "+5493510000101", "Dueño Club Demo", context.Password);
        var player = await EnsureUserAsync(PlayerEmail, "+5493510000102", "Jugador Demo", context.Password);
        context.ClubOwnerUserId = owner.Id;
        context.PlayerUserId = player.Id;
        context.Summary.Add($"Club (panel, http://localhost:4300): {ClubOwnerEmail} / {context.Password}");
        context.Summary.Add($"Jugador (app, http://localhost:4200): {PlayerEmail} / {context.Password}");
    }

    private async Task<User> EnsureUserAsync(string email, string phone, string name, string password)
    {
        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            user = new User
            {
                Name = name,
                Email = email,
                EmailConfirmed = true,
                PhoneNumber = phone,
                PhoneNumberConfirmed = true,
                CreatedAt = clock.GetUtcNow().UtcDateTime,
            };
            Check(await users.CreateAsync(user, password), email);
        }
        else
        {
            // Re-running the seed resets the password, so the documented one always works.
            var token = await users.GeneratePasswordResetTokenAsync(user);
            Check(await users.ResetPasswordAsync(user, token, password), email);
        }

        if (!await users.IsInRoleAsync(user, RoleNames.Player))
        {
            Check(await users.AddToRoleAsync(user, RoleNames.Player), email);
        }

        return user;
    }

    private static void Check(IdentityResult result, string email)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException($"Seeding {email} failed: {string.Join("; ", result.Errors.Select(e => e.Description))}");
        }
    }
}
