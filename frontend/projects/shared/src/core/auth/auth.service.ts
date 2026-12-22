import { HttpErrorResponse } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { AuthApi } from '../../api/auth.api';
import type {
  AuthTokensResponse,
  LoginRequest,
  RegisterRequest,
  SocialProvider,
  TwoFactorChallenge,
  TwoFactorEnabledResponse,
} from '../../api/models/identity';
import type { RoleName } from '../../api/models/common';
import { APP_CONFIG } from '../config/app-config';
import { readUserFromAccessToken, type SessionUser } from './jwt';
import { SOCIAL_SIGN_IN } from './social-sign-in';
import { SESSION_HINT, TOKEN_STORE } from './token-store';

/**
 * Thrown by login() when the password was right but a second step is needed: send the authenticator code with
 * completeTwoFactorLogin(), or, if challenge.setupRequired, enroll with setUpTwoFactor() / enableTwoFactor().
 */
export class TwoFactorRequiredError extends Error {
  constructor(readonly challenge: TwoFactorChallenge) {
    super(
      challenge.setupRequired
        ? 'Tu cuenta tiene que activar la verificación en dos pasos para ingresar.'
        : 'Ingresá el código de tu app de autenticación.',
    );
  }
}

interface Session {
  readonly accessToken: string;
  readonly accessTokenExpiresAt: number;
  readonly user: SessionUser;
}

/** Renew the access token a bit before it expires, so requests never race the expiry. */
const REFRESH_MARGIN_MS = 30_000;

/**
 * The signed-in session. The access token (15 min) lives only in memory; the refresh token is
 * kept in the TokenStore and rotated on every refresh (the API rejects a reused one).
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly api = inject(AuthApi);
  private readonly store = inject(TOKEN_STORE);
  private readonly router = inject(Router);
  private readonly config = inject(APP_CONFIG);
  private readonly social = inject(SOCIAL_SIGN_IN);

  private readonly session = signal<Session | null>(null);
  private refreshInFlight: Promise<boolean> | null = null;

  readonly user = computed(() => this.session()?.user ?? null);
  readonly isAuthenticated = computed(() => this.session() !== null);

  hasRole(role: RoleName): boolean {
    return this.user()?.roles.includes(role) ?? false;
  }

  /** At startup: resumes the previous session if there is a stored refresh token. */
  async restore(): Promise<void> {
    if (await this.store.getRefreshToken()) {
      await this.refresh();
    }
  }

  /** Throws TwoFactorRequiredError when the account needs its second step first. */
  async login(request: LoginRequest): Promise<void> {
    const response = await firstValueFrom(this.api.login(request));
    if (response.status === 202) throw new TwoFactorRequiredError(response.body as TwoFactorChallenge);
    await this.start(response.body as AuthTokensResponse);
  }

  /** Step 2 of a login with 2FA active: an authenticator code, or one of the recovery codes. */
  async completeTwoFactorLogin(challengeToken: string, code: string, isRecoveryCode = false): Promise<void> {
    const request = isRecoveryCode ? { challengeToken, recoveryCode: code } : { challengeToken, code };
    await this.start(await firstValueFrom(this.api.twoFactorLogin(request)));
  }

  /** Starts the 2FA setup: the key and QR URI for the authenticator app. Pass the challenge token when logging in. */
  setUpTwoFactor(challengeToken?: string) {
    return firstValueFrom(this.api.twoFactorSetup(challengeToken));
  }

  /**
   * Confirms the first code and turns 2FA on. Returns the recovery codes (show them once). When it finishes a
   * login that was waiting for the setup, the session starts here.
   */
  async enableTwoFactor(code: string, challengeToken?: string): Promise<TwoFactorEnabledResponse> {
    const enabled = await firstValueFrom(this.api.twoFactorEnable(code, challengeToken));
    if (enabled.tokens) await this.start(enabled.tokens);
    return enabled;
  }

  /** Local development only: the API maps this solely in Development, so elsewhere it fails with 404. */
  async skipTwoFactorInDevelopment(challengeToken: string): Promise<void> {
    await this.start(await firstValueFrom(this.api.twoFactorDevSkip(challengeToken)));
  }

  async register(request: RegisterRequest): Promise<void> {
    await this.start(await firstValueFrom(this.api.register(request)));
  }

  /**
   * Google / Apple. Returns false if the user cancelled the provider's sheet.
   * Errors (e.g. 501 while the API side is a TODO) are thrown like any API error.
   */
  async loginWithProvider(provider: SocialProvider): Promise<boolean> {
    const idToken = await this.social.getIdToken(provider);
    // TODO: once the SDKs are wired, a null token means "cancelled": return false without calling the API.
    await this.start(await firstValueFrom(this.api.externalLogin(provider, { idToken })));
    return true;
  }

  async logout(): Promise<void> {
    const refreshToken = await this.store.getRefreshToken();
    await this.clear();
    if (refreshToken) {
      // Best effort: revoke it on the server; signing out locally doesn't depend on it.
      this.api.logout({ refreshToken: this.store.usesCookie ? null : refreshToken }).subscribe({ error: () => undefined });
    }
    await this.router.navigateByUrl(this.config.loginPath);
  }

  /** A valid access token for a request, refreshing it first when it is about to expire. */
  async getAccessToken(): Promise<string | null> {
    const current = this.session();
    if (current && current.accessTokenExpiresAt - Date.now() > REFRESH_MARGIN_MS) {
      return current.accessToken;
    }
    if (!current && !(await this.store.getRefreshToken())) return null;
    return (await this.refresh()) ? this.session()!.accessToken : null;
  }

  /**
   * Gets new tokens with the refresh token. Concurrent callers share one request: a rotated
   * refresh token can only be used once.
   */
  refresh(): Promise<boolean> {
    this.refreshInFlight ??= this.doRefresh().finally(() => (this.refreshInFlight = null));
    return this.refreshInFlight;
  }

  /** The API refused our tokens: sign out locally and go to the login page. */
  async sessionExpired(returnUrl = this.router.url): Promise<void> {
    await this.clear();
    await this.router.navigate([this.config.loginPath], { queryParams: { volver: returnUrl } });
  }

  private async doRefresh(): Promise<boolean> {
    const refreshToken = await this.store.getRefreshToken();
    if (!refreshToken) {
      this.session.set(null);
      return false;
    }

    try {
      // Web: the cookie carries the real token, so the body has none.
      await this.start(await firstValueFrom(this.api.refresh({ refreshToken: this.store.usesCookie ? null : refreshToken })));
      return true;
    } catch (error) {
      // Rejected token: the session is over. Network failure: keep the token to retry later.
      if (error instanceof HttpErrorResponse && error.status >= 400 && error.status < 500) {
        await this.clear();
      }
      return false;
    }
  }

  private async start(tokens: AuthTokensResponse): Promise<void> {
    const user = readUserFromAccessToken(tokens.accessToken);
    if (!user) throw new Error('The API returned an unreadable access token.');

    // Web gets no token in the body (it is in the cookie): remember only that a session exists.
    await this.store.setRefreshToken(tokens.refreshToken ?? SESSION_HINT);
    this.session.set({
      accessToken: tokens.accessToken,
      accessTokenExpiresAt: Date.parse(tokens.accessTokenExpiresAt),
      user,
    });
  }

  private async clear(): Promise<void> {
    this.session.set(null);
    await this.store.setRefreshToken(null);
  }
}
