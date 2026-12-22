import { Injectable, InjectionToken } from '@angular/core';

/**
 * Where the refresh token lives between visits. The access token is never persisted: it only
 * lives in memory and is renewed with the refresh token.
 */
export interface TokenStore {
  /**
   * True on the web: the real refresh token is an httpOnly cookie managed by the browser and the API, and
   * the store only remembers that a session exists. False on native: the store holds the real token.
   */
  readonly usesCookie: boolean;
  getRefreshToken(): Promise<string | null>;
  setRefreshToken(token: string | null): Promise<void>;
}

export const TOKEN_STORE = new InjectionToken<TokenStore>('TokenStore', {
  providedIn: 'root',
  factory: () => new WebTokenStore(),
});

const KEY = 'fillin.session';

/** What the web store keeps instead of a token: a non-secret flag, so the app knows whether to try a refresh. */
export const SESSION_HINT = '1';

/**
 * Browser: the refresh token lives in an httpOnly, Secure, SameSite cookie set by the API, so no script
 * (including an injected one) can read it. localStorage only holds a hint that a session exists.
 * On the native app this is replaced by a Keychain/Keystore-backed store that holds the real token
 * (Capacitor step); it is the only client that gets the token in the response body.
 */
@Injectable()
export class WebTokenStore implements TokenStore {
  readonly usesCookie = true;

  async getRefreshToken(): Promise<string | null> {
    try {
      return localStorage.getItem(KEY) ? SESSION_HINT : null;
    } catch {
      return null;
    }
  }

  async setRefreshToken(token: string | null): Promise<void> {
    try {
      if (token) localStorage.setItem(KEY, SESSION_HINT);
      else localStorage.removeItem(KEY);
    } catch {
      // Storage blocked: the session lasts until the tab closes.
    }
  }
}
