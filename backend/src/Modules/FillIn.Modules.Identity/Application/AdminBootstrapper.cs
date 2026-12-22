using FillIn.Modules.Identity.Domain;
using FillIn.Modules.Identity.Options;
using FillIn.Shared.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Identity.Application;

/// <summary>
/// At startup (after the migrations): grants platform_admin to the accounts in Admin:BootstrapEmails and, in
/// Development, creates the Admin:DevAccount login. Never removes the role from anyone.
/// </summary>
internal sealed class AdminBootstrapper(
    IServiceScopeFactory scopes,
    IOptions<AdminBootstrapOptions> options,
    IHostEnvironment environment,
    TimeProvider clock,
    ILogger<AdminBootstrapper> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var dev = settings.DevAccount;
        var seedDevAccount = environment.IsDevelopment() && !string.IsNullOrWhiteSpace(dev.Email) && !string.IsNullOrWhiteSpace(dev.Password);
        if (settings.BootstrapEmails.Length == 0 && !seedDevAccount) return;

        await using var scope = scopes.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();

        if (seedDevAccount)
        {
            await EnsureDevAccountAsync(users, dev.Email!.Trim(), dev.Password!, dev.Name);
        }

        foreach (var email in settings.BootstrapEmails.Where(e => !string.IsNullOrWhiteSpace(e)).Select(e => e.Trim()))
        {
            var user = await users.FindByEmailAsync(email);
            if (user is null)
            {
                logger.LogWarning("Admin:BootstrapEmails has {Email}, but no account uses it yet: sign up first, then restart.", email);
                continue;
            }
            await GrantAsync(users, user);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private async Task EnsureDevAccountAsync(UserManager<User> users, string email, string password, string name)
    {
        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            user = new User { Name = name, Email = email, EmailConfirmed = true, CreatedAt = clock.GetUtcNow().UtcDateTime };
            var created = await users.CreateAsync(user, password);
            if (!created.Succeeded)
            {
                logger.LogError("Could not create the dev admin {Email}: {Errors}", email, string.Join("; ", created.Errors.Select(e => e.Description)));
                return;
            }
            logger.LogInformation("Dev admin account created: {Email}", email);
        }
        else if (!await users.CheckPasswordAsync(user, password))
        {
            // The secret changed: keep the account usable with the configured password.
            await users.RemovePasswordAsync(user);
            await users.AddPasswordAsync(user, password);
        }

        await GrantAsync(users, user);
    }

    private async Task GrantAsync(UserManager<User> users, User user)
    {
        if (await users.IsInRoleAsync(user, RoleNames.PlatformAdmin)) return;
        var added = await users.AddToRoleAsync(user, RoleNames.PlatformAdmin);
        if (added.Succeeded)
            logger.LogInformation("Granted {Role} to {Email}", RoleNames.PlatformAdmin, user.Email);
        else
            logger.LogError("Could not grant {Role} to {Email}: {Errors}", RoleNames.PlatformAdmin, user.Email, string.Join("; ", added.Errors.Select(e => e.Description)));
    }
}
