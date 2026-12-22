import { InjectionToken } from '@angular/core';
import type { SocialProvider } from '../../api/models/identity';

/**
 * Gets an ID token from Google or Apple. The native app will use each provider's SDK
 * (Capacitor plugin) and the web their JS SDK; the token is then posted to
 * /api/auth/external/{provider}, which validates it.
 */
export interface SocialSignIn {
  /** The provider's ID token, or null if the user cancelled or the SDK isn't set up. */
  getIdToken(provider: SocialProvider): Promise<string | null>;
}

export const SOCIAL_SIGN_IN = new InjectionToken<SocialSignIn>('SocialSignIn', {
  providedIn: 'root',
  // TODO (social login step): wire the Google and Apple SDKs. Until then no ID token is
  // available and the request reaches the API's TODO endpoint, which answers 501.
  factory: () => ({ getIdToken: async () => null }),
});
