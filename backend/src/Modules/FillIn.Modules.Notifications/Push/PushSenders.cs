using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using FillIn.Modules.Notifications.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FillIn.Modules.Notifications.Push;

/// <summary>What the device shows (also the payload the service worker reads).</summary>
public sealed record PushMessage(Guid Id, string Kind, string Title, string Body, string Url);

public enum PushResult
{
    Sent,
    /// <summary>The subscription no longer exists (uninstalled, permission revoked): delete it.</summary>
    Gone,
    Failed,
    /// <summary>This channel isn't configured on the server.</summary>
    Skipped,
}

public interface IPushSender
{
    bool Handles(PushPlatform platform);
    Task<PushResult> SendAsync(PushSubscription subscription, PushMessage message, CancellationToken cancellationToken);
}

/// <summary>Browsers (Chrome, Edge, Firefox, Safari 16.4+) through their push services.</summary>
internal sealed class WebPushSender(
    HttpClient http,
    IOptions<WebPushOptions> options,
    TimeProvider clock,
    ILogger<WebPushSender> logger) : IPushSender
{
    public bool Handles(PushPlatform platform) => platform == PushPlatform.Web;

    public async Task<PushResult> SendAsync(PushSubscription subscription, PushMessage message, CancellationToken ct)
    {
        var settings = options.Value;
        if (!settings.IsConfigured || subscription.P256dh is null || subscription.Auth is null)
        {
            return PushResult.Skipped;
        }

        var payload = JsonSerializer.SerializeToUtf8Bytes(message, JsonSerializerOptions.Web);
        using var request = new HttpRequestMessage(HttpMethod.Post, subscription.Address)
        {
            Content = new ByteArrayContent(WebPushCrypto.Encrypt(payload, subscription.P256dh, subscription.Auth)),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        request.Content.Headers.ContentEncoding.Add("aes128gcm");
        request.Headers.TryAddWithoutValidation("Authorization", WebPushCrypto.VapidAuthorization(subscription.Address, settings, clock.GetUtcNow()));
        request.Headers.TryAddWithoutValidation("TTL", "86400");
        request.Headers.TryAddWithoutValidation("Urgency", "high");

        try
        {
            using var response = await http.SendAsync(request, ct);
            if (response.IsSuccessStatusCode) return PushResult.Sent;
            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone) return PushResult.Gone;
            logger.LogWarning("Web push to {Host} failed: {Status}", new Uri(subscription.Address).Host, (int)response.StatusCode);
            return PushResult.Failed;
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Web push to {Host} failed", new Uri(subscription.Address).Host);
            return PushResult.Failed;
        }
    }
}

/// <summary>
/// STUB for the Capacitor app (Android via FCM, iOS via APNs). Device tokens are already stored
/// by the API; sending needs the Firebase service account / APNs key and is not built yet.
/// TODO: implement with FCM HTTP v1 (it also delivers to iOS when the app uses Firebase Messaging).
/// </summary>
internal sealed class NativePushSender(ILogger<NativePushSender> logger) : IPushSender
{
    public bool Handles(PushPlatform platform) => platform is PushPlatform.Android or PushPlatform.Ios;

    public Task<PushResult> SendAsync(PushSubscription subscription, PushMessage message, CancellationToken ct)
    {
        logger.LogInformation("[STUB native push] {Platform}: {Title}", subscription.Platform, message.Title);
        return Task.FromResult(PushResult.Skipped);
    }
}
