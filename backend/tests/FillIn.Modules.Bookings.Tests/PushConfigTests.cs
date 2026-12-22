using System.Net.Http.Json;
using FillIn.Modules.Notifications.Contracts;
using FillIn.Testing;
using Microsoft.AspNetCore.Hosting;

namespace FillIn.Modules.Bookings.Tests;

/// <summary>The profile shows push as available only when the server has VAPID keys.</summary>
[Collection(ApiCollection.Name)]
public sealed class PushConfigTests(FillInApiFactory factory)
{
    [Fact]
    public async Task Without_keys_the_public_key_is_null_so_the_app_shows_push_unavailable()
    {
        using var app = factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("Notifications:WebPush:PublicKey", "");
            b.UseSetting("Notifications:WebPush:PrivateKey", "");
        });

        var config = await app.CreateClient().GetFromJsonAsync<PushConfigResponse>("/api/push/config", ApiTestExtensions.Json);

        Assert.Null(config!.WebPushPublicKey);
    }

    [Fact]
    public async Task With_keys_and_a_contact_the_public_key_is_published_never_the_private_one()
    {
        using var app = factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("Notifications:WebPush:Subject", "mailto:soporte@fillin.app");
            b.UseSetting("Notifications:WebPush:PublicKey", "BPublicKeyForTest");
            b.UseSetting("Notifications:WebPush:PrivateKey", "private-secret-for-test");
        });

        var response = await app.CreateClient().GetAsync("/api/push/config");
        var text = await response.Content.ReadAsStringAsync();

        Assert.Contains("BPublicKeyForTest", text);
        Assert.DoesNotContain("private-secret-for-test", text);
    }

    [Fact]
    public async Task Keys_without_a_contact_subject_leave_push_off()
    {
        using var app = factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("Notifications:WebPush:Subject", "");
            b.UseSetting("Notifications:WebPush:PublicKey", "BPublicKeyForTest");
            b.UseSetting("Notifications:WebPush:PrivateKey", "private-secret-for-test");
        });

        var config = await app.CreateClient().GetFromJsonAsync<PushConfigResponse>("/api/push/config", ApiTestExtensions.Json);

        Assert.Null(config!.WebPushPublicKey);
    }
}
