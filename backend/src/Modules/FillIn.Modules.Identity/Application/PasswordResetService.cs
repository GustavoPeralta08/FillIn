using FillIn.Modules.Identity.Application.Emails;
using FillIn.Modules.Identity.Contracts;
using FillIn.Modules.Identity.Domain;
using FillIn.Modules.Identity.Options;
using FillIn.Shared.Contracts;
using FillIn.Shared.Email;
using FillIn.Shared.Results;
using FillIn.Shared.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Identity.Application;

/// <summary>
/// Forgot-password flow: (1) the user asks with their email or phone and gets a link with a token
/// (by email through IEmailSender, or by SMS); (2) they send the token with the
/// new password. The token is Identity's own: single use, expires, and dies with a password change.
/// </summary>
internal sealed class PasswordResetService(
    UserManager<User> userManager,
    AuthService auth,
    TokenService tokens,
    INotificationSender sender,
    IEmailSender emails,
    IOptions<PasswordResetOptions> options,
    TimeProvider clock,
    ILogger<PasswordResetService> logger)
{
    public async Task<Result<PasswordResetRequestedResponse>> RequestAsync(PasswordResetRequest request, CancellationToken ct)
    {
        var identifier = request.Identifier?.Trim();
        if (string.IsNullOrEmpty(identifier)) return IdentityErrors.EmailOrPhoneRequired;

        // Same answer whether or not the account exists, so this can't be used to find out who is registered.
        var response = new PasswordResetRequestedResponse(
            "Si hay una cuenta con ese dato, te enviamos las instrucciones para elegir una contraseña nueva.");

        var user = await auth.FindByIdentifierAsync(identifier, ct);
        if (user is null)
        {
            // Only the server log tells: the caller gets the same answer as for a real account.
            logger.LogInformation("Password reset requested for an unknown {Kind}: nothing sent", KindOf(identifier));
            return response;
        }

        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var linkBase = request.App == PasswordResetApp.Club ? options.Value.ClubLinkBase : options.Value.LinkBase;
        var link = $"{linkBase}?identifier={Uri.EscapeDataString(identifier)}&token={Uri.EscapeDataString(token)}";
        var minutes = (int)options.Value.TokenLifetime.TotalMinutes;

        // By SMS only to a verified phone: a link sent to a number nobody proved is theirs would hand the account over.
        // Otherwise the account's email, even when they typed the phone.
        var bySms = !identifier.Contains('@') && sender.IsAvailable && user.PhoneNumberConfirmed && user.PhoneNumber is not null;
        if (bySms)
        {
            await sender.SendSmsAsync(user.PhoneNumber!, $"FillIn: elegí una contraseña nueva acá {link} (vence en {minutes} min).", ct);
            logger.LogInformation("Password reset link sent by SMS to user {UserId}", user.Id);
        }
        else if (user.Email is { } email)
        {
            // Same IEmailSender (and provider) as the verification codes.
            await emails.SendAsync(IdentityEmails.PasswordReset(email, link, minutes), ct);
            logger.LogInformation("Password reset email sent to user {UserId} (asked by {Kind}, {App} link)", user.Id, KindOf(identifier), request.App);
        }
        else
        {
            // Phone-only account and no verified phone or SMS provider: there is nowhere safe to send the link.
            logger.LogWarning("Password reset for user {UserId} not sent: no email and no verified phone with an SMS provider", user.Id);
        }

        return response;
    }

    private static string KindOf(string identifier) => identifier.Contains('@') ? "email" : "phone";

    public async Task<Result> ConfirmAsync(PasswordResetConfirmRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Token) || string.IsNullOrWhiteSpace(request.NewPassword))
        {
            return IdentityErrors.InvalidResetToken;
        }

        var user = await auth.FindByIdentifierAsync(request.Identifier, ct);
        if (user is null) return IdentityErrors.InvalidResetToken;

        var reset = await userManager.ResetPasswordAsync(user, request.Token, request.NewPassword);
        if (!reset.Succeeded)
        {
            return reset.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.InvalidToken))
                ? IdentityErrors.InvalidResetToken
                : IdentityErrors.FromIdentity(reset);
        }

        // Whoever knew the old password (or had a stolen session) is out; the account is usable again.
        await userManager.SetLockoutEndDateAsync(user, null);
        await userManager.ResetAccessFailedCountAsync(user);
        await tokens.RevokeAllAsync(user.Id, clock.GetUtcNow().UtcDateTime, ct);
        return Result.Success();
    }
}
