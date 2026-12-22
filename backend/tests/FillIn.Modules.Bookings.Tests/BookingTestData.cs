using System.Net.Http.Json;
using FillIn.Modules.Bookings.Contracts;
using FillIn.Modules.Bookings.Domain;
using FillIn.Modules.Bookings.Persistence;
using FillIn.Shared.Time;
using FillIn.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FillIn.Modules.Bookings.Tests;

internal static class BookingTestData
{
    /// <summary>A week ahead, so it is always in the future.</summary>
    public static DateOnly TestDate(FillInApiFactory factory) => CordobaTime.Today(factory.Clock).AddDays(7);

    /// <summary>Start of turn <paramref name="index"/> of <see cref="Scenario.DailyTurns"/> on the test date.</summary>
    public static DateTimeOffset TurnStart(FillInApiFactory factory, int index)
        => At(factory, Scenario.DailyTurns[index].Start);

    public static DateTimeOffset At(FillInApiFactory factory, TimeOnly localTime)
        => CordobaTime.ToLocal(CordobaTime.ToUtc(TestDate(factory), localTime));

    public static Task<HttpResponseMessage> BookAsync(this HttpClient player, Guid courtId, DateTimeOffset startsAt)
        => player.PostAsJsonAsync("/api/bookings",
            new CreateBookingRequest(courtId, startsAt, PaymentMode.Full), ApiTestExtensions.Json);

    public static Task<HttpResponseMessage> BookManuallyAsync(
        this HttpClient clubAdmin, Guid courtId, DateTimeOffset startsAt, DateTimeOffset endsAt)
        => clubAdmin.PostAsJsonAsync("/api/bookings/manual",
            new ManualBookingRequest(courtId, startsAt, endsAt, "Juan (teléfono)", 30_000m), ApiTestExtensions.Json);

    /// <summary>Bookings that still occupy the court (held or confirmed).</summary>
    public static async Task<List<Booking>> ActiveBookingsAsync(this FillInApiFactory factory, Guid courtId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<BookingsDbContext>().Bookings
            .AsNoTracking()
            .Where(b => b.CourtId == courtId && b.Status != BookingStatus.Cancelled)
            .ToListAsync();
    }

    public static async Task<BookingStatus> StatusOfAsync(this FillInApiFactory factory, Guid bookingId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<BookingsDbContext>().Bookings
            .Where(b => b.Id == bookingId)
            .Select(b => b.Status)
            .SingleAsync();
    }
}
