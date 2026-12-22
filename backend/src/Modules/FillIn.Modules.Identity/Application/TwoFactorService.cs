using System.Security.Cryptography;
using System.Text.RegularExpressions;
using FillIn.Modules.Identity.Contracts;
using FillIn.Modules.Identity.Domain;
using FillIn.Modules.Identity.Options;
using FillIn.Shared.Results;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Identity.Application;

/// <summary>
/// Two-step login with TOTP (any authenticator app) on top of ASP.NET Core Identity's authenticator support.
/// Optional for players; club_admin and platform_admin (Auth:TwoFactor:RequiredRoles) can't finish logging in without it.
/// </summary>
/// <remarks>
/// After a correct password the API doesn't issue tokens: it answers with a short-lived <em>challenge</em> (an encrypted,
/// expiring "purpose:userId" made with Data Protection, so it needs no table and nobody can forge it). The challenge
/// either asks for the code ("login") or, for a required role without 2FA, lets the user enroll first ("setup").
/// Wrong codes count as failed logins, so the same lockout that protects passwords protects the codes.
/// </remarks>
internal sealed partial class TwoFactorService(
    UserManager<User> userManager,
    IDataProtectionProvider dataProtection,
    TokenService tokens,
    IOptions<TwoFactorOptions> options,
    IOptions<AuthThrottlingOptions> throttling,
    TimeProvider clock)
{
    private const string LoginPurpose = "login";
    private const string SetupPurpose = "setup";

    private readonly TwoFactorOptions _options = options.Value;
    private readonly ITimeLimitedDataProtector _challenges = dataProtection
        .CreateProtector("FillIn.Identity.TwoFactorChallenge.v1")
        .ToTimeLimitedDataProtector();

    public async Task<bool> IsRequiredAsync(User user)
        => (await userManager.GetRolesAsync(user)).Intersect(_options.RequiredRoles).Any();

    /// <summary>Called after a correct password: what, if anything, must happen before tokens are issued.</summary>
    public async Task<TwoFactorChallengeResponse?> ChallengeIfNeededAsync(User user)
    {
        if (user.TwoFactorEnabled) return NewChallenge(user, LoginPurpose, setupRequired: false);
        if (await IsRequiredAsync(user)) return NewChallenge(user, SetupPurpose, setupRequired: true);
        return null;
    }

    /// <summary>Step 2 of logging in: the authenticator (or a recovery) code.</summary>
    public async Task<Result<AuthTokensResponse>> LoginAsync(TwoFactorLoginRequest request, CancellationToken ct)
    {
        var user = await ReadChallengeAsync(request.ChallengeToken, LoginPurpose);
        if (user is null || !user.TwoFactorEnabled) return IdentityErrors.InvalidTwoFactorChallenge;
        if (await userManager.IsLockedOutAsync(user)) return IdentityErrors.LockedOut(throttling.Value.LockoutDuration);

        if (!await VerifyCodeAsync(user, request.Code, request.RecoveryCode))
        {
            await userManager.AccessFailedAsync(user);
            return await userManager.IsLockedOutAsync(user)
                ? IdentityErrors.LockedOut(throttling.Value.LockoutDuration)
                : IdentityErrors.InvalidTwoFactorCode;
        }

        await userManager.ResetAccessFailedCountAsync(user);
        return await tokens.IssueAsync(user, ct);
    }

    /// <summary>
    /// DEVELOPMENT ONLY (its endpoint is mapped only in Development): finishes a waiting login, either kind of challenge,
    /// without the code or the enrollment. The password was still checked, since the challenge only comes after it.
    /// </summary>
    public async Task<Result<AuthTokensResponse>> SkipInDevelopmentAsync(string? challengeToken, CancellationToken ct)
    {
        var user = await ReadChallengeAsync(challengeToken, LoginPurpose) ?? await ReadChallengeAsync(challengeToken, SetupPurpose);
        if (user is null) return IdentityErrors.InvalidTwoFactorChallenge;
        return await tokens.IssueAsync(user, ct);
    }

    public async Task<Result<TwoFactorStatusResponse>> StatusAsync(Guid userId)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null) return IdentityErrors.UserNotFound;
        return new TwoFactorStatusResponse(
            user.TwoFactorEnabled, await IsRequiredAsync(user), user.TwoFactorEnabled ? await userManager.CountRecoveryCodesAsync(user) : 0);
    }

    /// <summary>Creates the shared secret for the authenticator app. Calling it again starts over (until it is enabled).</summary>
    public async Task<Result<TwoFactorSetupResponse>> SetupAsync(Guid? userId, TwoFactorSetupRequest request, CancellationToken ct)
    {
        var resolved = await ResolveAsync(userId, request.ChallengeToken);
        if (!resolved.IsSuccess) return resolved.Error;
        var (user, _) = resolved.Value;
        if (user.TwoFactorEnabled) return IdentityErrors.TwoFactorAlreadyEnabled;

        await userManager.ResetAuthenticatorKeyAsync(user);
        var key = (await userManager.GetAuthenticatorKeyAsync(user))!;
        var label = user.Email ?? user.PhoneNumber ?? user.Name;
        var issuer = Uri.EscapeDataString(_options.Issuer);
        return new TwoFactorSetupResponse(
            string.Join(' ', Chunk(key.ToLowerInvariant(), 4)),
            $"otpauth://totp/{issuer}:{Uri.EscapeDataString(label)}?secret={key}&issuer={issuer}&digits=6");
    }

    /// <summary>Confirms the app works (a correct code), turns 2FA on and returns the recovery codes, once.</summary>
    public async Task<Result<TwoFactorEnabledResponse>> EnableAsync(Guid? userId, TwoFactorEnableRequest request, CancellationToken ct)
    {
        var resolved = await ResolveAsync(userId, request.ChallengeToken);
        if (!resolved.IsSuccess) return resolved.Error;
        var (user, viaChallenge) = resolved.Value;
        if (user.TwoFactorEnabled) return IdentityErrors.TwoFactorAlreadyEnabled;
        if (await userManager.GetAuthenticatorKeyAsync(user) is null) return IdentityErrors.TwoFactorSetupNotStarted;
        if (!await VerifyAuthenticatorAsync(user, request.Code)) return IdentityErrors.InvalidTwoFactorCode;

        await userManager.SetTwoFactorEnabledAsync(user, true);
        var codes = await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, _options.RecoveryCodeCount) ?? [];

        // Enabling it while logging in finishes that login; from the settings screen the session already exists.
        var session = viaChallenge ? await tokens.IssueAsync(user, ct) : null;
        return new TwoFactorEnabledResponse(codes.ToList(), session);
    }

    /// <summary>Players only. Needs the password and a current code, so a stolen session can't switch it off.</summary>
    public async Task<Result> DisableAsync(Guid userId, TwoFactorDisableRequest request, CancellationToken ct)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null) return IdentityErrors.UserNotFound;
        if (!user.TwoFactorEnabled) return IdentityErrors.TwoFactorNotEnabled;
        if (await IsRequiredAsync(user)) return IdentityErrors.TwoFactorRequiredForRole;
        if (!await userManager.CheckPasswordAsync(user, request.Password ?? string.Empty)) return IdentityErrors.InvalidCredentials;
        if (!await VerifyCodeAsync(user, request.Code, request.RecoveryCode)) return IdentityErrors.InvalidTwoFactorCode;

        await userManager.SetTwoFactorEnabledAsync(user, false);
        await userManager.ResetAuthenticatorKeyAsync(user);   // the old secret must not work if 2FA is enabled again
        return Result.Success();
    }

    private TwoFactorChallengeResponse NewChallenge(User user, string purpose, bool setupRequired)
    {
        var token = _challenges.Protect($"{purpose}:{user.Id:N}", _options.ChallengeLifetime);
        return new TwoFactorChallengeResponse(setupRequired, token, clock.GetUtcNow().UtcDateTime + _options.ChallengeLifetime);
    }

    private async Task<User?> ReadChallengeAsync(string? token, string purpose)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        try
        {
            var parts = _challenges.Unprotect(token).Split(':');
            return parts.Length == 2 && parts[0] == purpose && Guid.TryParseExact(parts[1], "N", out var id)
                ? await userManager.FindByIdAsync(id.ToString())
                : null;
        }
        catch (CryptographicException)
        {
            return null;   // tampered or expired
        }
    }

    /// <summary>The user of a setup call: from the "setup" challenge (logging in) or from the signed-in session.</summary>
    private async Task<Result<(User User, bool ViaChallenge)>> ResolveAsync(Guid? userId, string? challengeToken)
    {
        if (!string.IsNullOrWhiteSpace(challengeToken))
        {
            var fromChallenge = await ReadChallengeAsync(challengeToken, SetupPurpose);
            if (fromChallenge is null) return IdentityErrors.InvalidTwoFactorChallenge;
            return (fromChallenge, true);
        }

        if (userId is not { } id) return IdentityErrors.InvalidTwoFactorChallenge;
        var user = await userManager.FindByIdAsync(id.ToString());
        if (user is null) return IdentityErrors.UserNotFound;
        return (user, false);
    }

    private async Task<bool> VerifyCodeAsync(User user, string? code, string? recoveryCode)
    {
        if (!string.IsNullOrWhiteSpace(recoveryCode))
        {
            return (await userManager.RedeemTwoFactorRecoveryCodeAsync(user, recoveryCode.Trim())).Succeeded;
        }

        return await VerifyAuthenticatorAsync(user, code);
    }

    private async Task<bool> VerifyAuthenticatorAsync(User user, string? code)
    {
        var digits = NonDigits().Replace(code ?? string.Empty, string.Empty);
        return digits.Length == 6
            && await userManager.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, digits);
    }

    private static IEnumerable<string> Chunk(string value, int size)
    {
        for (var i = 0; i < value.Length; i += size) yield return value.Substring(i, Math.Min(size, value.Length - i));
    }

    [GeneratedRegex(@"[\s-]")]
    private static partial Regex NonDigits();
}
