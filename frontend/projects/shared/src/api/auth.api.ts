import { Injectable, inject } from '@angular/core';
import { TOKEN_STORE } from '../core/auth/token-store';
import { ApiBase } from './api-base';
import type {
  AuthTokensResponse,
  ExternalLoginRequest,
  LoginRequest,
  OtpRequest,
  OtpRequestedResponse,
  OtpVerifyRequest,
  PasswordResetConfirmRequest,
  PasswordResetRequest,
  PasswordResetRequestedResponse,
  RefreshRequest,
  RegisterRequest,
  SocialProvider,
  TwoFactorChallenge,
  TwoFactorEnabledResponse,
  TwoFactorLoginRequest,
  TwoFactorSetupResponse,
  TwoFactorStatusResponse,
  VerificationSettings,
} from './models/identity';

/** /api/auth. Normally used through AuthService, which keeps the session. */
@Injectable({ providedIn: 'root' })
export class AuthApi extends ApiBase {
  private readonly store = inject(TOKEN_STORE);

  /**
   * Web: the header tells the API to use the refresh cookie (and, being a custom header, is the CSRF defence);
   * withCredentials makes the browser send and accept it. Native: nothing extra, the token travels in the body.
   */
  private get options() {
    return this.store.usesCookie ? { headers: { 'X-FillIn-Client': 'web' }, withCredentials: true } : {};
  }

  /** Public: is the phone verified by SMS, and is that step required? */
  verificationSettings() {
    return this.http.get<VerificationSettings>(this.url('/api/auth/verification'));
  }

  register(request: RegisterRequest) {
    return this.http.post<AuthTokensResponse>(this.url('/api/auth/register'), request, this.options);
  }

  /** 200 with tokens, or 202 with a challenge when a second step is needed. */
  login(request: LoginRequest) {
    return this.http.post<AuthTokensResponse | TwoFactorChallenge>(this.url('/api/auth/login'), request, {
      ...this.options,
      observe: 'response',
    });
  }

  /** Sign in (or sign up) with Google or Apple. */
  externalLogin(provider: SocialProvider, request: ExternalLoginRequest) {
    return this.http.post<AuthTokensResponse>(this.url(`/api/auth/external/${provider}`), request, this.options);
  }

  refresh(request: RefreshRequest) {
    return this.http.post<AuthTokensResponse>(this.url('/api/auth/refresh'), request, this.options);
  }

  logout(request: RefreshRequest) {
    return this.http.post<void>(this.url('/api/auth/logout'), request, this.options);
  }

  twoFactorLogin(request: TwoFactorLoginRequest) {
    return this.http.post<AuthTokensResponse>(this.url('/api/auth/2fa/login'), request, this.options);
  }

  /** Development API only (404 elsewhere): finishes the waiting login without the second step. */
  twoFactorDevSkip(challengeToken: string) {
    return this.http.post<AuthTokensResponse>(this.url('/api/auth/2fa/dev-skip'), { challengeToken }, this.options);
  }

  twoFactorStatus() {
    return this.http.get<TwoFactorStatusResponse>(this.url('/api/auth/2fa'));
  }

  /** With a challenge token while logging in; without, for the signed-in user. */
  twoFactorSetup(challengeToken?: string) {
    return this.http.post<TwoFactorSetupResponse>(this.url('/api/auth/2fa/setup'), { challengeToken: challengeToken ?? null });
  }

  twoFactorEnable(code: string, challengeToken?: string) {
    return this.http.post<TwoFactorEnabledResponse>(
      this.url('/api/auth/2fa/enable'),
      { challengeToken: challengeToken ?? null, code },
      this.options,
    );
  }

  twoFactorDisable(request: { password: string; code?: string; recoveryCode?: string }) {
    return this.http.post<void>(this.url('/api/auth/2fa/disable'), request);
  }

  requestOtp(request: OtpRequest) {
    return this.http.post<OtpRequestedResponse>(this.url('/api/auth/otp/request'), request);
  }

  verifyOtp(request: OtpVerifyRequest) {
    return this.http.post<void>(this.url('/api/auth/otp/verify'), request);
  }

  /** Forgot password: always answers the same, whether or not the account exists. */
  forgotPassword(request: PasswordResetRequest) {
    return this.http.post<PasswordResetRequestedResponse>(this.url('/api/auth/password/forgot'), request);
  }

  /** Sets the new password with the token from the emailed link. */
  resetPassword(request: PasswordResetConfirmRequest) {
    return this.http.post<void>(this.url('/api/auth/password/reset'), request);
  }
}
