import type { Id, IsoDateTime, PadelCategory, RoleName } from './common';

export type OtpChannel = 'email' | 'phone';

/**
 * What sign-up asks for (GET /api/auth/verification). Without an SMS provider the phone is optional and stays
 * unverified, and email is required.
 */
export interface VerificationSettings {
  readonly phoneVerificationAvailable: boolean;
  readonly phoneVerificationRequired: boolean;
}

/** Email, phone (E.164) or both. */
export interface RegisterRequest {
  readonly name: string;
  readonly email?: string | null;
  readonly phone?: string | null;
  readonly password: string;
}

/**
 * `identifier` is the email or the phone. `app`: the player app never gets a 2FA step (its session can't use club or
 * admin roles); the club panel asks for 2FA where the role requires it.
 */
export interface LoginRequest {
  readonly identifier: string;
  readonly password: string;
  readonly app: 'player' | 'club';
}

export interface RefreshRequest {
  /** Native app: the stored token. Web: null, the API reads it from the httpOnly cookie. */
  readonly refreshToken: string | null;
}

export interface AuthTokensResponse {
  readonly accessToken: string;
  readonly accessTokenExpiresAt: IsoDateTime;
  /** Null on the web: the refresh token travels in an httpOnly cookie that scripts can't read. */
  readonly refreshToken: string | null;
  readonly refreshTokenExpiresAt: IsoDateTime;
}

/** HTTP 202 from login: a second step is needed before there is a session. */
export interface TwoFactorChallenge {
  /** True: this role must enable 2FA first (setup + enable with the challenge token). */
  readonly setupRequired: boolean;
  readonly challengeToken: string;
  readonly expiresAt: IsoDateTime;
}

export interface TwoFactorLoginRequest {
  readonly challengeToken: string;
  readonly code?: string;
  readonly recoveryCode?: string;
}

export interface TwoFactorSetupResponse {
  /** For typing into the authenticator app. */
  readonly sharedKey: string;
  /** otpauth:// URI for the QR code. */
  readonly otpAuthUri: string;
}

export interface TwoFactorEnabledResponse {
  /** Shown once. */
  readonly recoveryCodes: readonly string[];
  /** Present when 2FA was enabled as part of logging in. */
  readonly tokens: AuthTokensResponse | null;
}

export interface TwoFactorStatusResponse {
  readonly enabled: boolean;
  readonly required: boolean;
  readonly recoveryCodesLeft: number;
}

export interface OtpRequest {
  readonly channel: OtpChannel;
}

export interface OtpVerifyRequest {
  readonly channel: OtpChannel;
  readonly code: string;
}

export interface OtpRequestedResponse {
  readonly channel: OtpChannel;
  /** Masked, e.g. "ju***@gmail.com". */
  readonly sentTo: string;
  readonly expiresAt: IsoDateTime;
  readonly resendAfterSeconds: number;
}

export interface ProfileResponse {
  readonly id: Id;
  readonly name: string;
  readonly email: string | null;
  readonly emailVerified: boolean;
  readonly phone: string | null;
  readonly phoneVerified: boolean;
  readonly padelCategory: PadelCategory | null;
  readonly paymentAlias: string | null;
  readonly roles: readonly RoleName[];
  /** Profile photo (through the `fiMedia` pipe). Null: show the placeholder. */
  readonly avatarUrl: string | null;
}

export interface UpdateProfileRequest {
  readonly name: string;
}

/** Step 1 of changing the email or phone: a code goes to the new one. */
export interface ContactChangeRequest {
  readonly channel: OtpChannel;
  readonly value: string;
}

/** Step 2: the code received there. Only then the email/phone changes (already verified). */
export interface ContactChangeConfirmRequest extends ContactChangeRequest {
  readonly code: string;
}

export interface UpdatePadelCategoryRequest {
  readonly padelCategory: PadelCategory | null;
}

export interface UpdatePaymentAliasRequest {
  readonly paymentAlias: string | null;
}

export type SocialProvider = 'google' | 'apple';

/** The ID token returned by the Google or Apple SDK. */
export interface ExternalLoginRequest {
  readonly idToken: string | null;
}

/** Which app the reset link opens. */
export type PasswordResetApp = 'player' | 'club';

export interface PasswordResetRequest {
  readonly identifier: string;
  readonly app: PasswordResetApp;
}

export interface PasswordResetRequestedResponse {
  readonly message: string;
}

export interface PasswordResetConfirmRequest {
  readonly identifier: string;
  readonly token: string;
  readonly newPassword: string;
}
