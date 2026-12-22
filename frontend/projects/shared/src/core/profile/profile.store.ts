import { Injectable, computed, effect, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import type { PadelCategory } from '../../api/models/common';
import type { ProfileResponse } from '../../api/models/identity';
import { ProfileApi } from '../../api/profile.api';
import { AuthService } from '../auth/auth.service';

/**
 * The signed-in player's profile, shared by every screen that needs it (category, alias…).
 * Loaded on demand, updated with what the API returns after each change, and cleared on sign-out.
 */
@Injectable({ providedIn: 'root' })
export class ProfileStore {
  private readonly api = inject(ProfileApi);
  private readonly auth = inject(AuthService);

  private readonly state = signal<ProfileResponse | null>(null);
  private loading: Promise<ProfileResponse> | null = null;

  readonly profile = this.state.asReadonly();
  readonly padelCategory = computed(() => this.state()?.padelCategory ?? null);
  /** Open matches are by category: without one the player can't create or join them. */
  readonly canUseOpenMatches = computed(() => this.padelCategory() !== null);

  constructor() {
    effect(() => {
      // Different user (or signed out): forget the previous profile.
      const userId = this.auth.user()?.id;
      if (this.state() && this.state()!.id !== userId) {
        this.state.set(null);
        this.loading = null;
      }
    });
  }

  /** The profile, from memory or the API. `force` re-reads it. */
  load(force = false): Promise<ProfileResponse> {
    const current = this.state();
    if (current && !force) return Promise.resolve(current);
    this.loading ??= firstValueFrom(this.api.get())
      .then((profile) => {
        this.state.set(profile);
        return profile;
      })
      .finally(() => (this.loading = null));
    return this.loading;
  }

  async setName(name: string): Promise<ProfileResponse> {
    const profile = await firstValueFrom(this.api.update({ name }));
    this.state.set(profile);
    return profile;
  }

  /**
   * New profile photo. Then the session is refreshed so the token's "picture" claim (read by every avatar) changes too.
   */
  async setAvatar(file: Blob): Promise<ProfileResponse> {
    const profile = await firstValueFrom(this.api.uploadAvatar(file));
    this.state.set(profile);
    await this.auth.refresh();
    return profile;
  }

  async removeAvatar(): Promise<ProfileResponse> {
    const profile = await firstValueFrom(this.api.removeAvatar());
    this.state.set(profile);
    await this.auth.refresh();
    return profile;
  }

  /** After a confirmed email/phone change. */
  replace(profile: ProfileResponse): void {
    this.state.set(profile);
  }

  async setPadelCategory(padelCategory: PadelCategory | null): Promise<ProfileResponse> {
    const profile = await firstValueFrom(this.api.updatePadelCategory({ padelCategory }));
    this.state.set(profile);
    return profile;
  }

  async setPaymentAlias(paymentAlias: string | null): Promise<ProfileResponse> {
    const profile = await firstValueFrom(this.api.updatePaymentAlias({ paymentAlias }));
    this.state.set(profile);
    return profile;
  }
}
