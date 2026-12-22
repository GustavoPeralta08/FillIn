using FillIn.Modules.Clubs.Application;
using FillIn.Modules.Clubs.Contracts;
using FillIn.Modules.Clubs.Domain;
using FillIn.Modules.Clubs.Persistence;
using FillIn.Shared;
using FillIn.Shared.Development;
using FillIn.Shared.Results;
using Microsoft.EntityFrameworkCore;

namespace FillIn.Modules.Clubs.Development;

/// <summary>
/// DEVELOPMENT ONLY. A sample club, already approved (visible to players), with padel and football courts, a generated
/// photo each, and 1-hour turns every day from 08:00 to 23:00. Online payment is off so a booking confirms right away.
/// </summary>
internal sealed class ClubsSeedStep(
    ClubsDbContext db,
    ClubService clubs,
    CourtService courts,
    CourtImageService images,
    ScheduleService schedules,
    TimeProvider clock) : IDevelopmentSeedStep
{
    public const string ClubName = "Club Demo FillIn";

    private static readonly SeedCourt[] Courts =
    [
        new("Pádel 1", Sport.Padel, null, Indoor: true, OffPeak: 24_000, Peak: 30_000, Top: (30, 90, 170), Bottom: (20, 60, 130)),
        new("Pádel 2", Sport.Padel, null, Indoor: false, OffPeak: 22_000, Peak: 28_000, Top: (40, 110, 190), Bottom: (25, 75, 150)),
        new("Fútbol 5", Sport.Football, FootballFormat.F5, Indoor: false, OffPeak: 45_000, Peak: 55_000, Top: (60, 150, 70), Bottom: (35, 110, 50)),
    ];

    public int Order => 20;

    public async Task RunAsync(DevelopmentSeedContext context, CancellationToken ct)
    {
        var owner = context.ClubOwnerUserId;
        var club = await db.Clubs.SingleOrDefaultAsync(c => c.OwnerUserId == owner && c.Name == ClubName, ct);
        if (club is null)
        {
            var created = Ok(await clubs.CreateAsync(owner, new ClubRequest(
                ClubName, "Av. Hipólito Yrigoyen 300", "Nueva Córdoba",
                DepositPercentage: 0, CancellationNoticeHours: 12, RequiresOnlinePayment: false), ct));
            club = await db.Clubs.SingleAsync(c => c.Id == created.Id, ct);
        }

        // Already approved: players see it without going through the admin panel.
        if (club.Status != ClubStatus.Verified)
        {
            club.Status = ClubStatus.Verified;
            club.RejectionReason = null;
            club.ReviewedAt = clock.GetUtcNow().UtcDateTime;
            await db.SaveChangesAsync(ct);
        }

        context.ClubId = club.Id;
        var existing = await db.Courts.Where(c => c.ClubId == club.Id).Select(c => c.Name).ToListAsync(ct);
        foreach (var seed in Courts.Where(s => !existing.Contains(s.Name)))
        {
            var court = Ok(await courts.CreateAsync(club.Id, owner, new CourtRequest(seed.Name, seed.Sport, seed.Format, seed.Indoor), ct));

            var photo = PlaceholderPng.Court(960, 600, seed.Top, seed.Bottom, footballLines: seed.Sport == Sport.Football);
            await using (var content = new MemoryStream(photo))
            {
                Ok(await images.AddAsync(club.Id, court.Id, owner, content, photo.Length, ct));
            }

            Ok(await schedules.ReplaceAsync(club.Id, court.Id, owner, new WeeklyScheduleRequest(HourlyTurns(seed)), ct));
        }

        context.Summary.Add($"Club aprobado: {ClubName} ({club.Id}) con {Courts.Length} canchas y turnos de 1 h de 08:00 a 23:00");
    }

    /// <summary>Every day, one turn per hour from 08:00 to 23:00; from 18:00 on it costs the peak price.</summary>
    private static List<PriceSlotRequest> HourlyTurns(SeedCourt seed)
    {
        var turns = new List<PriceSlotRequest>();
        foreach (var day in Enum.GetValues<DayOfWeek>())
        {
            for (var hour = 8; hour < 23; hour++)
            {
                turns.Add(new PriceSlotRequest(day, new TimeOnly(hour, 0), new TimeOnly(hour + 1, 0), hour >= 18 ? seed.Peak : seed.OffPeak));
            }
        }

        return turns;
    }

    private static T Ok<T>(Result<T> result)
        => result.IsSuccess ? result.Value! : throw new InvalidOperationException($"Seeding the sample club failed: {result.Error!.Message}");

    private sealed record SeedCourt(
        string Name, Sport Sport, FootballFormat? Format, bool Indoor, decimal OffPeak, decimal Peak,
        (byte, byte, byte) Top, (byte, byte, byte) Bottom);
}
