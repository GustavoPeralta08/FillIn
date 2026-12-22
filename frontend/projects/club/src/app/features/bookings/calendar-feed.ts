import { ChangeDetectionStrategy, Component, DestroyRef, inject, input, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiError, ClubsApi, Icon, type ClubResponse } from '@fillin/shared';
import { ClubStore } from '../../core/club.store';

/**
 * The read-only ICS link for Google Calendar, Outlook or Apple Calendar. The server keeps only a
 * hash of its secret, so the link is shown once: after that it can be replaced or turned off.
 */
@Component({
  selector: 'fi-calendar-feed',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './calendar-feed.html',
  styleUrl: './calendar-feed.scss',
})
export class CalendarFeed {
  private readonly api = inject(ClubsApi);
  private readonly store = inject(ClubStore);

  readonly club = input.required<ClubResponse>();

  protected readonly url = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly copied = signal(false);
  private copiedTimer?: ReturnType<typeof setTimeout>;

  constructor() {
    inject(DestroyRef).onDestroy(() => clearTimeout(this.copiedTimer));
  }

  protected async generate(): Promise<void> {
    if (this.club().hasCalendarFeed && !confirm('El link anterior va a dejar de funcionar. ¿Generar uno nuevo?')) return;
    await this.run(async () => {
      const feed = await firstValueFrom(this.api.createCalendarFeed(this.club().id));
      this.url.set(feed.url);
      this.store.set({ ...this.club(), hasCalendarFeed: true });
    });
  }

  protected async revoke(): Promise<void> {
    if (!confirm('Tu calendario externo va a dejar de recibir las reservas. ¿Desactivar el link?')) return;
    await this.run(async () => {
      await firstValueFrom(this.api.revokeCalendarFeed(this.club().id));
      this.url.set(null);
      this.store.set({ ...this.club(), hasCalendarFeed: false });
    });
  }

  protected async copy(input: HTMLInputElement): Promise<void> {
    try {
      await navigator.clipboard.writeText(input.value);
    } catch {
      input.select(); // no clipboard permission: leave it selected to copy by hand
      return;
    }
    this.copied.set(true);
    clearTimeout(this.copiedTimer);
    this.copiedTimer = setTimeout(() => this.copied.set(false), 2200);
  }

  private async run(action: () => Promise<void>): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set(null);
    try {
      await action();
    } catch (error) {
      this.error.set(ApiError.from(error).message);
    } finally {
      this.busy.set(false);
    }
  }
}
