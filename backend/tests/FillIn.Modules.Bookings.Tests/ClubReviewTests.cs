using System.Net;
using System.Net.Http.Json;
using FillIn.Modules.Clubs.Contracts;
using FillIn.Modules.Clubs.Domain;
using FillIn.Testing;

namespace FillIn.Modules.Bookings.Tests;

/// <summary>A new club waits for a FillIn admin: players only see it once it is approved.</summary>
[Collection(ApiCollection.Name)]
public sealed class ClubReviewTests(FillInApiFactory factory)
{
    [Fact]
    public async Task A_new_club_is_pending_and_hidden_until_an_admin_approves_it()
    {
        var club = await factory.CreateClubWithCourtAsync();
        var admin = await factory.CreatePlatformAdminAsync();
        Assert.DoesNotContain(await DirectoryAsync(), c => c.Id == club.ClubId);

        var pending = await (await admin.GetAsync("/api/admin/clubs?status=pending")).ReadAsync<List<AdminClubResponse>>();
        var listed = Assert.Single(pending, c => c.Club.Id == club.ClubId);
        Assert.Equal(ClubStatus.Pending, listed.Club.Status);
        Assert.NotNull(listed.OwnerEmail);
        Assert.Equal(1, listed.CourtCount);

        var approved = await SetStatusAsync(admin, club.ClubId, new ClubStatusRequest(ClubStatus.Verified));

        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        var body = await approved.ReadAsync<ClubResponse>();
        Assert.Equal(ClubStatus.Verified, body.Status);
        Assert.NotNull(body.ReviewedAt);
        Assert.Contains(await DirectoryAsync(), c => c.Id == club.ClubId);
    }

    [Fact]
    public async Task Rejecting_needs_a_reason_the_owner_can_read_and_fixing_the_club_resubmits_it()
    {
        var club = await factory.CreateClubWithCourtAsync();
        var admin = await factory.CreatePlatformAdminAsync();

        var withoutReason = await SetStatusAsync(admin, club.ClubId, new ClubStatusRequest(ClubStatus.Rejected));
        Assert.Equal(HttpStatusCode.BadRequest, withoutReason.StatusCode);
        Assert.Equal("rejection_reason_required", await withoutReason.ReadErrorCodeAsync());

        const string reason = "La dirección no coincide con la del club. Corregila, por favor.";
        Assert.Equal(HttpStatusCode.OK, (await SetStatusAsync(admin, club.ClubId, new ClubStatusRequest(ClubStatus.Rejected, reason))).StatusCode);

        var seenByOwner = await (await club.Owner.GetAsync($"/api/clubs/{club.ClubId}")).ReadAsync<ClubResponse>();
        Assert.Equal(ClubStatus.Rejected, seenByOwner.Status);
        Assert.Equal(reason, seenByOwner.RejectionReason);
        Assert.DoesNotContain(await DirectoryAsync(), c => c.Id == club.ClubId);

        var fixedClub = await club.Owner.PutAsJsonAsync($"/api/clubs/{club.ClubId}",
            new ClubRequest("Club de Prueba", "Av. Hipólito Yrigoyen 456", "Nueva Córdoba", 100m, 24), ApiTestExtensions.Json);
        var resubmitted = await fixedClub.ReadAsync<ClubResponse>();
        Assert.Equal(ClubStatus.Pending, resubmitted.Status);
        Assert.Null(resubmitted.RejectionReason);
    }

    [Fact]
    public async Task Only_platform_admins_review_clubs()
    {
        var club = await factory.CreateClubWithCourtAsync();
        var player = await factory.CreatePlayerAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await player.GetAsync("/api/admin/clubs")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await club.Owner.GetAsync("/api/admin/clubs")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await SetStatusAsync(club.Owner, club.ClubId, new ClubStatusRequest(ClubStatus.Verified))).StatusCode);
    }

    [Fact]
    public async Task The_dev_approve_shortcut_does_not_exist_outside_development()
    {
        var club = await factory.CreateClubWithCourtAsync();

        var response = await club.Owner.PostAsync($"/api/clubs/{club.ClubId}/dev-approve", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static Task<HttpResponseMessage> SetStatusAsync(HttpClient client, Guid clubId, ClubStatusRequest request)
        => client.PutAsJsonAsync($"/api/admin/clubs/{clubId}/status", request, ApiTestExtensions.Json);

    private async Task<List<ClubDirectoryEntry>> DirectoryAsync()
        => await (await factory.CreateClient().GetAsync("/api/clubs/directory")).ReadAsync<List<ClubDirectoryEntry>>();
}
