using System.Security.Cryptography;
using System.Text;
using FillIn.Modules.Identity.Application.Emails;
using FillIn.Modules.Identity.Contracts;
using FillIn.Modules.Identity.Domain;
using FillIn.Modules.Identity.Options;
using FillIn.Modules.Identity.Persistence;
using FillIn.Shared.Contracts;
using FillIn.Shared.Email;
using FillIn.Shared.Results;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Identity.Application;

/// <summary>Sends and checks 6-digit codes that verify the user's email or phone.</summary>
internal sealed class OtpService(
    IdentityModuleDbContext db,
    UserManager<User> userManager,
    INotificationSender sender,
    IEmailSender emails,
    IOptions<OtpOptions> options,
    TimeProvider clock)
{
    private readonly OtpOptions _options = options.Value;

    public async Task<Result<OtpRequestedResponse>> RequestAsync(Guid userId, OtpChannel channel, CancellationToken ct)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return IdentityErrors.UserNotFound;
        }

        var destination = channel == OtpChannel.Email ? user.Email : user.PhoneNumber;
        if (destination is null)
        {
            return IdentityErrors.OtpNoDestination(channel);
        }

        if (IsVerified(user, channel))
        {
            return IdentityErrors.OtpAlreadyVerified(channel);
        }

        if (channel == OtpChannel.Phone && !sender.IsAvailable)
        {
            return IdentityErrors.SmsUnavailable;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var latest = await LatestCodeQuery(userId, channel).FirstOrDefaultAsync(ct);
        if (latest is not null && latest.CreatedAt + _options.ResendCooldown > now)
        {
            return IdentityErrors.OtpCooldown(latest.CreatedAt + _options.ResendCooldown - now);
        }

        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        var otp = new OtpCode
        {
            UserId = userId,
            Channel = channel,
            CodeHash = string.Empty,
            CreatedAt = now,
            ExpiresAt = now + _options.CodeLifetime,
        };
        otp.CodeHash = Hash(otp.Id, code);
        db.OtpCodes.Add(otp);
        await db.SaveChangesAsync(ct);

        var minutes = (int)_options.CodeLifetime.TotalMinutes;
        if (channel == OtpChannel.Email)
        {
            await emails.SendAsync(IdentityEmails.VerificationCode(destination, code, minutes), ct);
        }
        else
        {
            await sender.SendSmsAsync(destination,
                $"FillIn: tu código es {code}. Vence en {minutes} minutos. No lo compartas con nadie.", ct);
        }

        return new OtpRequestedResponse(channel, Mask(destination, channel), otp.ExpiresAt,
            (int)_options.ResendCooldown.TotalSeconds);
    }

    public async Task<Result> VerifyAsync(Guid userId, OtpChannel channel, string? code, CancellationToken ct)
    {
        code = code?.Trim();
        if (code is null || code.Length != 6 || !code.All(char.IsAsciiDigit))
        {
            return IdentityErrors.OtpInvalidFormat;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var otp = await LatestCodeQuery(userId, channel).AsNoTracking().FirstOrDefaultAsync(ct);
        if (otp is null || otp.ConsumedAt is not null || otp.ExpiresAt <= now)
        {
            return IdentityErrors.OtpExpired;
        }

        // Spend one attempt atomically, so parallel guesses can't go over MaxAttempts.
        var attemptReserved = await db.OtpCodes
            .Where(o => o.Id == otp.Id && o.ConsumedAt == null && o.Attempts < _options.MaxAttempts)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.Attempts, o => (short)(o.Attempts + 1)), ct);
        if (attemptReserved == 0)
        {
            return IdentityErrors.OtpTooManyAttempts;
        }

        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(Hash(otp.Id, code)), Encoding.ASCII.GetBytes(otp.CodeHash)))
        {
            var remaining = _options.MaxAttempts - (otp.Attempts + 1);
            return remaining > 0 ? IdentityErrors.OtpInvalid(remaining) : IdentityErrors.OtpTooManyAttempts;
        }

        var consumed = await db.OtpCodes
            .Where(o => o.Id == otp.Id && o.ConsumedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.ConsumedAt, (DateTime?)now), ct);
        if (consumed == 0)
        {
            return IdentityErrors.OtpExpired;
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return IdentityErrors.UserNotFound;
        }

        if (channel == OtpChannel.Email)
        {
            user.EmailConfirmed = true;
        }
        else
        {
            user.PhoneNumberConfirmed = true;
        }

        var updated = await userManager.UpdateAsync(user);
        return updated.Succeeded ? Result.Success() : IdentityErrors.FromIdentity(updated);
    }

    private IQueryable<OtpCode> LatestCodeQuery(Guid userId, OtpChannel channel)
        => db.OtpCodes
            .Where(o => o.UserId == userId && o.Channel == channel)
            .OrderByDescending(o => o.CreatedAt);

    private static bool IsVerified(User user, OtpChannel channel)
        => channel == OtpChannel.Email ? user.EmailConfirmed : user.PhoneNumberConfirmed;

    private static string Hash(Guid otpId, string code)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{otpId:N}:{code}")));

    /// <summary>"juan@gmail.com" → "ju***@gmail.com"; "+5493511234567" → "+54*******4567".</summary>
    internal static string Mask(string destination, OtpChannel channel)
    {
        if (channel == OtpChannel.Email)
        {
            var at = destination.IndexOf('@');
            var visible = Math.Min(2, at);
            return string.Concat(destination.AsSpan(0, visible), "***", destination.AsSpan(at));
        }

        return destination.Length <= 7
            ? destination
            : string.Concat(destination.AsSpan(0, 3), new string('*', destination.Length - 7), destination.AsSpan(destination.Length - 4));
    }
}
