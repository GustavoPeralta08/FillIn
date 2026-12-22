import { Injectable, computed, effect, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AuthService, ClubsApi, type ClubResponse } from '@fillin/shared';

/**
 * The club this admin runs (the first one: a club_admin manages one club for now).
 * undefined = not loaded yet; null = signed in but without a club.
 */
@Injectable({ providedIn: 'root' })
export class ClubStore {
  private readonly api = inject(ClubsApi);
  private readonly auth = inject(AuthService);
  private readonly state = signal<ClubResponse | null | undefined>(undefined);
  private loading: Promise<ClubResponse | null> | null = null;

  readonly club = computed(() => this.state() ?? null);
  readonly isPending = computed(() => this.state()?.status === 'pending');
  readonly isRejected = computed(() => this.state()?.status === 'rejected');

  constructor() {
    // Another account signs in: forget the previous one's club.
    // (Keyed by id: refreshing the token, e.g. to pick up the club_admin role, keeps the club.)
    let userId: string | null = null;
    effect(() => {
      const id = this.auth.user()?.id ?? null;
      if (id !== userId) {
        userId = id;
        this.state.set(undefined);
      }
    });
  }

  load(force = false): Promise<ClubResponse | null> {
    if (!force && this.state() !== undefined) return Promise.resolve(this.state()!);
    this.loading ??= this.fetch().finally(() => (this.loading = null));
    return this.loading;
  }

  set(club: ClubResponse): void {
    this.state.set(club);
  }

  private async fetch(): Promise<ClubResponse | null> {
    // The list is club_admin only; without the role there is no club yet.
    const club = this.auth.hasRole('club_admin') ? ((await firstValueFrom(this.api.mine()))[0] ?? null) : null;
    this.state.set(club);
    return club;
  }
}
