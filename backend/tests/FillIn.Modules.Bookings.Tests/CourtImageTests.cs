using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FillIn.Modules.Bookings.Contracts;
using FillIn.Modules.Clubs.Contracts;
using FillIn.Testing;

namespace FillIn.Modules.Bookings.Tests;

[Collection(ApiCollection.Name)]
public sealed class CourtImageTests(FillInApiFactory factory)
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0, 1, 2, 3];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 1, 2];
    private static readonly byte[] Webp = [.. "RIFF"u8, 20, 0, 0, 0, .. "WEBP"u8, 1, 2, 3, 4];

    [Fact]
    public async Task The_club_uploads_jpg_png_and_webp_and_players_can_load_them()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();

        var jpeg = await UploadAsync(club, Jpeg, "cancha.jpg", "image/jpeg");
        var png = await UploadAsync(club, Png, "cancha.png", "image/png");
        var webp = await UploadAsync(club, Webp, "cancha.webp", "image/webp");

        Assert.Equal(HttpStatusCode.Created, jpeg.StatusCode);
        var image = await jpeg.ReadAsync<CourtImageResponse>();
        Assert.EndsWith(".jpg", image.Url);
        Assert.EndsWith(".png", (await png.ReadAsync<CourtImageResponse>()).Url);
        Assert.EndsWith(".webp", (await webp.ReadAsync<CourtImageResponse>()).Url);

        var file = await factory.CreateClient().GetAsync(image.Url);       // anonymous: it's a public photo
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.Equal("image/jpeg", file.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", file.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal(Jpeg, await file.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Court_list_search_and_detail_show_the_photos_cover_first()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var first = await (await UploadAsync(club, Jpeg, "a.jpg", "image/jpeg")).ReadAsync<CourtImageResponse>();
        var second = await (await UploadAsync(club, Png, "b.png", "image/png")).ReadAsync<CourtImageResponse>();

        var panel = await (await club.Owner.GetAsync($"/api/clubs/{club.ClubId}/courts")).ReadAsync<List<CourtResponse>>();
        Assert.Equal([first.Url, second.Url], panel.Single().Images.Select(i => i.Url));

        var date = BookingTestData.TestDate(factory).ToString("yyyy-MM-dd");
        var search = await (await factory.CreateClient().GetAsync($"/api/courts/search?sport=padel&date={date}&clubId={club.ClubId}"))
            .ReadAsync<CourtSearchResponse>();
        Assert.Equal([first.Url, second.Url], search.Results.Single().Court.Images);

        var detail = await (await factory.CreateClient().GetAsync($"/api/courts/{club.CourtId}")).ReadAsync<CourtDetailResponse>();
        Assert.Equal("Cancha 1", detail.Name);
        Assert.Equal("Club de Prueba", detail.Club.Name);
        Assert.Equal([first.Url, second.Url], detail.Images.Select(i => i.Url));
    }

    [Fact]
    public async Task A_court_without_photos_has_an_empty_list_and_an_unknown_court_is_404()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();

        var detail = await (await factory.CreateClient().GetAsync($"/api/courts/{club.CourtId}")).ReadAsync<CourtDetailResponse>();

        Assert.Empty(detail.Images);
        Assert.Equal(HttpStatusCode.NotFound, (await factory.CreateClient().GetAsync($"/api/courts/{Guid.NewGuid()}")).StatusCode);
    }

    [Theory]
    [InlineData("not an image at all", "cancha.jpg", "image/jpeg")]           // a lie in name and Content-Type
    [InlineData("<svg xmlns='http://www.w3.org/2000/svg'><script/></svg>", "cancha.svg", "image/svg+xml")]
    [InlineData("GIF89a......", "cancha.gif", "image/gif")]
    public async Task Files_that_are_not_jpg_png_or_webp_are_rejected(string content, string name, string contentType)
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();

        var response = await UploadAsync(club, System.Text.Encoding.ASCII.GetBytes(content), name, contentType);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_image_type", await response.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task Photos_over_5_MB_and_empty_files_are_rejected_and_nothing_is_stored()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var big = new byte[5 * 1024 * 1024 + 1];
        Jpeg.CopyTo(big, 0);

        var tooBig = await UploadAsync(club, big, "grande.jpg", "image/jpeg");
        var empty = await UploadAsync(club, [], "vacia.jpg", "image/jpeg");
        var noFile = await club.Owner.PostAsync($"/api/clubs/{club.ClubId}/courts/{club.CourtId}/images", new MultipartFormDataContent { { new StringContent("hola"), "nota" } });   // a form with no "file"

        Assert.Equal("image_too_large", await tooBig.ReadErrorCodeAsync());
        Assert.Equal("image_required", await empty.ReadErrorCodeAsync());
        Assert.Equal("image_required", await noFile.ReadErrorCodeAsync());
        var court = (await (await club.Owner.GetAsync($"/api/clubs/{club.ClubId}/courts")).ReadAsync<List<CourtResponse>>()).Single();
        Assert.Empty(court.Images);
    }

    [Fact]
    public async Task A_court_holds_at_most_10_photos()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        for (var i = 0; i < 10; i++) (await UploadAsync(club, Jpeg, "x.jpg", "image/jpeg")).EnsureSuccessStatusCode();

        var eleventh = await UploadAsync(club, Jpeg, "x.jpg", "image/jpeg");

        Assert.Equal(HttpStatusCode.Conflict, eleventh.StatusCode);
        Assert.Equal("too_many_images", await eleventh.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task Deleting_a_photo_removes_it_from_the_court_and_from_storage()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var keep = await (await UploadAsync(club, Jpeg, "a.jpg", "image/jpeg")).ReadAsync<CourtImageResponse>();
        var drop = await (await UploadAsync(club, Png, "b.png", "image/png")).ReadAsync<CourtImageResponse>();

        var deleted = await club.Owner.DeleteAsync($"/api/clubs/{club.ClubId}/courts/{club.CourtId}/images/{drop.Id}");
        var again = await club.Owner.DeleteAsync($"/api/clubs/{club.ClubId}/courts/{club.CourtId}/images/{drop.Id}");

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await factory.CreateClient().GetAsync(drop.Url)).StatusCode);
        var detail = await (await factory.CreateClient().GetAsync($"/api/courts/{club.CourtId}")).ReadAsync<CourtDetailResponse>();
        Assert.Equal([keep.Url], detail.Images.Select(i => i.Url));
    }

    [Fact]
    public async Task Only_the_clubs_own_admin_can_upload_or_delete()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var otherClub = await factory.CreateVerifiedClubWithCourtAsync();
        var photo = await (await UploadAsync(club, Jpeg, "a.jpg", "image/jpeg")).ReadAsync<CourtImageResponse>();
        var url = $"/api/clubs/{club.ClubId}/courts/{club.CourtId}/images";

        var foreignUpload = await otherClub.Owner.PostAsync(url, Form(Jpeg, "a.jpg", "image/jpeg"));
        var playerUpload = await (await factory.CreatePlayerAsync()).PostAsync(url, Form(Jpeg, "a.jpg", "image/jpeg"));
        var anonymousUpload = await factory.CreateClient().PostAsync(url, Form(Jpeg, "a.jpg", "image/jpeg"));
        var foreignDelete = await otherClub.Owner.DeleteAsync($"{url}/{photo.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, foreignUpload.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, playerUpload.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousUpload.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, foreignDelete.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateClient().GetAsync(photo.Url)).StatusCode);   // still there
    }

    private Task<HttpResponseMessage> UploadAsync(TestClub club, byte[] bytes, string fileName, string contentType)
        => club.Owner.PostAsync($"/api/clubs/{club.ClubId}/courts/{club.CourtId}/images", Form(bytes, fileName, contentType));

    private static MultipartFormDataContent Form(byte[] bytes, string fileName, string contentType)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        return new MultipartFormDataContent { { file, "file", fileName } };
    }
}
