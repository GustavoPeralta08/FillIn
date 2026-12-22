import { Injectable, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AuthApi } from '../../api/auth.api';
import type { VerificationSettings } from '../../api/models/identity';

/** While unknown (or if the API can't be reached): never force an SMS step. */
const SAFE_DEFAULT: VerificationSettings = {
  phoneVerificationAvailable: false,
  phoneVerificationRequired: false,
};

/**
 * Whether this deployment can verify phones by SMS (Sms:Provider) and requires it (Verification:RequirePhone).
 * Asked once per app load; sign-up, the verify step and the profile adapt to it.
 */
@Injectable({ providedIn: 'root' })
export class VerificationSettingsService {
  private readonly api = inject(AuthApi);
  private pending: Promise<VerificationSettings> | null = null;

  /** Null until loaded. */
  readonly settings = signal<VerificationSettings | null>(null);

  /** `fresh`: ask the API again (the verify step does, so a config change never leaves anyone on a stale step). */
  load(fresh = false): Promise<VerificationSettings> {
    if (fresh) this.pending = null;
    this.pending ??= firstValueFrom(this.api.verificationSettings()).then(
      (settings) => {
        this.settings.set(settings);
        return settings;
      },
      () => {
        this.pending = null; // try again next time
        return SAFE_DEFAULT;
      },
    );
    return this.pending;
  }
}
