using FillIn.Modules.Identity.Contracts;
using FillIn.Modules.Identity.Domain;
using FillIn.Modules.Identity.Options;
using FillIn.Shared.Results;
using FillIn.Shared.Storage;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Identity.Application;

/// <summary>
/// The user's profile photo. Validated by content (JPG, PNG or WebP, never by name or Content-Type) and size, stored
/// through IFileStorage under a key the server picks. A new photo replaces the old one, whose file is deleted.
/// </summary>
internal sealed class AvatarService(
    UserManager<User> userManager,
    ProfileService profiles,
    IFileStorage storage,
    IOptions<AvatarOptions> options,
    ILogger<AvatarService> logger)
{
    public async Task<Result<ProfileResponse>> SetAsync(Guid userId, Stream content, long length, CancellationToken ct)
    {
        var maxBytes = options.Value.MaxBytes;
        if (length <= 0) return IdentityErrors.AvatarRequired;
        if (length > maxBytes) return IdentityErrors.AvatarTooLarge(maxBytes);

        // Read at most MaxBytes + 1: a client that lies about the length can't make us buffer more.
        var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, maxBytes + 1, ct);
        if (buffer.Length == 0) return IdentityErrors.AvatarRequired;
        if (buffer.Length > maxBytes) return IdentityErrors.AvatarTooLarge(maxBytes);

        var kind = ImageSniffer.Detect(buffer.GetBuffer().AsSpan(0, (int)Math.Min(buffer.Length, 16)));
        if (kind is null) return IdentityErrors.InvalidAvatarType;

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null) return IdentityErrors.UserNotFound;

        // A new key each time, so browsers and CDNs never show the previous photo from cache.
        var key = $"avatars/{userId}/{Guid.CreateVersion7()}.{kind.Extension}";
        buffer.Position = 0;
        await storage.SaveAsync(key, buffer, kind.ContentType, ct);

        var previous = user.AvatarKey;
        user.AvatarKey = key;
        var updated = await userManager.UpdateAsync(user);
        if (!updated.Succeeded)
        {
            await TryDeleteAsync(key);
            return IdentityErrors.FromIdentity(updated);
        }

        if (previous is not null) await TryDeleteAsync(previous);
        return await profiles.GetAsync(userId);
    }

    public async Task<Result<ProfileResponse>> RemoveAsync(Guid userId)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null) return IdentityErrors.UserNotFound;

        var previous = user.AvatarKey;
        if (previous is not null)
        {
            user.AvatarKey = null;
            var updated = await userManager.UpdateAsync(user);
            if (!updated.Succeeded) return IdentityErrors.FromIdentity(updated);
            await TryDeleteAsync(previous);
        }

        return await profiles.GetAsync(userId);
    }

    private async Task TryDeleteAsync(string key)
    {
        try
        {
            await storage.DeleteAsync(key);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not delete the old profile photo {Key}", key);   // an orphan file, not an error
        }
    }
}
