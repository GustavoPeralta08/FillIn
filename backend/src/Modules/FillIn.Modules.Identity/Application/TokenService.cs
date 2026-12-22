using System.Security.Cryptography;
using System.Text;
using FillIn.Modules.Identity.Contracts;
using FillIn.Modules.Identity.Domain;
using FillIn.Modules.Identity.Options;
using FillIn.Modules.Identity.Persistence;
using FillIn.Shared.Http;
using FillIn.Shared.Results;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace FillIn.Modules.Identity.Application;

/// <summary>Issues short-lived JWT access tokens and rotating refresh tokens.</summary>
internal sealed class TokenService(
    IdentityModuleDbContext db,
    UserManager<User> userManager,
    IOptions<JwtOptions> jwtOptions,
    IOptions<TwoFactorOptions> twoFactorOptions,
    FillIn.Shared.Storage.IFileStorage storage,
    TimeProvider clock)
{
    public const string RoleClaim = "role";
    public const string NameClaim = "name";
    /// <summary>OIDC's name for the profile photo URL. Absent when the user has none (the app shows a placeholder).</summary>
    public const string PictureClaim = "picture";

    private readonly JwtOptions _jwt = jwtOptions.Value;

    /// <param name="includesTwoFactorRoles">False for a player-app session (no 2FA asked): see RefreshToken.</param>
    public async Task<AuthTokensResponse> IssueAsync(User user, CancellationToken ct, bool includesTwoFactorRoles = true)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var (refreshValue, refreshToken) = NewRefreshToken(user.Id, now, includesTwoFactorRoles);
        db.RefreshTokens.Add(refreshToken);
        await db.SaveChangesAsync(ct);

        return await BuildResponseAsync(user, now, refreshValue, refreshToken);
    }

    public async Task<Result<AuthTokensResponse>> RefreshAsync(string? refreshTokenValue, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(refreshTokenValue))
        {
            return IdentityErrors.InvalidRefreshToken;
        }

        var hash = Hash(refreshTokenValue);
        var current = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (current is null)
        {
            return IdentityErrors.InvalidRefreshToken;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        if (current.RevokedAt is not null)
        {
            // A rotated token was used again: it may have been stolen. End every session of this user.
            await RevokeAllAsync(current.UserId, now, ct);
            return IdentityErrors.InvalidRefreshToken;
        }

        if (current.ExpiresAt <= now)
        {
            return IdentityErrors.InvalidRefreshToken;
        }

        var user = await userManager.FindByIdAsync(current.UserId.ToString());
        if (user is null || await userManager.IsLockedOutAsync(user))
        {
            return IdentityErrors.InvalidRefreshToken;
        }

        var (newValue, newToken) = NewRefreshToken(user.Id, now, current.IncludesTwoFactorRoles);
        current.RevokedAt = now;
        current.ReplacedByTokenId = newToken.Id;
        db.RefreshTokens.Add(newToken);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another request rotated this same token first.
            return IdentityErrors.InvalidRefreshToken;
        }

        return await BuildResponseAsync(user, now, newValue, newToken);
    }

    /// <summary>Logout: revokes the given refresh token if it is still active. Unknown tokens are ignored.</summary>
    public async Task RevokeAsync(string? refreshTokenValue, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(refreshTokenValue))
        {
            return;
        }

        var hash = Hash(refreshTokenValue);
        var now = clock.GetUtcNow().UtcDateTime;
        await db.RefreshTokens
            .Where(t => t.TokenHash == hash && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, (DateTime?)now), ct);
    }

    internal Task RevokeAllAsync(Guid userId, DateTime now, CancellationToken ct)
        => db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, (DateTime?)now), ct);

    private async Task<AuthTokensResponse> BuildResponseAsync(
        User user, DateTime now, string refreshValue, RefreshToken refreshToken)
    {
        var accessExpiresAt = now + _jwt.AccessTokenLifetime;
        IEnumerable<string> roles = await userManager.GetRolesAsync(user);
        if (!refreshToken.IncludesTwoFactorRoles) roles = roles.Except(twoFactorOptions.Value.RequiredRoles);

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = _jwt.Issuer,
            Audience = _jwt.Audience,
            IssuedAt = now,
            Expires = accessExpiresAt,
            Claims = new Dictionary<string, object>
            {
                [ClaimsPrincipalExtensions.UserIdClaim] = user.Id.ToString(),
                [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString(),
                [NameClaim] = user.Name,
                [RoleClaim] = roles.ToArray(),
            },
            SigningCredentials = new SigningCredentials(SigningKey(_jwt), SecurityAlgorithms.HmacSha256),
        };

        if (user.AvatarKey is not null)
        {
            descriptor.Claims[PictureClaim] = storage.GetPublicUrl(user.AvatarKey);
        }

        // No "nbf" claim and no implicit DateTime.UtcNow: every time comes from TimeProvider.
        var handler = new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false };
        var accessToken = handler.CreateToken(descriptor);

        return new AuthTokensResponse(accessToken, accessExpiresAt, refreshValue, refreshToken.ExpiresAt);
    }

    private (string Value, RefreshToken Entity) NewRefreshToken(Guid userId, DateTime now, bool includesTwoFactorRoles)
    {
        var value = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
        var entity = new RefreshToken
        {
            UserId = userId,
            TokenHash = Hash(value),
            CreatedAt = now,
            ExpiresAt = now + _jwt.RefreshTokenLifetime,
            IncludesTwoFactorRoles = includesTwoFactorRoles,
        };
        return (value, entity);
    }

    internal static SymmetricSecurityKey SigningKey(JwtOptions jwt) => new(Encoding.UTF8.GetBytes(jwt.SigningKey));

    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
