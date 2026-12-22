using System.Net;
using FillIn.Modules.Bookings.Domain;
using FillIn.Modules.Bookings.Persistence;
using FillIn.Shared.Persistence;
using FillIn.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FillIn.Modules.Bookings.Tests;

/// <summary>The critical rule: a court can never have two overlapping bookings.</summary>
[Collection(ApiCollection.Name)]
public sealed class ConcurrentBookingTests(FillInApiFactory factory)
{
    [Fact]
    public async Task Two_simultaneous_bookings_of_the_same_turn_only_one_survives()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var alice = await factory.CreatePlayerAsync();
        var bruno = await factory.CreatePlayerAsync();
        var turn = BookingTestData.TurnStart(factory, 0);

        var responses = await RunTogetherAsync(
            () => alice.BookAsync(club.CourtId, turn),
            () => bruno.BookAsync(club.CourtId, turn));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        var loser = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal("slot_taken", await loser.ReadErrorCodeAsync());
        Assert.Contains("Ese horario ya está reservado", await loser.Content.ReadAsStringAsync());
        Assert.Single(await factory.ActiveBookingsAsync(club.CourtId));
    }

    [Fact]
    public async Task Ten_simultaneous_bookings_of_the_same_turn_only_one_survives()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var players = new List<HttpClient>();
        for (var i = 0; i < 10; i++)
        {
            players.Add(await factory.CreatePlayerAsync());
        }
        var turn = BookingTestData.TurnStart(factory, 1);

        var responses = await RunTogetherAsync(players
            .Select(p => (Func<Task<HttpResponseMessage>>)(() => p.BookAsync(club.CourtId, turn)))
            .ToArray());

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(9, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Single(await factory.ActiveBookingsAsync(club.CourtId));
    }

    [Fact]
    public async Task Simultaneous_player_and_manual_bookings_that_partly_overlap_only_one_survives()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var player = await factory.CreatePlayerAsync();
        var turn = BookingTestData.TurnStart(factory, 0);           // 18:00–19:30

        var responses = await RunTogetherAsync(
            () => player.BookAsync(club.CourtId, turn),
            () => club.Owner.BookManuallyAsync(club.CourtId, turn.AddMinutes(60), turn.AddMinutes(150))); // 19:00–20:30

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Single(await factory.ActiveBookingsAsync(club.CourtId));
    }

    /// <summary>Bypasses the API: proves the guarantee comes from PostgreSQL, not from application code.</summary>
    [Fact]
    public async Task Database_rejects_overlapping_inserts_from_two_separate_connections()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var start = BookingTestData.TurnStart(factory, 0).UtcDateTime;

        var results = await RunTogetherAsync(
            () => InsertDirectlyAsync(club.CourtId, start, start.AddMinutes(90)),
            () => InsertDirectlyAsync(club.CourtId, start.AddMinutes(30), start.AddMinutes(120)));

        Assert.Single(results, r => r == "inserted");
        Assert.Single(results, r => r is "exclusion_violation" or "deadlock_detected");
        Assert.Single(await factory.ActiveBookingsAsync(club.CourtId));
    }

    private async Task<string> InsertDirectlyAsync(Guid courtId, DateTime startsAt, DateTime endsAt)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingsDbContext>();
        db.Bookings.Add(new Booking
        {
            CourtId = courtId,
            StartsAt = startsAt,
            EndsAt = endsAt,
            Status = BookingStatus.Confirmed,
            PaymentMode = PaymentMode.Full,
            Price = 30_000m,
            TotalSlots = 4,
            FreeSlots = 0,
            OrganizerId = Guid.NewGuid(),
            CreatedAt = DateTime.UtcNow,
        });

        try
        {
            await db.SaveChangesAsync();
            return "inserted";
        }
        catch (DbUpdateException ex) when (ex.IsExclusionViolation(BookingConstraints.NoOverlapName))
        {
            return "exclusion_violation";
        }
        catch (Exception ex) when (ex.IsDeadlock())
        {
            // PostgreSQL may abort one of two simultaneous overlapping inserts this way; still rejected.
            return "deadlock_detected";
        }
    }

    /// <summary>Starts every operation at the same moment (all wait on one gate) and waits for all.</summary>
    private static async Task<T[]> RunTogetherAsync<T>(params Func<Task<T>>[] operations)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var running = operations.Select(async operation =>
        {
            await gate.Task;
            return await operation();
        }).ToArray();

        gate.SetResult();
        return await Task.WhenAll(running);
    }
}
