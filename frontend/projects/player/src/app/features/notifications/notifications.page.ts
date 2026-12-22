import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject, signal, untracked } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import {
  Icon,
  NotificationsApi,
  NotificationsStore,
  PushService,
  cordobaDateOf,
  formatRelative,
  todayInCordoba,
  type IconName,
  type NotificationItem,
  type NotificationKind,
} from '@fillin/shared';

const KIND_ICON: Record<NotificationKind, IconName> = {
  booking_confirmed: 'calendar-check',
  payment_pending: 'wallet',
  match_complete: 'users',
  reminder: 'clock',
};

/** The player's notification center: latest first, unread marked; opening one marks it read. */
@Component({
  selector: 'fi-notifications-page',
  imports: [Icon, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './notifications.page.html',
  styleUrl: './notifications.page.scss',
})
export class NotificationsPage {
  private readonly api = inject(NotificationsApi);
  private readonly store = inject(NotificationsStore);
  private readonly router = inject(Router);
  protected readonly push = inject(PushService);

  protected readonly list = rxResource({
    params: () => ({ arrivals: this.store.arrivals() }),
    stream: () => this.api.list(),
  });

  /** Read marks applied locally right away. */
  private readonly readIds = signal<ReadonlySet<string>>(new Set());
  private readonly allRead = signal(false);

  protected readonly items = computed(() => {
    const items = this.list.hasValue() ? this.list.value().items : [];
    const read = this.readIds();
    return items.map((n) => (n.read || this.allRead() || read.has(n.id) ? { ...n, read: true } : n));
  });
  protected readonly unread = computed(() => this.items().filter((n) => !n.read).length);

  protected readonly groups = computed(() => {
    const today = todayInCordoba();
    const recent = this.items().filter((n) => cordobaDateOf(n.createdAt) === today);
    const older = this.items().filter((n) => cordobaDateOf(n.createdAt) !== today);
    return [
      { title: 'Hoy', items: recent },
      { title: 'Antes', items: older },
    ].filter((g) => g.items.length > 0);
  });

  protected readonly now = signal(Date.now());
  protected readonly showPushPrompt = computed(() => this.push.state() === 'off');

  constructor() {
    void this.push.refresh();
    effect(() => {
      // Fresh list: local read marks are already in it.
      if (this.list.hasValue()) untracked(() => this.readIds.set(new Set()));
    });
    const timer = setInterval(() => this.now.set(Date.now()), 60_000);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
  }

  protected async open(item: NotificationItem): Promise<void> {
    if (!item.read) {
      this.readIds.update((ids) => new Set(ids).add(item.id));
      firstValueFrom(this.api.markRead(item.id))
        .then((r) => this.store.set(r.count))
        .catch(() => undefined);
    }
    await this.router.navigateByUrl(item.url.startsWith('/') ? item.url : '/');
  }

  protected async markAll(): Promise<void> {
    this.allRead.set(true);
    try {
      this.store.set((await firstValueFrom(this.api.markAllRead())).count);
    } catch {
      this.allRead.set(false);
    }
  }

  protected iconOf(kind: NotificationKind): IconName {
    return KIND_ICON[kind] ?? 'bell';
  }

  protected when(iso: string): string {
    return formatRelative(iso, this.now());
  }

  protected readonly skeletons = [0, 1, 2, 3];
}
