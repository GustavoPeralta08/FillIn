import { Injectable, signal } from '@angular/core';
import type { TwoFactorChallenge } from '@fillin/shared';

export interface PendingTwoFactor {
  readonly challenge: TwoFactorChallenge;
  /** Where the admin was going before signing in. */
  readonly volver?: string;
}

/**
 * The login waiting for its second step, handed from the sign-in page to the 2FA page. Memory only: the
 * challenge is short-lived (10 min) and a reload simply starts the sign-in again.
 */
@Injectable({ providedIn: 'root' })
export class PendingTwoFactorStore {
  readonly current = signal<PendingTwoFactor | null>(null);
}
