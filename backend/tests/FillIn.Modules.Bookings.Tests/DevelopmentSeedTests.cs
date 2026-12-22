using System.Net.Http.Headers;
using System.Net.Http.Json;
using FillIn.Modules.Clubs.Contracts;
using FillIn.Modules.Clubs.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using FillIn.Shared.Development;
using FillIn.Testing;

namespace FillIn.Modules.Bookings.Tests;

/// <summary>The Development seed: an approved club with photographed courts and 1-hour turns, plus a player, idempotent.</summary>
[Collection(ApiCollection.Name)]
public sealed class DevelopmentSeedTests(FillInApiFactory factory)
{
    private const string Password = "Demo12345";

    [Fact]
    public async Task The_seed_loads_an_approved_club_with_courts_photos_and_hourly_turns_and_can_run_again()
    {
        var first = await DevelopmentSeeder.RunAsync(factory.Services, Password);
        var second = await DevelopmentSeeder.RunAsync(factory.Services, Password);

        Assert.Equal(first.ClubId, second.ClubId);   // the second run reuses everything

        var directory = await factory.CreateClient().GetFromJsonAsync<List<DirectoryClub>>("/api/clubs/directory", ApiTestExtensions.Json);
        Assert.Single(directory!, c => c.Id == first.ClubId);   // approved: players see it

        // A club admin's login goes through 2FA, so the courts are read from the Clubs module's own tables.
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ClubsDbContext>();
        var courts = await db.Courts.AsNoTracking().Include(c => c.Images).Include(c => c.PriceSlots)
            .Where(c => c.ClubId == first.ClubId).ToListAsync();
        Assert.Equal(3, courts.Count);
        Assert.Contains(courts, c => c.Sport == Shared.Sport.Football);
        Assert.All(courts, c => Assert.Single(c.Images));
        Assert.All(courts, c =>
        {
            Assert.Equal(7 * 15, c.PriceSlots.Count);   // every day, 08:00 to 23:00
            Assert.All(c.PriceSlots, s => Assert.Equal(TimeSpan.FromHours(1), s.EndTime - s.StartTime));
        });

        // The public court detail shows the photo, and the file is a real PNG.
        var detail = await factory.CreateClient().GetFromJsonAsync<CourtDetailResponse>($"/api/courts/{courts[0].Id}", ApiTestExtensions.Json);
        var photo = await factory.CreateClient().GetAsync(Assert.Single(detail!.Images).Url);
        Assert.Equal("image/png", photo.Content.Headers.ContentType?.MediaType);

        await LoginAsync("jugador.demo@fillin.local");   // the sample player can sign in
    }

    private async Task<HttpClient> LoginAsync(string email)
    {
        var client = factory.CreateClient();
        var response = await client.LoginAsync(email, Password);
        response.EnsureSuccessStatusCode();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await response.ReadTokensAsync()).AccessToken);
        return client;
    }

    private sealed record DirectoryClub(Guid Id, string Name);
}
