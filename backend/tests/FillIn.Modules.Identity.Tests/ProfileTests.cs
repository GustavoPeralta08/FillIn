using System.Net;
using System.Net.Http.Json;
using FillIn.Modules.Identity.Contracts;
using FillIn.Modules.Identity.Domain;
using FillIn.Testing;

namespace FillIn.Modules.Identity.Tests;

[Collection(ApiCollection.Name)]
public sealed class ProfileTests(FillInApiFactory factory)
{
    [Fact]
    public async Task Player_changes_their_name()
    {
        var client = await factory.CreateAuthenticatedClientAsync(email: ApiTestExtensions.NewEmail());

        var tooShort = await client.PutAsJsonAsync("/api/me", new UpdateProfileRequest(" A "), ApiTestExtensions.Json);
        var renamed = await (await client.PutAsJsonAsync("/api/me", new UpdateProfileRequest("  Ana Pérez "), ApiTestExtensions.Json))
            .ReadAsync<ProfileResponse>();

        Assert.Equal("invalid_name", await tooShort.ReadErrorCodeAsync());
        Assert.Equal("Ana Pérez", renamed.Name);
    }

    [Fact]
    public async Task New_email_takes_effect_only_with_the_code_sent_to_it_and_is_verified()
    {
        var client = await factory.CreateAuthenticatedClientAsync(email: ApiTestExtensions.NewEmail());
        var newEmail = ApiTestExtensions.NewEmail();

        var requested = await client.PostAsJsonAsync("/api/me/contact/change",
            new ContactChangeRequest(OtpChannel.Email, newEmail), ApiTestExtensions.Json);
        var before = await (await client.GetAsync("/api/me")).ReadAsync<ProfileResponse>();
        var wrong = await client.PostAsJsonAsync("/api/me/contact/confirm",
            new ContactChangeConfirmRequest(OtpChannel.Email, newEmail, "000000"), ApiTestExtensions.Json);
        var confirmed = await client.PostAsJsonAsync("/api/me/contact/confirm",
            new ContactChangeConfirmRequest(OtpChannel.Email, newEmail, factory.Notifications.LastCodeSentTo(newEmail)), ApiTestExtensions.Json);

        Assert.Equal(HttpStatusCode.OK, requested.StatusCode);
        Assert.NotEqual(newEmail, before.Email);
        Assert.Equal("contact_code_invalid", await wrong.ReadErrorCodeAsync());
        var after = await confirmed.ReadAsync<ProfileResponse>();
        Assert.Equal(newEmail, after.Email);
        Assert.True(after.EmailVerified);
    }

    [Fact]
    public async Task Changing_to_a_phone_someone_else_uses_is_rejected()
    {
        var phone = ApiTestExtensions.NewPhone();
        await factory.CreateAuthenticatedClientAsync(phone: phone);
        var client = await factory.CreateAuthenticatedClientAsync(email: ApiTestExtensions.NewEmail());

        var response = await client.PostAsJsonAsync("/api/me/contact/change",
            new ContactChangeRequest(OtpChannel.Phone, phone), ApiTestExtensions.Json);

        Assert.Equal("phone_taken", await response.ReadErrorCodeAsync());
    }
}
