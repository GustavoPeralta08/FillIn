using FillIn.Modules.Identity.Application.Emails;
using FillIn.Shared.Email;
using FillIn.Modules.Identity.Contracts;
using FillIn.Modules.Identity.Domain;
using FillIn.Shared;
using FillIn.Shared.Results;
using FillIn.Shared.Contracts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FillIn.Modules.Identity.Application;

internal sealed class ProfileService(UserManager<User> userManager, INotificationSender sender, IEmailSender emails, FillIn.Shared.Storage.IFileStorage storage)
{
    public async Task<Result<ProfileResponse>> UpdateAsync(Guid userId, UpdateProfileRequest request)
    {
        var name = request.Name?.Trim();
        if (name is null || name.Length is < 2 or > 120)
        {
            return IdentityErrors.InvalidName;
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return IdentityErrors.UserNotFound;
        }

        user.Name = name;
        return await SaveAsync(user);
    }

    /// <summary>
    /// Sends a code to the new email or phone. Nothing changes until it's confirmed, so a typo
    /// can't lock the player out of their account.
    /// </summary>
    public async Task<Result<OtpRequestedResponse>> RequestContactChangeAsync(Guid userId, ContactChangeRequest request, CancellationToken ct)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return IdentityErrors.UserNotFound;
        }

        var checkedValue = await CheckNewContactAsync(user, request.Channel, request.Value, ct);
        if (!checkedValue.IsSuccess)
        {
            return checkedValue.Error;
        }

        var value = checkedValue.Value;
        if (request.Channel == OtpChannel.Phone && !sender.IsAvailable)
        {
            return IdentityErrors.SmsUnavailable;   // the app uses SetPhoneAsync instead
        }

        if (request.Channel == OtpChannel.Email)
        {
            var code = await userManager.GenerateChangeEmailTokenAsync(user, value);
            await emails.SendAsync(IdentityEmails.EmailChangeCode(value, code), ct);
        }
        else
        {
            var code = await userManager.GenerateChangePhoneNumberTokenAsync(user, value);
            await sender.SendSmsAsync(value, $"FillIn: tu código para cambiar el celular es {code}. No lo compartas.", ct);
        }

        return new OtpRequestedResponse(request.Channel, OtpService.Mask(value, request.Channel),
            DateTime.UtcNow.AddMinutes(3), ResendAfterSeconds: 30);
    }

    public async Task<Result<ProfileResponse>> ConfirmContactChangeAsync(Guid userId, ContactChangeConfirmRequest request, CancellationToken ct)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return IdentityErrors.UserNotFound;
        }

        var checkedValue = await CheckNewContactAsync(user, request.Channel, request.Value, ct);
        if (!checkedValue.IsSuccess)
        {
            return checkedValue.Error;
        }

        var code = request.Code?.Trim() ?? "";
        var changed = request.Channel == OtpChannel.Email
            ? await userManager.ChangeEmailAsync(user, checkedValue.Value, code)
            : await userManager.ChangePhoneNumberAsync(user, checkedValue.Value, code);
        if (!changed.Succeeded)
        {
            return changed.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.InvalidToken))
                ? IdentityErrors.ContactCodeInvalid
                : IdentityErrors.FromIdentity(changed);
        }

        return await ToResponseAsync(user);
    }

    private async Task<Result<string>> CheckNewContactAsync(User user, OtpChannel channel, string? input, CancellationToken ct)
    {
        if (channel == OtpChannel.Email)
        {
            var email = input?.Trim();
            if (string.IsNullOrEmpty(email) || !ContactValidation.IsValidEmail(email)) return IdentityErrors.InvalidEmail;
            if (string.Equals(email, user.Email, StringComparison.OrdinalIgnoreCase)) return IdentityErrors.SameContact(channel);
            if (await userManager.FindByEmailAsync(email) is not null) return IdentityErrors.EmailTaken;
            return email;
        }

        if (!ContactValidation.TryNormalizePhone(input, out var phone)) return IdentityErrors.InvalidPhone;
        if (phone == user.PhoneNumber) return IdentityErrors.SameContact(channel);
        if (await userManager.Users.AnyAsync(u => u.PhoneNumber == phone, ct)) return IdentityErrors.PhoneTaken;
        return phone;
    }

    /// <summary>
    /// No SMS provider: the phone is just contact data. Set it (unverified) or clear it with null. With a provider,
    /// phones change only through a code (RequestContactChangeAsync), so a verified phone stays verified.
    /// </summary>
    public async Task<Result<ProfileResponse>> SetPhoneAsync(Guid userId, SetPhoneRequest request, CancellationToken ct)
    {
        if (sender.IsAvailable)
        {
            return IdentityErrors.PhoneNeedsCode;
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return IdentityErrors.UserNotFound;
        }

        if (string.IsNullOrWhiteSpace(request.Phone))
        {
            if (user.Email is null) return IdentityErrors.ContactRequired;
            user.PhoneNumber = null;
            user.PhoneNumberConfirmed = false;
            return await SaveAsync(user);
        }

        if (!ContactValidation.TryNormalizePhone(request.Phone, out var phone)) return IdentityErrors.InvalidPhone;
        if (phone == user.PhoneNumber) return await ToResponseAsync(user);
        if (await userManager.Users.AnyAsync(u => u.PhoneNumber == phone && u.Id != user.Id, ct)) return IdentityErrors.PhoneTaken;

        user.PhoneNumber = phone;
        user.PhoneNumberConfirmed = false;
        return await SaveAsync(user);
    }

    public async Task<Result<ProfileResponse>> GetAsync(Guid userId)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        return user is null ? IdentityErrors.UserNotFound : await ToResponseAsync(user);
    }

    public async Task<Result<ProfileResponse>> SetPadelCategoryAsync(Guid userId, PadelCategory? category)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return IdentityErrors.UserNotFound;
        }

        user.PadelCategory = category;
        return await SaveAsync(user);
    }

    /// <summary>Null or empty clears the alias.</summary>
    public async Task<Result<ProfileResponse>> SetPaymentAliasAsync(Guid userId, string? alias)
    {
        alias = string.IsNullOrWhiteSpace(alias) ? null : alias.Trim();
        if (alias is not null && !ContactValidation.IsValidPaymentAlias(alias))
        {
            return IdentityErrors.InvalidPaymentAlias;
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return IdentityErrors.UserNotFound;
        }

        user.PaymentAlias = alias;
        return await SaveAsync(user);
    }

    private async Task<Result<ProfileResponse>> SaveAsync(User user)
    {
        var updated = await userManager.UpdateAsync(user);
        return updated.Succeeded ? await ToResponseAsync(user) : IdentityErrors.FromIdentity(updated);
    }

    private async Task<ProfileResponse> ToResponseAsync(User user) => new(
        user.Id,
        user.Name,
        user.Email,
        user.EmailConfirmed,
        user.PhoneNumber,
        user.PhoneNumberConfirmed,
        user.PadelCategory,
        user.PaymentAlias,
        (await userManager.GetRolesAsync(user)).ToArray(),
        user.AvatarKey is null ? null : storage.GetPublicUrl(user.AvatarKey));
}
