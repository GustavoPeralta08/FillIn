using System.Net;
using System.Net.Http.Json;
using FillIn.Modules.Clubs.Contracts;
using FillIn.Modules.Identity.Contracts;
using FillIn.Modules.Identity.Domain;
using FillIn.Shared.Security;
using FillIn.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FillIn.Modules.Identity.Tests;

[Collection(ApiCollection.Name)]
public sealed class TwoFactorTests(FillInApiFactory factory)
{
    [Fact]
    public async Task Without_2fa_login_is_unchanged()
    {
        var email = ApiTestExtensions.NewEmail();
        await factory.CreateClient().RegisterAsync(email);

        var response = await factory.CreateClient().LoginAsync(email);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(string.IsNullOrEmpty((await response.ReadTokensAsync()).AccessToken));
    }

    [Fact]
    public async Task A_player_sets_up_2fa_and_then_needs_the_code_to_log_in()
    {
        var (email, player, setup) = await EnrolledPlayerAsync();

        var login = await factory.CreateClient().LoginAsync(email);
        Assert.Equal(HttpStatusCode.Accepted, login.StatusCode);                        // no tokens yet
        var challenge = await login.ReadAsync<TwoFactorChallengeResponse>();
        Assert.False(challenge.SetupRequired);

        var wrong = await Verify(challenge, code: Totp.Wrong(setup.SharedKey));
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Equal("invalid_two_factor_code", await wrong.ReadErrorCodeAsync());

        var ok = await Verify(challenge, code: Totp.Now(setup.SharedKey));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var tokens = await ok.ReadTokensAsync();
        var me = factory.CreateClient();
        me.UseBearer(tokens.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await me.GetAsync("/api/me")).StatusCode);
        _ = player;
    }

    [Fact]
    public async Task The_setup_returns_a_key_and_a_qr_uri_and_enabling_needs_a_correct_code()
    {
        var player = await factory.CreateAuthenticatedClientAsync(ApiTestExtensions.NewEmail());

        var setup = await (await player.PostAsJsonAsync("/api/auth/2fa/setup", new TwoFactorSetupRequest(null), ApiTestExtensions.Json)).ReadAsync<TwoFactorSetupResponse>();

        Assert.StartsWith("otpauth://totp/FillIn:", setup.OtpAuthUri);
        Assert.Contains("issuer=FillIn", setup.OtpAuthUri);
        Assert.Contains("secret=", setup.OtpAuthUri);
        var bad = await player.PostAsJsonAsync("/api/auth/2fa/enable", new TwoFactorEnableRequest(null, Totp.Wrong(setup.SharedKey)), ApiTestExtensions.Json);
        Assert.Equal("invalid_two_factor_code", await bad.ReadErrorCodeAsync());
        Assert.False((await player.GetFromJsonAsync<TwoFactorStatusResponse>("/api/auth/2fa", ApiTestExtensions.Json))!.Enabled);

        var enabled = await player.PostAsJsonAsync("/api/auth/2fa/enable", new TwoFactorEnableRequest(null, Totp.Now(setup.SharedKey)), ApiTestExtensions.Json);

        var body = await enabled.ReadAsync<TwoFactorEnabledResponse>();
        Assert.Equal(10, body.RecoveryCodes.Count);
        Assert.Null(body.Tokens);                                                       // already signed in
        var status = (await player.GetFromJsonAsync<TwoFactorStatusResponse>("/api/auth/2fa", ApiTestExtensions.Json))!;
        Assert.True(status.Enabled);
        Assert.False(status.Required);
        Assert.Equal(10, status.RecoveryCodesLeft);
    }

    [Fact]
    public async Task Enabling_without_starting_the_setup_and_setting_up_twice_are_refused()
    {
        var player = await factory.CreateAuthenticatedClientAsync(ApiTestExtensions.NewEmail());

        var early = await player.PostAsJsonAsync("/api/auth/2fa/enable", new TwoFactorEnableRequest(null, "123456"), ApiTestExtensions.Json);
        Assert.Equal("two_factor_setup_not_started", await early.ReadErrorCodeAsync());

        var setup = await (await player.PostAsJsonAsync("/api/auth/2fa/setup", new TwoFactorSetupRequest(null), ApiTestExtensions.Json)).ReadAsync<TwoFactorSetupResponse>();
        (await player.PostAsJsonAsync("/api/auth/2fa/enable", new TwoFactorEnableRequest(null, Totp.Now(setup.SharedKey)), ApiTestExtensions.Json)).EnsureSuccessStatusCode();

        var again = await player.PostAsJsonAsync("/api/auth/2fa/setup", new TwoFactorSetupRequest(null), ApiTestExtensions.Json);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("two_factor_already_enabled", await again.ReadErrorCodeAsync());
    }

    [Fact]
    public async Task A_recovery_code_logs_in_once()
    {
        var (email, _, setup) = await EnrolledPlayerAsync();
        var recovery = setup.RecoveryCodes[0];

        var first = await Verify(await ChallengeAsync(email), recoveryCode: recovery);
        var second = await Verify(await ChallengeAsync(email), recoveryCode: recovery);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, second.StatusCode);
    }

    [Fact]
    public async Task Wrong_codes_lock_the_account_like_wrong_passwords()
    {
        var (email, _, setup) = await EnrolledPlayerAsync();
        var challenge = await ChallengeAsync(email);

        HttpResponseMessage last = null!;
        for (var i = 0; i < 5; i++) last = await Verify(challenge, code: Totp.Wrong(setup.SharedKey));

        Assert.Equal(HttpStatusCode.Locked, last.StatusCode);
        Assert.Equal(HttpStatusCode.Locked, (await Verify(challenge, code: Totp.Now(setup.SharedKey))).StatusCode);   // even the right code
    }

    [Fact]
    public async Task A_forged_or_foreign_challenge_is_rejected()
    {
        var (_, _, setup) = await EnrolledPlayerAsync();

        var forged = await Verify(new TwoFactorChallengeResponse(false, "CfDJ8-not-a-real-token", DateTime.UtcNow), code: Totp.Now(setup.SharedKey));
        var missing = await factory.CreateClient().PostAsJsonAsync("/api/auth/2fa/login", new TwoFactorLoginRequest(null, "123456", null), ApiTestExtensions.Json);

        Assert.Equal("two_factor_challenge_invalid", await forged.ReadErrorCodeAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, missing.StatusCode);
    }

    [Fact]
    public async Task A_setup_challenge_cannot_be_used_to_log_in_and_a_login_challenge_cannot_enroll()
    {
        var (admin, adminEmail) = await ClubAdminAsync();
        var setupChallenge = await (await factory.CreateClient().LoginAsync(adminEmail)).ReadAsync<TwoFactorChallengeResponse>();
        var (email, _, _) = await EnrolledPlayerAsync();
        var loginChallenge = await ChallengeAsync(email);

        var asLogin = await Verify(setupChallenge, code: "123456");
        var asSetup = await factory.CreateClient().PostAsJsonAsync("/api/auth/2fa/setup", new TwoFactorSetupRequest(loginChallenge.ChallengeToken), ApiTestExtensions.Json);

        Assert.Equal(HttpStatusCode.Unauthorized, asLogin.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, asSetup.StatusCode);
        _ = admin;
    }

    [Fact]
    public async Task Setup_and_enable_need_a_session_or_a_challenge()
    {
        var anonymous = factory.CreateClient();

        var setup = await anonymous.PostAsJsonAsync("/api/auth/2fa/setup", new TwoFactorSetupRequest(null), ApiTestExtensions.Json);
        var enable = await anonymous.PostAsJsonAsync("/api/auth/2fa/enable", new TwoFactorEnableRequest(null, "123456"), ApiTestExtensions.Json);
        var status = await anonymous.GetAsync("/api/auth/2fa");

        Assert.Equal(HttpStatusCode.Unauthorized, setup.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, enable.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, status.StatusCode);
    }

    [Fact]
    public async Task A_club_admin_cannot_finish_logging_in_until_they_enable_2fa_and_then_always_needs_the_code()
    {
        var (_, email) = await ClubAdminAsync();

        var login = await factory.CreateClient().LoginAsync(email);
        Assert.Equal(HttpStatusCode.Accepted, login.StatusCode);
        var challenge = await login.ReadAsync<TwoFactorChallengeResponse>();
        Assert.True(challenge.SetupRequired);

        // The enrolment happens with the challenge: no session exists yet.
        var anonymous = factory.CreateClient();
        var setup = await (await anonymous.PostAsJsonAsync("/api/auth/2fa/setup", new TwoFactorSetupRequest(challenge.ChallengeToken), ApiTestExtensions.Json)).ReadAsync<TwoFactorSetupResponse>();
        var enabled = await (await anonymous.PostAsJsonAsync("/api/auth/2fa/enable",
            new TwoFactorEnableRequest(challenge.ChallengeToken, Totp.Now(setup.SharedKey)), ApiTestExtensions.Json)).ReadAsync<TwoFactorEnabledResponse>();

        Assert.Equal(10, enabled.RecoveryCodes.Count);
        Assert.NotNull(enabled.Tokens);                                                 // the login that was waiting is done
        var next = await factory.CreateClient().LoginAsync(email);
        Assert.Equal(HttpStatusCode.Accepted, next.StatusCode);
        Assert.False((await next.ReadAsync<TwoFactorChallengeResponse>()).SetupRequired);
    }

    [Fact]
    public async Task A_platform_admin_is_forced_too()
    {
        var email = ApiTestExtensions.NewEmail();
        var registered = await factory.CreateClient().RegisterAsync(email);
        var userId = Guid.Parse(System.Text.Json.JsonDocument.Parse(
            Convert.FromBase64String(PadBase64((await registered.ReadTokensAsync()).AccessToken.Split('.')[1]))).RootElement.GetProperty("sub").GetString()!);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
            await users.AddToRoleAsync((await users.FindByIdAsync(userId.ToString()))!, RoleNames.PlatformAdmin);
        }

        var login = await factory.CreateClient().LoginAsync(email);

        Assert.Equal(HttpStatusCode.Accepted, login.StatusCode);
        Assert.True((await login.ReadAsync<TwoFactorChallengeResponse>()).SetupRequired);
    }

    [Fact]
    public async Task A_player_can_switch_2fa_off_with_password_and_code_but_a_club_admin_cannot()
    {
        var (email, player, setup) = await EnrolledPlayerAsync();
        var noCode = await player.PostAsJsonAsync("/api/auth/2fa/disable", new TwoFactorDisableRequest(ApiTestExtensions.Password, "000000", null), ApiTestExtensions.Json);
        var noPassword = await player.PostAsJsonAsync("/api/auth/2fa/disable", new TwoFactorDisableRequest("otra-clave1", Totp.Now(setup.SharedKey), null), ApiTestExtensions.Json);
        Assert.Equal(HttpStatusCode.Unauthorized, noCode.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, noPassword.StatusCode);

        var off = await player.PostAsJsonAsync("/api/auth/2fa/disable", new TwoFactorDisableRequest(ApiTestExtensions.Password, Totp.Now(setup.SharedKey), null), ApiTestExtensions.Json);
        Assert.Equal(HttpStatusCode.NoContent, off.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateClient().LoginAsync(email)).StatusCode);   // plain login again

        var (admin, adminEmail) = await ClubAdminAsync();
        var adminSetup = await EnrollThroughLoginAsync(adminEmail);
        var adminClient = factory.CreateClient();
        adminClient.UseBearer(adminSetup.Tokens!.AccessToken);
        var refused = await adminClient.PostAsJsonAsync("/api/auth/2fa/disable",
            new TwoFactorDisableRequest(ApiTestExtensions.Password, Totp.Now(adminSetup.Key), null), ApiTestExtensions.Json);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal("two_factor_required_for_role", await refused.ReadErrorCodeAsync());
        _ = admin;
    }

    [Fact]
    public async Task In_development_dev_skip_finishes_a_waiting_login_of_either_kind_but_not_a_forged_one()
    {
        using var development = factory.WithWebHostBuilder(b => b.UseEnvironment("Development"));
        var (_, adminEmail) = await ClubAdminAsync();
        var (playerEmail, _, _) = await EnrolledPlayerAsync();
        var setupChallenge = await (await development.CreateClient().LoginAsync(adminEmail)).ReadAsync<TwoFactorChallengeResponse>();
        var loginChallenge = await (await development.CreateClient().LoginAsync(playerEmail)).ReadAsync<TwoFactorChallengeResponse>();

        var skippedSetup = await DevSkip(development.CreateClient(), setupChallenge.ChallengeToken);
        var skippedCode = await DevSkip(development.CreateClient(), loginChallenge.ChallengeToken);
        var forged = await DevSkip(development.CreateClient(), "CfDJ8-not-a-real-token");

        Assert.Equal(HttpStatusCode.OK, skippedSetup.StatusCode);
        Assert.False(string.IsNullOrEmpty((await skippedSetup.ReadTokensAsync()).AccessToken));
        Assert.Equal(HttpStatusCode.OK, skippedCode.StatusCode);
        Assert.Equal("two_factor_challenge_invalid", await forged.ReadErrorCodeAsync());
        // Skipping doesn't enroll: the next login still asks for the setup.
        Assert.True((await (await development.CreateClient().LoginAsync(adminEmail)).ReadAsync<TwoFactorChallengeResponse>()).SetupRequired);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData("Testing")]
    public async Task Outside_development_dev_skip_does_not_exist(string environment)
    {
        using var host = factory.WithWebHostBuilder(b => b.UseEnvironment(environment));
        var (_, adminEmail) = await ClubAdminAsync();
        var challenge = await (await host.CreateClient().LoginAsync(adminEmail)).ReadAsync<TwoFactorChallengeResponse>();

        var response = await DevSkip(host.CreateClient(), challenge.ChallengeToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // --- helpers

    private static Task<HttpResponseMessage> DevSkip(HttpClient client, string? challengeToken)
        => client.PostAsJsonAsync("/api/auth/2fa/dev-skip", new TwoFactorDevSkipRequest(challengeToken), ApiTestExtensions.Json);

    private async Task<(string Email, HttpClient Client, EnrolledSetup Setup)> EnrolledPlayerAsync()
    {
        var email = ApiTestExtensions.NewEmail();
        var client = factory.CreateClient();
        var tokens = await (await client.RegisterAsync(email)).ReadTokensAsync();
        client.UseBearer(tokens.AccessToken);
        var setup = await (await client.PostAsJsonAsync("/api/auth/2fa/setup", new TwoFactorSetupRequest(null), ApiTestExtensions.Json)).ReadAsync<TwoFactorSetupResponse>();
        var enabled = await (await client.PostAsJsonAsync("/api/auth/2fa/enable", new TwoFactorEnableRequest(null, Totp.Now(setup.SharedKey)), ApiTestExtensions.Json)).ReadAsync<TwoFactorEnabledResponse>();
        return (email, client, new EnrolledSetup(setup.SharedKey, enabled.RecoveryCodes, null));
    }

    private async Task<(string Key, TwoFactorEnabledResponse Enabled, AuthTokensResponse? Tokens)> EnrollThroughLoginInternalAsync(string email)
    {
        var challenge = await (await factory.CreateClient().LoginAsync(email)).ReadAsync<TwoFactorChallengeResponse>();
        var anonymous = factory.CreateClient();
        var setup = await (await anonymous.PostAsJsonAsync("/api/auth/2fa/setup", new TwoFactorSetupRequest(challenge.ChallengeToken), ApiTestExtensions.Json)).ReadAsync<TwoFactorSetupResponse>();
        var enabled = await (await anonymous.PostAsJsonAsync("/api/auth/2fa/enable",
            new TwoFactorEnableRequest(challenge.ChallengeToken, Totp.Now(setup.SharedKey)), ApiTestExtensions.Json)).ReadAsync<TwoFactorEnabledResponse>();
        return (setup.SharedKey, enabled, enabled.Tokens);
    }

    private async Task<(string Key, AuthTokensResponse? Tokens)> EnrollThroughLoginAsync(string email)
    {
        var (key, _, tokens) = await EnrollThroughLoginInternalAsync(email);
        return (key, tokens);
    }

    [Fact]
    public async Task A_player_logs_in_to_the_player_app_with_no_2fa_step()
    {
        var email = ApiTestExtensions.NewEmail();
        (await factory.CreateClient().RegisterAsync(email)).EnsureSuccessStatusCode();

        var login = await PlayerAppLoginAsync(email);

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Contains(RoleNames.Player, RolesIn((await login.ReadTokensAsync()).AccessToken));
    }

    [Fact]
    public async Task A_club_admin_gets_into_the_player_app_without_2fa_but_only_as_a_player()
    {
        var (_, email) = await ClubAdminAsync();

        var login = await PlayerAppLoginAsync(email);

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);                           // no setupRequired challenge
        var tokens = await login.ReadTokensAsync();
        Assert.DoesNotContain(RoleNames.ClubAdmin, RolesIn(tokens.AccessToken));      // the club role needs 2FA
        var player = factory.CreateClient();
        player.UseBearer(tokens.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await player.GetAsync("/api/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await player.GetAsync("/api/clubs/mine")).StatusCode);

        // A refresh can't widen the session.
        var refreshed = await (await factory.CreateClient().PostAsJsonAsync("/api/auth/refresh",
            new RefreshRequest(tokens.RefreshToken), ApiTestExtensions.Json)).ReadTokensAsync();
        Assert.DoesNotContain(RoleNames.ClubAdmin, RolesIn(refreshed.AccessToken));

        // The club panel still demands 2FA from the same account.
        var club = await factory.CreateClient().PostAsJsonAsync("/api/auth/login",
            new LoginRequest(email, ApiTestExtensions.Password, SignInApp.Club), ApiTestExtensions.Json);
        Assert.Equal(HttpStatusCode.Accepted, club.StatusCode);
        Assert.True((await club.ReadAsync<TwoFactorChallengeResponse>()).SetupRequired);
    }

    [Fact]
    public async Task A_platform_admin_gets_into_the_player_app_only_as_a_player()
    {
        var email = ApiTestExtensions.NewEmail();
        (await factory.CreateClient().RegisterAsync(email)).EnsureSuccessStatusCode();
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
            await users.AddToRoleAsync((await users.FindByEmailAsync(email))!, RoleNames.PlatformAdmin);
        }

        var login = await PlayerAppLoginAsync(email);

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.DoesNotContain(RoleNames.PlatformAdmin, RolesIn((await login.ReadTokensAsync()).AccessToken));
    }

    private Task<HttpResponseMessage> PlayerAppLoginAsync(string email)
        => factory.CreateClient().PostAsJsonAsync("/api/auth/login",
            new LoginRequest(email, ApiTestExtensions.Password, SignInApp.Player), ApiTestExtensions.Json);

    private static IReadOnlyList<string> RolesIn(string accessToken)
    {
        var role = System.Text.Json.JsonDocument.Parse(Convert.FromBase64String(PadBase64(accessToken.Split('.')[1]))).RootElement.GetProperty("role");
        return role.ValueKind == System.Text.Json.JsonValueKind.Array
            ? role.EnumerateArray().Select(r => r.GetString()!).ToList()
            : [role.GetString()!];
    }

    private async Task<TwoFactorChallengeResponse> ChallengeAsync(string email)
        => await (await factory.CreateClient().LoginAsync(email)).ReadAsync<TwoFactorChallengeResponse>();

    private Task<HttpResponseMessage> Verify(TwoFactorChallengeResponse challenge, string? code = null, string? recoveryCode = null)
        => factory.CreateClient().PostAsJsonAsync("/api/auth/2fa/login", new TwoFactorLoginRequest(challenge.ChallengeToken, code, recoveryCode), ApiTestExtensions.Json);

    /// <summary>A player who created a club (so they are club_admin). Password: the shared test password.</summary>
    private async Task<(HttpClient Client, string Email)> ClubAdminAsync()
    {
        var email = ApiTestExtensions.NewEmail();
        var client = factory.CreateClient();
        var tokens = await (await client.RegisterAsync(email)).ReadTokensAsync();
        client.UseBearer(tokens.AccessToken);
        (await client.PostAsJsonAsync("/api/clubs", new ClubRequest("Club 2FA", "Av. Colón 1234", "Centro", 100m, 24), ApiTestExtensions.Json)).EnsureSuccessStatusCode();
        return (client, email);
    }

    private static string PadBase64(string value)
        => value.Replace('-', '+').Replace('_', '/').PadRight(value.Length + (4 - value.Length % 4) % 4, '=');

    private sealed record EnrolledSetup(string SharedKey, IReadOnlyList<string> RecoveryCodes, AuthTokensResponse? Tokens);
}
