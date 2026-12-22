using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FillIn.Modules.Identity.Contracts;
using FillIn.Shared.Development;
using FillIn.Testing;

namespace FillIn.Modules.Identity.Tests;

/// <summary>Profile photo: validated by content and size, stored outside the database, and carried in the session token.</summary>
[Collection(ApiCollection.Name)]
public sealed class AvatarTests(FillInApiFactory factory)
{
    private static readonly byte[] Png = PlaceholderPng.Court(64, 64, (200, 40, 40), (120, 20, 20), footballLines: false);

    [Fact]
    public async Task A_player_without_a_photo_gets_none_so_the_app_shows_the_placeholder()
    {
        var client = await factory.CreateAuthenticatedClientAsync(email: ApiTestExtensions.NewEmail());

        var profile = await (await client.GetAsync("/api/me")).ReadAsync<ProfileResponse>();

        Assert.Null(profile.AvatarUrl);
    }

    [Fact]
    public async Task Uploading_a_photo_stores_it_shows_it_in_the_profile_and_in_the_next_session_token()
    {
        var email = ApiTestExtensions.NewEmail();
        var client = await factory.CreateAuthenticatedClientAsync(email: email);

        var response = await UploadAsync(client, Png, "yo.png");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var profile = await response.ReadAsync<ProfileResponse>();
        Assert.NotNull(profile.AvatarUrl);
        Assert.StartsWith("/media/avatars/", profile.AvatarUrl);
        Assert.Equal(Png, await (await client.GetAsync(profile.AvatarUrl)).Content.ReadAsByteArrayAsync());

        var tokens = await (await factory.CreateClient().LoginAsync(email)).ReadTokensAsync();
        Assert.Equal(profile.AvatarUrl, Claim(tokens.AccessToken, "picture"));
    }

    [Fact]
    public async Task A_new_photo_replaces_the_old_file_and_removing_it_goes_back_to_none()
    {
        var client = await factory.CreateAuthenticatedClientAsync(email: ApiTestExtensions.NewEmail());
        var first = (await (await UploadAsync(client, Png, "a.png")).ReadAsync<ProfileResponse>()).AvatarUrl!;

        var second = (await (await UploadAsync(client, Png, "b.png")).ReadAsync<ProfileResponse>()).AvatarUrl!;
        var removed = await (await client.DeleteAsync("/api/me/avatar")).ReadAsync<ProfileResponse>();

        Assert.NotEqual(first, second);   // a new URL, so no cache shows the old photo
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(first)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(second)).StatusCode);
        Assert.Null(removed.AvatarUrl);
    }

    [Fact]
    public async Task Files_that_are_not_images_or_are_too_big_are_rejected()
    {
        var client = await factory.CreateAuthenticatedClientAsync(email: ApiTestExtensions.NewEmail());

        var script = await UploadAsync(client, Encoding.UTF8.GetBytes("<script>alert(1)</script>"), "foto.jpg");
        var huge = Png.Concat(new byte[2 * 1024 * 1024]).ToArray();
        var tooBig = await UploadAsync(client, huge, "grande.png");
        var anonymous = await UploadAsync(factory.CreateClient(), Png, "x.png");

        Assert.Equal("invalid_avatar_type", await script.ReadErrorCodeAsync());
        Assert.Equal("avatar_too_large", await tooBig.ReadErrorCodeAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    }

    private static Task<HttpResponseMessage> UploadAsync(HttpClient client, byte[] bytes, string fileName)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");   // never trusted: the server reads the bytes
        return client.PostAsync("/api/me/avatar", new MultipartFormDataContent { { file, "file", fileName } });
    }

    private static string? Claim(string jwt, string name)
    {
        var payload = jwt.Split('.')[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
        using var doc = JsonDocument.Parse(Convert.FromBase64String(payload));
        return doc.RootElement.TryGetProperty(name, out var value) ? value.GetString() : null;
    }
}
