using FillIn.Modules.Identity.Contracts;
using FillIn.Modules.Identity.Domain;
using FillIn.Modules.Identity.Options;
using FillIn.Modules.Identity.Persistence;
using FillIn.Shared.Results;
using FillIn.Shared.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;

namespace FillIn.Modules.Identity.Application;

internal sealed class AuthService(
    IdentityModuleDbContext db,
    FillIn.Shared.Contracts.INotificationSender sms,
    UserManager<User> userManager,
    SignInManager<User> signInManager,
    TokenService tokens,
    TwoFactorService twoFactor,
    IOptions<AuthThrottlingOptions> throttling,
    TimeProvider clock)
{
    public async Task<Result<AuthTokensResponse>> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        var name = request.Name?.Trim();
        if (name is null || name.Length is < 2 or > 120)
        {
            return IdentityErrors.InvalidName;
        }

        var email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim();
        string? phone = null;
        if (!string.IsNullOrWhiteSpace(request.Phone) && !ContactValidation.TryNormalizePhone(request.Phone, out phone))
        {
            return IdentityErrors.InvalidPhone;
        }

        if (email is null && phone is null)
        {
            return sms.IsAvailable ? IdentityErrors.EmailOrPhoneRequired : IdentityErrors.EmailRequired;
        }

        // Without SMS a phone can't be verified (nor receive a reset link): email is how the account is verified.
        if (email is null && !sms.IsAvailable)
        {
            return IdentityErrors.EmailRequired;
        }

        if (email is not null && !ContactValidation.IsValidEmail(email))
        {
            return IdentityErrors.InvalidEmail;
        }

        if (email is not null && await userManager.FindByEmailAsync(email) is not null)
        {
            return IdentityErrors.EmailTaken;
        }

        if (phone is not null && await userManager.Users.AnyAsync(u => u.PhoneNumber == phone, ct))
        {
            return IdentityErrors.PhoneTaken;
        }

        var user = new User
        {
            Name = name,
            Email = email,
            PhoneNumber = phone,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };

        // User and role are saved together or not at all.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            var created = await userManager.CreateAsync(user, request.Password ?? string.Empty);
            if (!created.Succeeded)
            {
                return IdentityErrors.FromIdentity(created);
            }

            var roleAdded = await userManager.AddToRoleAsync(user, RoleNames.Player);
            if (!roleAdded.Succeeded)
            {
                return IdentityErrors.FromIdentity(roleAdded);
            }
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg)
        {
            // Lost a race with another registration using the same email or phone.
            return pg.ConstraintName == "ux_users_phone" ? IdentityErrors.PhoneTaken : IdentityErrors.EmailTaken;
        }

        var issued = await tokens.IssueAsync(user, ct);
        await transaction.CommitAsync(ct);
        return issued;
    }

    public async Task<Result<LoginOutcome>> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var user = await FindByIdentifierAsync(request.Identifier, ct);
        if (user is null)
        {
            return IdentityErrors.InvalidCredentials;
        }

        // Counts failures and locks the account after AuthThrottling:MaxFailedLoginAttempts.
        var result = await signInManager.CheckPasswordSignInAsync(user, request.Password ?? string.Empty, lockoutOnFailure: true);
        if (result.IsLockedOut)
        {
            return IdentityErrors.LockedOut(throttling.Value.LockoutDuration);
        }

        if (!result.Succeeded)
        {
            return IdentityErrors.InvalidCredentials;
        }

        // Player app: never a 2FA step. The session is player-only: it can't use club or admin roles, which need 2FA.
        if (request.App == SignInApp.Player)
        {
            return new LoginOutcome(await tokens.IssueAsync(user, ct, includesTwoFactorRoles: false), null);
        }

        // Club panel: accounts with 2FA, and every club_admin / platform_admin, need a second step first.
        if (await twoFactor.ChallengeIfNeededAsync(user) is { } challenge)
        {
            return new LoginOutcome(null, challenge);
        }

        return new LoginOutcome(await tokens.IssueAsync(user, ct), null);
    }

    internal async Task<User?> FindByIdentifierAsync(string? identifier, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(identifier))
        {
            return null;
        }

        identifier = identifier.Trim();
        if (identifier.Contains('@'))
        {
            return await userManager.FindByEmailAsync(identifier);
        }

        return ContactValidation.TryNormalizePhone(identifier, out var phone)
            ? await userManager.Users.SingleOrDefaultAsync(u => u.PhoneNumber == phone, ct)
            : null;
    }
}

/// <summary>Either the session, or the challenge that must be completed first (exactly one is set).</summary>
internal sealed record LoginOutcome(AuthTokensResponse? Tokens, TwoFactorChallengeResponse? Challenge);
