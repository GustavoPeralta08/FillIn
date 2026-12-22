using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using FillIn.Modules.Clubs.Domain;
using FillIn.Modules.Clubs.Persistence;
using FillIn.Shared.Contracts;
using FillIn.Shared.Results;
using Microsoft.EntityFrameworkCore;

namespace FillIn.Modules.Clubs.Application;

/// <summary>
/// Read-only ICS link that a club pastes into Google Calendar, Outlook or Apple Calendar.
/// The secret in the URL is the only credential, so only its hash is stored.
/// </summary>
internal sealed class CalendarFeedService(ClubsDbContext db, ClubAccess access, IClubBookingsFeed bookings, TimeProvider clock)
{
    private static readonly TimeSpan PastWindow = TimeSpan.FromDays(30);
    private static readonly TimeSpan FutureWindow = TimeSpan.FromDays(180);

    /// <summary>Creates a new secret and revokes the previous link. Returns the secret (shown once).</summary>
    public async Task<Result<string>> RegenerateTokenAsync(Guid clubId, Guid userId, CancellationToken ct)
    {
        var club = await access.GetManagedClubAsync(clubId, userId, ct);
        if (!club.IsSuccess)
        {
            return club.Error;
        }

        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        club.Value.CalendarFeedTokenHash = Hash(token);
        await db.SaveChangesAsync(ct);
        return token;
    }

    public async Task<Result> RevokeAsync(Guid clubId, Guid userId, CancellationToken ct)
    {
        var club = await access.GetManagedClubAsync(clubId, userId, ct);
        if (!club.IsSuccess)
        {
            return club.Error;
        }

        club.Value.CalendarFeedTokenHash = null;
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    /// <summary>The calendar for a feed secret, or null if the link is unknown or revoked.</summary>
    public async Task<string?> RenderAsync(string token, CancellationToken ct)
    {
        var hash = Hash(token);
        var club = await db.Clubs.AsNoTracking()
            .SingleOrDefaultAsync(c => c.CalendarFeedTokenHash == hash && c.ArchivedAt == null, ct);
        if (club is null)
        {
            return null;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var from = now - PastWindow;
        var to = now + FutureWindow;

        var courts = await db.Courts.AsNoTracking()
            .Where(c => c.ClubId == club.Id && c.ArchivedAt == null)
            .ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var booked = await bookings.GetBookingsAsync(courts.Keys, from, to, ct);

        // Blocks come with the bookings: they are bookings of source "block".
        var events = booked
            .Select(b => new IcsEvent($"booking-{b.Id}@fillin", b.StartsAtUtc, b.EndsAtUtc, $"{courts[b.CourtId]}: {b.Summary}"))
            .OrderBy(e => e.StartUtc);

        return IcsWriter.Write($"{club.Name} · FillIn", events, now);
    }

    private static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
