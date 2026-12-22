import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, input, signal } from '@angular/core';
import { Icon, formatArs, formatDayLong, formatTime, cordobaDateOf, type Ars, type IsoDateTime } from '@fillin/shared';

/** The link the organizer shares so the others join and pay their part. */
@Component({
  selector: 'fi-invite-card',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="head">
      <span class="icon" aria-hidden="true"><fi-icon name="user-plus" /></span>
      <div>
        <h2 class="title">Sumá a los demás</h2>
        <p class="body">
          @if (placesLeft() > 0) {
            Compartí este link. Quedan {{ placesLeft() }} {{ placesLeft() === 1 ? 'lugar' : 'lugares' }}.
          } @else {
            Ya están todos. Podés volver a compartir el link si alguien lo necesita.
          }
        </p>
      </div>
    </div>
    <div class="link-box">
      <span class="url">{{ url() }}</span>
    </div>
    <div class="actions">
      <button type="button" class="btn btn-primary" (click)="shareLink()">
        <fi-icon name="external-link" size="sm" /><span>Compartir</span>
      </button>
      <button type="button" class="btn btn-secondary" (click)="copy()" [attr.aria-label]="copied() ? 'Link copiado' : 'Copiar link'">
        @if (copied()) {
          <span class="copied"><fi-icon name="check" size="sm" />¡Copiado!</span>
        } @else {
          <span>Copiar link</span>
        }
      </button>
    </div>
  `,
  styleUrl: './invite-card.scss',
})
export class InviteCard {
  readonly code = input.required<string>();
  readonly placesLeft = input.required<number>();
  readonly clubName = input.required<string>();
  readonly sportLabel = input.required<string>();
  readonly startsAt = input.required<IsoDateTime>();
  readonly amount = input.required<Ars>();

  protected readonly copied = signal(false);
  protected readonly url = computed(() => `${location.origin}/unirse/${this.code()}`);
  private readonly message = computed(
    () =>
      `Sumate a mi turno de ${this.sportLabel().toLowerCase()} en ${this.clubName()}, ` +
      `${formatDayLong(cordobaDateOf(this.startsAt())).toLowerCase()} a las ${formatTime(this.startsAt())}. ` +
      `Tu parte: ${formatArs(this.amount())}.`,
  );
  private copiedTimer: ReturnType<typeof setTimeout> | undefined;

  constructor() {
    inject(DestroyRef).onDestroy(() => clearTimeout(this.copiedTimer));
  }

  protected async shareLink(): Promise<void> {
    const data = { title: 'FillIn', text: this.message(), url: this.url() };
    if (navigator.share && navigator.canShare?.(data) !== false) {
      try {
        await navigator.share(data);
        return;
      } catch (error) {
        if ((error as DOMException).name === 'AbortError') return; // the user closed the sheet
      }
    }
    window.open(`https://wa.me/?text=${encodeURIComponent(`${this.message()} ${this.url()}`)}`, '_blank', 'noopener');
  }

  protected async copy(): Promise<void> {
    try {
      await navigator.clipboard.writeText(this.url());
      this.copied.set(true);
      clearTimeout(this.copiedTimer);
      this.copiedTimer = setTimeout(() => this.copied.set(false), 2000);
    } catch {
      // Clipboard blocked: the link is on screen to copy by hand.
    }
  }
}
