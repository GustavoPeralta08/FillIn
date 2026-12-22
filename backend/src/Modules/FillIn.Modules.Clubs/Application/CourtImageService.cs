using FillIn.Modules.Clubs.Contracts;
using FillIn.Modules.Clubs.Domain;
using FillIn.Modules.Clubs.Persistence;
using FillIn.Shared.Results;
using FillIn.Shared.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Clubs.Application;

/// <summary>Photos of a court: club admins upload and delete them; players see them in search and court detail.</summary>
internal sealed class CourtImageService(
    ClubsDbContext db,
    ClubAccess access,
    IFileStorage storage,
    IOptions<CourtImageOptions> options,
    TimeProvider clock,
    ILogger<CourtImageService> logger)
{
    public async Task<Result<CourtImageResponse>> AddAsync(
        Guid clubId, Guid courtId, Guid userId, Stream content, long length, CancellationToken ct)
    {
        var court = await access.GetManagedCourtAsync(clubId, courtId, userId, ct);
        if (!court.IsSuccess) return court.Error;

        var limits = options.Value;
        if (length <= 0) return ClubErrors.ImageRequired;
        if (length > limits.MaxBytes) return ClubErrors.ImageTooLarge(limits.MaxBytes);

        // Read at most MaxBytes + 1: a client that lies about the length can't make us buffer more.
        var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, limits.MaxBytes + 1, ct);
        if (buffer.Length == 0) return ClubErrors.ImageRequired;
        if (buffer.Length > limits.MaxBytes) return ClubErrors.ImageTooLarge(limits.MaxBytes);

        var kind = ImageSniffer.Detect(buffer.GetBuffer().AsSpan(0, (int)Math.Min(buffer.Length, 16)));
        if (kind is null) return ClubErrors.InvalidImageType;

        var existing = await db.CourtImages.Where(i => i.CourtId == courtId).Select(i => i.Position).ToListAsync(ct);
        if (existing.Count >= limits.MaxPerCourt) return ClubErrors.TooManyImages(limits.MaxPerCourt);

        var image = new CourtImage
        {
            CourtId = courtId,
            StorageKey = string.Empty,
            ContentType = kind.ContentType,
            SizeBytes = (int)buffer.Length,
            Position = existing.Count == 0 ? 0 : existing.Max() + 1,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        image.StorageKey = $"courts/{courtId}/{image.Id}.{kind.Extension}";

        buffer.Position = 0;
        await storage.SaveAsync(image.StorageKey, buffer, kind.ContentType, ct);
        try
        {
            db.CourtImages.Add(image);
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            await TryDeleteFileAsync(image.StorageKey);   // no orphan file when the row couldn't be saved
            throw;
        }

        return new CourtImageResponse(image.Id, storage.GetPublicUrl(image.StorageKey));
    }

    public async Task<Result> DeleteAsync(Guid clubId, Guid courtId, Guid imageId, Guid userId, CancellationToken ct)
    {
        var court = await access.GetManagedCourtAsync(clubId, courtId, userId, ct);
        if (!court.IsSuccess) return court.Error;

        var image = await db.CourtImages.SingleOrDefaultAsync(i => i.Id == imageId && i.CourtId == courtId, ct);
        if (image is null) return ClubErrors.ImageNotFound;

        db.CourtImages.Remove(image);
        await db.SaveChangesAsync(ct);
        await TryDeleteFileAsync(image.StorageKey);
        return Result.Success();
    }

    private async Task TryDeleteFileAsync(string key)
    {
        try
        {
            await storage.DeleteAsync(key);
        }
        catch (Exception ex)
        {
            // The photo is already gone from the court; a leftover file is only wasted space.
            logger.LogWarning(ex, "Could not delete stored file {Key}", key);
        }
    }
}
