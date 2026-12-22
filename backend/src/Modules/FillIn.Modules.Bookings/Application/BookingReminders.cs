using FillIn.Shared.Hosting;
using FillIn.Modules.Bookings.Domain;
using FillIn.Modules.Bookings.Persistence;
using FillIn.Shared.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Bookings.Application;

/// <summary>
/// Time-based notifications: a hold about to be released, a share still unpaid and the reminder
/// before playing. Safe to run as often as wanted: each one has a dedupe key, so it's sent once.
/// </summary>
internal sealed class BookingReminders(
    BookingsDbContext db,
    IClubsCatalog clubs,
    IUserNotifier notifier,
    IOptions<BookingOptions> options,
    TimeProvider clock)
{
    private const int Batch = 500;

    public async Task<int> RunAsync(CancellationToken ct)
    {
        var settings = options.Value;
        var now = clock.GetUtcNow().UtcDateTime;
        var notices = new List<(Booking Booking, Func<string, string, UserNotification> Build)>();

        // 1. A booking whose hold ends soon and the organizer hasn't paid.
        var holdLimit = now + settings.HoldEndingNotice;
        var ending = await db.Bookings.AsNoTracking().Include(b => b.Participants)
            .Where(b => b.Status == BookingStatus.Held && b.HoldExpiresAt > now && b.HoldExpiresAt <= holdLimit)
            .OrderBy(b => b.HoldExpiresAt).ThenBy(b => b.Id)   // soonest first, stable across batches
            .Take(Batch).ToListAsync(ct);
        foreach (var b in ending)
        {
            if (b.Participants.Any(p => p.UserId == b.OrganizerId && p.PaymentStatus == ParticipantPaymentStatus.Pending))
            {
                notices.Add((b, (club, _) => BookingNotices.HoldEnding(b, b.OrganizerId, club, now)));
            }
        }

        // 2. Players who still owe their share, from PaymentDueNotice before the turn.
        var dueLimit = now + settings.PaymentDueNotice;
        var owing = await db.Bookings.AsNoTracking().Include(b => b.Participants)
            .Where(b => b.Status != BookingStatus.Cancelled && b.StartsAt > now && b.StartsAt <= dueLimit
                        && (b.PaymentMode == PaymentMode.Split || b.PaymentMode == PaymentMode.Alias)
                        && (b.IsOpenMatch || b.Status == BookingStatus.Confirmed))
            .OrderBy(b => b.StartsAt).ThenBy(b => b.Id)
            .Take(Batch).ToListAsync(ct);
        foreach (var b in owing)
        {
            // Regular split: others pay through the app only until the split deadline.
            DateTime? payBefore = !b.IsOpenMatch && b.PaymentMode == PaymentMode.Split ? b.StartsAt - settings.SplitPaymentDeadline : null;
            if (payBefore <= now) continue;
            foreach (var p in b.Participants.Where(p => p.UserId != b.OrganizerId && p.PaymentStatus == ParticipantPaymentStatus.Pending))
            {
                notices.Add((b, (club, _) => BookingNotices.PaymentDue(b, p, club, now, payBefore)));
            }
        }

        // 3. The reminder before playing, to everyone in a confirmed booking.
        var reminderLimit = now + settings.ReminderBeforeStart;
        var soon = await db.Bookings.AsNoTracking().Include(b => b.Participants)
            .Where(b => b.Status == BookingStatus.Confirmed && b.StartsAt > now && b.StartsAt <= reminderLimit)
            .OrderBy(b => b.StartsAt).ThenBy(b => b.Id)
            .Take(Batch).ToListAsync(ct);
        foreach (var b in soon)
        {
            foreach (var p in b.Participants)
            {
                notices.Add((b, (club, address) => BookingNotices.Reminder(b, p.UserId, club, address, now)));
            }
        }

        if (notices.Count == 0) return 0;

        var courts = (await clubs.GetCourtSummariesAsync(notices.Select(n => n.Booking.CourtId).Distinct().ToList(), ct))
            .ToDictionary(c => c.CourtId);
        var built = notices
            .Where(n => courts.ContainsKey(n.Booking.CourtId))
            .Select(n => n.Build(courts[n.Booking.CourtId].ClubName, courts[n.Booking.CourtId].ClubAddress))
            .ToList();
        await notifier.NotifyAsync(built, ct);
        return built.Count;
    }
}

/// <summary>Runs <see cref="BookingReminders"/> every Bookings:ReminderInterval.</summary>
internal sealed class BookingRemindersBackgroundService(
    IServiceScopeFactory scopes,
    IOptions<BookingOptions> options,
    TimeProvider clock,
    ILogger<BookingRemindersBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Each tick waits for the period; nothing runs back to back. Each run gets its own scope (and DbContext).
        using var timer = new PeriodicTimer(SweepInterval.Resolve(options.Value.ReminderInterval, "Booking reminders", logger), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<BookingReminders>().RunAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Could not send booking reminders");
            }
        }
    }
}
