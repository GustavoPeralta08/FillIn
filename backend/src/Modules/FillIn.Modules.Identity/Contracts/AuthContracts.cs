using FillIn.Modules.Identity.Domain;
using FillIn.Shared;

namespace FillIn.Modules.Identity.Contracts;

/// <summary>Register with an email, a phone (E.164), or both.</summary>
public sealed record RegisterRequest(string? Name, string? Email, string? Phone, string? Password);

/// <summary>
/// <paramref name="Identifier"/> is the email or the phone number. <paramref name="App"/>: which app is signing in.
/// The player app never asks for 2FA: its session leaves out the roles that require it (club_admin, platform_admin).
/// Defaults to club, the strict behaviour, for clients that don't say.
/// </summary>
public sealed record LoginRequest(string? Identifier, string? Password, SignInApp App = SignInApp.Club);

/// <summary>The app a session is for (JSON "player" / "club").</summary>
public enum SignInApp
{
    Player,
    Club,
}

public sealed record RefreshRequest(string? RefreshToken);

/// <param name="RefreshToken">
/// Native clients: the refresh token, to keep in the device's secure store. Web clients (header X-FillIn-Client: web)
/// get null: their refresh token travels in an httpOnly cookie that scripts can't read.
/// </param>
public sealed record AuthTokensResponse(
    string AccessToken,
    DateTime AccessTokenExpiresAt,
    string? RefreshToken,
    DateTime RefreshTokenExpiresAt);

/// <summary>
/// Answer (HTTP 202) to a correct password when a second step is needed. <paramref name="SetupRequired"/> false: send
/// the authenticator code to POST /api/auth/2fa/login. True: this role must enable 2FA first, with
/// /api/auth/2fa/setup and /api/auth/2fa/enable (sending this challenge token).
/// </summary>
public sealed record TwoFactorChallengeResponse(bool SetupRequired, string ChallengeToken, DateTime ExpiresAt);

/// <summary>An authenticator code (6 digits) or, instead, one of the recovery codes.</summary>
public sealed record TwoFactorLoginRequest(string? ChallengeToken, string? Code, string? RecoveryCode);

/// <summary>Start of the setup. <paramref name="ChallengeToken"/> only when logging in is waiting for the setup.</summary>
public sealed record TwoFactorSetupRequest(string? ChallengeToken);

/// <summary>Development only: finish the login waiting on this challenge without the second step.</summary>
public sealed record TwoFactorDevSkipRequest(string? ChallengeToken);

public sealed record TwoFactorEnableRequest(string? ChallengeToken, string? Code);

public sealed record TwoFactorDisableRequest(string? Password, string? Code, string? RecoveryCode);

/// <param name="SharedKey">For typing into the authenticator app, in groups of four.</param>
/// <param name="OtpAuthUri">For the QR code: otpauth://totp/…</param>
public sealed record TwoFactorSetupResponse(string SharedKey, string OtpAuthUri);

/// <param name="RecoveryCodes">Shown once: each works one time if the phone is lost.</param>
/// <param name="Tokens">Only when 2FA was enabled as part of logging in: the session that was waiting for it.</param>
public sealed record TwoFactorEnabledResponse(IReadOnlyList<string> RecoveryCodes, AuthTokensResponse? Tokens);

public sealed record TwoFactorStatusResponse(bool Enabled, bool Required, int RecoveryCodesLeft);

public sealed record OtpRequest(OtpChannel Channel);

/// <summary>
/// What sign-up asks for (public, read by the apps before showing the form). <paramref name="PhoneVerificationAvailable"/>
/// false: no SMS provider, so email is required, the phone is optional and stays unverified.
/// </summary>
public sealed record VerificationSettingsResponse(bool PhoneVerificationAvailable, bool PhoneVerificationRequired);

/// <summary>Without an SMS provider: set the phone directly (unverified), or clear it with null.</summary>
public sealed record SetPhoneRequest(string? Phone);

/// <summary>Step 1 of "forgot my password": the email or phone of the account.</summary>
public sealed record PasswordResetRequest(string? Identifier, PasswordResetApp App = PasswordResetApp.Player);

/// <summary>Which app the reset link opens: the player app or the club panel.</summary>
public enum PasswordResetApp
{
    Player,
    Club,
}

public sealed record PasswordResetRequestedResponse(string Message);

/// <summary>Step 2: the token from the link, and the new password.</summary>
public sealed record PasswordResetConfirmRequest(string? Identifier, string? Token, string? NewPassword);

public sealed record OtpVerifyRequest(OtpChannel Channel, string? Code);

/// <summary><paramref name="SentTo"/> is masked, e.g. "ju***@gmail.com" or "+54*******4567".</summary>
public sealed record OtpRequestedResponse(OtpChannel Channel, string SentTo, DateTime ExpiresAt, int ResendAfterSeconds);

public sealed record ProfileResponse(
    Guid Id,
    string Name,
    string? Email,
    bool EmailVerified,
    string? Phone,
    bool PhoneVerified,
    PadelCategory? PadelCategory,
    string? PaymentAlias,
    IReadOnlyList<string> Roles,
    string? AvatarUrl = null);

public sealed record UpdatePadelCategoryRequest(PadelCategory? PadelCategory);

public sealed record UpdatePaymentAliasRequest(string? PaymentAlias);

public sealed record UpdateProfileRequest(string? Name);

/// <summary>Step 1 of changing the email or phone: a code is sent to the new one.</summary>
public sealed record ContactChangeRequest(OtpChannel Channel, string? Value);

/// <summary>Step 2: the code received at the new email or phone. It replaces the old one, already verified.</summary>
public sealed record ContactChangeConfirmRequest(OtpChannel Channel, string? Value, string? Code);

/// <summary>For social login: the ID token returned by the Google or Apple SDK on the device.</summary>
public sealed record ExternalLoginRequest(string? IdToken);
