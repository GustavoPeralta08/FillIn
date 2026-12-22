import { DestroyRef, Injectable, effect, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { NotificationsApi } from '../../api/notifications.api';
import { AuthService } from '../auth/auth.service';

/** How often the unread count is re-read while the app is visible (pushes also refresh it). */
const POLL_MS = 60_000;

/** The unread count of the notification center, kept fresh for the bell in the top bar. */
@Injectable({ providedIn: 'root' })
export class NotificationsStore {
  private readonly api = inject(NotificationsApi);
  private readonly auth = inject(AuthService);

  readonly unread = signal(0);
  /** Bumped when a push arrives with the app open, so open lists reload. */
  readonly arrivals = signal(0);

  constructor() {
    effect((onCleanup) => {
      if (!this.auth.isAuthenticated()) {
        this.unread.set(0);
        return;
      }
      void this.refresh();
      const timer = setInterval(() => document.visibilityState === 'visible' && void this.refresh(), POLL_MS);
      const onVisible = () => document.visibilityState === 'visible' && void this.refresh();
      document.addEventListener('visibilitychange', onVisible);
      onCleanup(() => {
        clearInterval(timer);
        document.removeEventListener('visibilitychange', onVisible);
      });
    });

    // The service worker tells open tabs when a push arrived.
    if (typeof navigator !== 'undefined' && 'serviceWorker' in navigator) {
      const onMessage = (event: MessageEvent) => {
        if (event.data?.type === 'fillin:notification') {
          this.arrivals.update((n) => n + 1);
          void this.refresh();
        }
      };
      navigator.serviceWorker.addEventListener('message', onMessage);
      inject(DestroyRef).onDestroy(() => navigator.serviceWorker.removeEventListener('message', onMessage));
    }
  }

  async refresh(): Promise<void> {
    try {
      this.unread.set((await firstValueFrom(this.api.unreadCount())).count);
    } catch {
      // Keep the last count; the next poll retries.
    }
  }

  set(count: number): void {
    this.unread.set(count);
  }
}
