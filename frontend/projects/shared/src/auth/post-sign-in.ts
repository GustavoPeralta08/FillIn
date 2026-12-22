import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { ProfileApi } from '../api/profile.api';
import { VerificationSettingsService } from '../core/auth/verification-settings';
import { firstValueFrom } from 'rxjs';

/**
 * Where to go after signing in: first finish verifying the email (and the phone, only where SMS verification is
 * required), if anything is pending,
 * otherwise back to where the user was going. Call it in an injection context (field initializer).
 */
export function injectPostSignIn(): (returnUrl?: string | null) => Promise<void> {
  const router = inject(Router);
  const profiles = inject(ProfileApi);
  const verification = inject(VerificationSettingsService);

  return async (returnUrl) => {
    const target = returnUrl?.startsWith('/') && !returnUrl.startsWith('//') ? returnUrl : '/';
    try {
      const [profile, settings] = await Promise.all([firstValueFrom(profiles.get()), verification.load()]);
      const pending =
        (profile.email && !profile.emailVerified) ||
        (settings.phoneVerificationRequired && profile.phone && !profile.phoneVerified);
      if (pending) {
        await router.navigate(['/verificar'], { queryParams: { volver: target }, replaceUrl: true });
        return;
      }
    } catch {
      // Profile unavailable: don't block the sign-in.
    }
    await router.navigateByUrl(target, { replaceUrl: true });
  };
}
