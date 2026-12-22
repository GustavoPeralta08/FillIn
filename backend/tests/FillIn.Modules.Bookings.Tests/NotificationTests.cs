using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using FillIn.Modules.Bookings.Application;
using FillIn.Modules.Bookings.Contracts;
using FillIn.Modules.Matches.Contracts;
using FillIn.Modules.Notifications.Contracts;
using FillIn.Modules.Notifications.Push;
using FillIn.Shared;
using FillIn.Shared.Contracts;
using FillIn.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;

namespace FillIn.Modules.Bookings.Tests;

[Collection(ApiCollection.Name)]
public sealed class NotificationTests(FillInApiFactory factory)
{
    [Fact]
    public async Task Paying_the_court_notifies_the_organizer_once_that_the_booking_is_confirmed()
    {
        var (organizer, booking) = await BookAsync();

        await ApplyCourtPaymentAsync(booking.Id);
        await ApplyCourtPaymentAsync(booking.Id); // a repeated webhook
        var center = await CenterAsync(organizer);

        var confirmed = Assert.Single(center.Items, n => n.Kind == NotificationKind.BookingConfirmed);
        Assert.Equal($"/pago?bookingId={booking.Id}", confirmed.Url);
        Assert.Contains("Club de Prueba", confirmed.Body);
        Assert.False(confirmed.Read);
        Assert.True(center.UnreadCount >= 1);
    }

    [Fact]
    public async Task The_last_player_completes_the_match_and_everyone_hears_it()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync(requiresOnlinePayment: false);
        var organizer = await factory.CreatePlayerAsync();
        var created = await organizer.PostAsJsonAsync("/api/matches",
            new CreateMatchRequest(club.CourtId, BookingTestData.TurnStart(factory, 0), 4, 1, PadelCategory.Fifth, MatchPaymentMode.Split),
            ApiTestExtensions.Json);
        var match = await created.ReadAsync<MatchResponse>();
        var player = await factory.CreatePlayerAsync();

        (await player.PostAsync($"/api/matches/{match.Id}/join", null)).EnsureSuccessStatusCode();

        foreach (var client in new[] { organizer, player })
        {
            var complete = Assert.Single((await CenterAsync(client)).Items, n => n.Kind == NotificationKind.MatchComplete);
            Assert.Equal($"/partidos/{match.Id}", complete.Url);
        }
    }

    [Fact]
    public async Task Reminders_warn_about_an_ending_hold_and_the_turn_ahead_only_once()
    {
        var (organizer, booking) = await BookAsync();

        // 8 minutes into the 10-minute hold.
        factory.Clock.Advance(TimeSpan.FromMinutes(8));
        await RunRemindersAsync();
        await RunRemindersAsync();
        var ending = (await CenterAsync(organizer)).Items.Where(n => n.Kind == NotificationKind.PaymentPending).ToList();

        await ApplyCourtPaymentAsync(booking.Id);
        factory.Clock.Advance(booking.StartsAt - factory.Clock.GetUtcNow() - TimeSpan.FromHours(1));
        await RunRemindersAsync();
        var reminder = Assert.Single((await CenterAsync(organizer)).Items, n => n.Kind == NotificationKind.Reminder);

        Assert.Single(ending);
        Assert.Contains("Pagá antes de las", ending[0].Body);
        Assert.StartsWith("Jugás hoy a las", reminder.Title);
    }

    [Fact]
    public async Task Marking_read_updates_the_unread_count()
    {
        var (organizer, booking) = await BookAsync();
        await ApplyCourtPaymentAsync(booking.Id);
        var item = (await CenterAsync(organizer)).Items[0];

        var one = await (await organizer.PostAsync($"/api/notifications/{item.Id}/read", null)).ReadAsync<UnreadCountResponse>();
        var all = await (await organizer.PostAsync("/api/notifications/read-all", null)).ReadAsync<UnreadCountResponse>();
        var stranger = await factory.CreatePlayerAsync();
        var notMine = await stranger.PostAsync($"/api/notifications/{item.Id}/read", null);

        Assert.True((await CenterAsync(organizer)).Items.Single(n => n.Id == item.Id).Read);
        Assert.Equal(0, all.Count);
        Assert.True(one.Count >= 0);
        Assert.Equal(HttpStatusCode.NotFound, notMine.StatusCode);
    }

    [Fact]
    public async Task Devices_subscribe_with_a_valid_web_push_subscription_or_a_native_token()
    {
        var player = await factory.CreatePlayerAsync();
        var keys = NewBrowserKeys();

        var web = await player.PutAsJsonAsync("/api/push/subscriptions",
            new { platform = "web", endpoint = "https://push.example.com/send/abc", keys = new { p256dh = keys.P256dh, auth = keys.Auth } },
            ApiTestExtensions.Json);
        var native = await player.PutAsJsonAsync("/api/push/subscriptions", new { platform = "android", token = "fcm-token-123" }, ApiTestExtensions.Json);
        var insecure = await player.PutAsJsonAsync("/api/push/subscriptions",
            new { platform = "web", endpoint = "http://push.example.com/x", keys = new { p256dh = keys.P256dh, auth = keys.Auth } },
            ApiTestExtensions.Json);
        var removed = await player.PostAsJsonAsync("/api/push/subscriptions/remove", new { token = "fcm-token-123" }, ApiTestExtensions.Json);

        Assert.Equal(HttpStatusCode.NoContent, web.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, native.StatusCode);
        Assert.Equal("invalid_push_subscription", await insecure.ReadErrorCodeAsync());
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
    }

    [Fact]
    public async Task History_lists_upcoming_bookings_with_my_payment_status()
    {
        var (organizer, booking) = await BookAsync();

        var upcoming = await (await organizer.GetAsync("/api/bookings/mine")).ReadAsync<List<MyBookingItem>>();
        var past = await (await organizer.GetAsync("/api/bookings/mine?when=past")).ReadAsync<List<MyBookingItem>>();

        var item = Assert.Single(upcoming, i => i.Id == booking.Id);
        Assert.True(item.IsOrganizer);
        Assert.Equal(30_000m, item.MyAmount);
        Assert.Equal(Domain.ParticipantPaymentStatus.Pending, item.MyPaymentStatus);
        Assert.Equal("Club de Prueba", item.Club.Name);
        Assert.DoesNotContain(past, i => i.Id == booking.Id);
    }

    [Fact]
    public void Web_push_payload_decrypts_with_the_browser_keys()
    {
        using var browser = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var authSecret = RandomNumberGenerator.GetBytes(16);
        var p256dh = WebEncoders.Base64UrlEncode(WebPushCrypto.PublicKeyBytes(browser.ExportParameters(false)));
        var plaintext = Encoding.UTF8.GetBytes("""{"title":"¡Partido completo!"}""");

        var body = WebPushCrypto.Encrypt(plaintext, p256dh, WebEncoders.Base64UrlEncode(authSecret));

        Assert.Equal(plaintext, Decrypt(body, browser, authSecret));
    }

    [Fact]
    public void Vapid_header_is_an_es256_jwt_signed_with_the_server_key()
    {
        using var server = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var parameters = server.ExportParameters(true);
        var options = new WebPushOptions
        {
            Subject = "mailto:soporte@fillin.test",
            PublicKey = WebEncoders.Base64UrlEncode(WebPushCrypto.PublicKeyBytes(parameters)),
            PrivateKey = WebEncoders.Base64UrlEncode(parameters.D!),
        };

        var header = WebPushCrypto.VapidAuthorization("https://fcm.googleapis.com/fcm/send/abc", options, DateTimeOffset.UnixEpoch);
        var jwt = header["vapid t=".Length..header.IndexOf(',')];
        var parts = jwt.Split('.');
        var claims = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(parts[1]));

        Assert.EndsWith($"k={options.PublicKey}", header);
        Assert.Contains("\"aud\":\"https://fcm.googleapis.com\"", claims);
        Assert.True(server.VerifyData(Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}"), WebEncoders.Base64UrlDecode(parts[2]), HashAlgorithmName.SHA256));
    }

    [Fact]
    public void Notification_times_read_naturally()
    {
        var now = CordobaUtc(2026, 12, 9, 10, 0);
        Assert.Equal("hoy a las 19:30", BookingNotices.When(CordobaUtc(2026, 12, 9, 19, 30), now));
        Assert.Equal("mañana a las 09:00", BookingNotices.When(CordobaUtc(2026, 12, 10, 9, 0), now));
        Assert.Equal("el viernes 11/12 a las 21:00", BookingNotices.When(CordobaUtc(2026, 12, 11, 21, 0), now));
        Assert.Equal("$ 7.500", BookingNotices.Ars(7500m));
        Assert.Equal("$ 3.333,34", BookingNotices.Ars(3333.34m));
    }

    // ---- helpers

    private static DateTime CordobaUtc(int y, int m, int d, int h, int min) => new DateTime(y, m, d, h, min, 0, DateTimeKind.Utc).AddHours(3);

    private async Task<(HttpClient Organizer, BookingResponse Booking)> BookAsync()
    {
        var club = await factory.CreateVerifiedClubWithCourtAsync();
        var organizer = await factory.CreatePlayerAsync();
        var response = await organizer.BookAsync(club.CourtId, BookingTestData.TurnStart(factory, 0));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (organizer, await response.ReadAsync<BookingResponse>());
    }

    private async Task ApplyCourtPaymentAsync(Guid bookingId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IBookingPayments>().ApplyApprovedPaymentAsync(bookingId, null);
    }

    private async Task RunRemindersAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<BookingReminders>().RunAsync(CancellationToken.None);
    }

    private static async Task<NotificationListResponse> CenterAsync(HttpClient client)
        => await (await client.GetAsync("/api/notifications")).ReadAsync<NotificationListResponse>();

    private static (string P256dh, string Auth) NewBrowserKeys()
    {
        using var key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        return (WebEncoders.Base64UrlEncode(WebPushCrypto.PublicKeyBytes(key.ExportParameters(false))),
            WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(16)));
    }

    /// <summary>What the browser does (RFC 8291), written independently of the sender.</summary>
    private static byte[] Decrypt(byte[] body, ECDiffieHellman browser, byte[] authSecret)
    {
        var salt = body[..16];
        Assert.Equal(4096u, BinaryPrimitives.ReadUInt32BigEndian(body.AsSpan(16, 4)));
        var keyLength = body[20];
        var serverPublic = body[21..(21 + keyLength)];
        var ciphertext = body[(21 + keyLength)..];

        using var server = ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = serverPublic[1..33], Y = serverPublic[33..] },
        });
        var browserPublic = WebPushCrypto.PublicKeyBytes(browser.ExportParameters(false));
        var shared = browser.DeriveRawSecretAgreement(server.PublicKey);

        var info = Encoding.ASCII.GetBytes("WebPush: info\0").Concat(browserPublic).Concat(serverPublic).ToArray();
        var ikm = HKDF.DeriveKey(HashAlgorithmName.SHA256, shared, 32, authSecret, info);
        var key = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 16, salt, Encoding.ASCII.GetBytes("Content-Encoding: aes128gcm\0"));
        var nonce = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 12, salt, Encoding.ASCII.GetBytes("Content-Encoding: nonce\0"));

        var record = new byte[ciphertext.Length - 16];
        using var aes = new AesGcm(key, 16);
        aes.Decrypt(nonce, ciphertext[..^16], ciphertext[^16..], record);
        Assert.Equal(0x02, record[^1]);
        return record[..^1];
    }
}
