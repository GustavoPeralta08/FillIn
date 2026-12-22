using FillIn.Shared;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FillIn.Modules.Clubs.Contracts;
using FillIn.Modules.Clubs.Domain;
using FillIn.Modules.Clubs.Persistence;
using FillIn.Modules.Identity.Contracts;
using FillIn.Modules.Identity.Domain;
using FillIn.Shared.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FillIn.Testing;

public sealed record TestClub(HttpClient Owner, Guid ClubId, Guid CourtId);

/// <summary>Builds the usual starting points of a test through the real API.</summary>
public static class Scenario
{
    /// <summary>The same turns every day, so any test date works.</summary>
    public static readonly (TimeOnly Start, TimeOnly End, decimal Price)[] DailyTurns =
    [
        (new(18, 0), new(19, 30), 30_000m),
        (new(19, 30), new(21, 0), 32_000m),
        (new(22, 30), new(0, 0), 28_000m),
    ];

    /// <summary>A signed-in player with padel category <paramref name="category"/> (null: none chosen).</summary>
    public static async Task<HttpClient> CreatePlayerAsync(this FillInApiFactory factory, PadelCategory? category = PadelCategory.Fifth)
    {
        var player = await factory.CreateAuthenticatedClientAsync(email: ApiTestExtensions.NewEmail());
        if (category is not null)
        {
            (await player.PutAsJsonAsync("/api/me/padel-category", new UpdatePadelCategoryRequest(category), ApiTestExtensions.Json))
                .EnsureSuccessStatusCode();
        }

        return player;
    }

    /// <summary>
    /// A verified club with one padel court that has <see cref="DailyTurns"/> every day. By default it asks no
    /// deposit (100: everything is paid online) and refunds cancellations 24 hours or more before the turn. It requires the online deposit to confirm
    /// (held, then confirmed when paid); pass requiresOnlinePayment: false for a club that settles at the club.
    /// </summary>
    public static async Task<TestClub> CreateVerifiedClubWithCourtAsync(
        this FillInApiFactory factory, decimal depositPercentage = 100m, int cancellationNoticeHours = 24,
        bool requiresOnlinePayment = true)
        => await factory.CreateClubWithCourtAsync(verified: true, depositPercentage, cancellationNoticeHours, requiresOnlinePayment);

    /// <summary>The same club, but still Pending (waiting for a FillIn admin) unless <paramref name="verified"/>.</summary>
    public static async Task<TestClub> CreateClubWithCourtAsync(
        this FillInApiFactory factory, bool verified = false, decimal depositPercentage = 100m, int cancellationNoticeHours = 24,
        bool requiresOnlinePayment = true)
    {
        var owner = factory.CreateClient();
        var registered = await owner.RegisterAsync(email: ApiTestExtensions.NewEmail());
        registered.EnsureSuccessStatusCode();
        var tokens = await registered.ReadTokensAsync();
        owner.UseBearer(tokens.AccessToken);

        var clubResponse = await owner.PostAsJsonAsync("/api/clubs",
            new ClubRequest("Club de Prueba", "Av. Hipólito Yrigoyen 123", "Nueva Córdoba", depositPercentage, cancellationNoticeHours, requiresOnlinePayment), ApiTestExtensions.Json);
        clubResponse.EnsureSuccessStatusCode();
        var club = await clubResponse.ReadAsync<ClubResponse>();

        // Creating a club grants club_admin; it shows up in the next access token.
        var refreshed = await owner.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(tokens.RefreshToken), ApiTestExtensions.Json);
        refreshed.EnsureSuccessStatusCode();
        owner.UseBearer((await refreshed.ReadTokensAsync()).AccessToken);

        var courtResponse = await owner.PostAsJsonAsync($"/api/clubs/{club.Id}/courts",
            new CourtRequest("Cancha 1", Sport.Padel, null, true), ApiTestExtensions.Json);
        courtResponse.EnsureSuccessStatusCode();
        var court = await courtResponse.ReadAsync<CourtResponse>();

        var slots = Enum.GetValues<DayOfWeek>()
            .SelectMany(day => DailyTurns.Select(t => new PriceSlotRequest(day, t.Start, t.End, t.Price)))
            .ToList();
        (await owner.PutAsJsonAsync($"/api/clubs/{club.Id}/courts/{court.Id}/schedule",
            new WeeklyScheduleRequest(slots), ApiTestExtensions.Json)).EnsureSuccessStatusCode();

        if (!verified) return new TestClub(owner, club.Id, court.Id);

        // Verifying is a platform_admin action; tests set it directly.
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ClubsDbContext>().Clubs
            .Where(c => c.Id == club.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, ClubStatus.Verified));

        return new TestClub(owner, club.Id, court.Id);
    }

    public static void UseBearer(this HttpClient client, string accessToken)
        => client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

    /// <summary>
    /// A FillIn admin (platform_admin). The role is granted directly and picked up by a token refresh, which (like any
    /// refresh) doesn't repeat the 2FA step that a password login of an admin would ask for.
    /// </summary>
    public static async Task<HttpClient> CreatePlatformAdminAsync(this FillInApiFactory factory)
    {
        var admin = factory.CreateClient();
        var email = ApiTestExtensions.NewEmail();
        var registered = await admin.RegisterAsync(email: email);
        registered.EnsureSuccessStatusCode();
        var tokens = await registered.ReadTokensAsync();

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
            var user = await users.FindByEmailAsync(email) ?? throw new InvalidOperationException("Admin user not found.");
            (await users.AddToRoleAsync(user, RoleNames.PlatformAdmin)).ThrowIfFailed();
        }

        var refreshed = await admin.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(tokens.RefreshToken), ApiTestExtensions.Json);
        refreshed.EnsureSuccessStatusCode();
        admin.UseBearer((await refreshed.ReadTokensAsync()).AccessToken);
        return admin;
    }

    private static void ThrowIfFailed(this IdentityResult result)
    {
        if (!result.Succeeded) throw new InvalidOperationException(string.Join("; ", result.Errors.Select(e => e.Description)));
    }
}
