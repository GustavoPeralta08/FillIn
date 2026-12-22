import { ChangeDetectionStrategy, Component, computed, inject, input, linkedSignal, output, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiError, BookingsApi, Icon, formatArs, isIsoDate, type AgendaCourt, type Id, type IsoDate } from '@fillin/shared';
import { DAY_MINUTES, buildColumn, clockOf, localInstant } from './agenda-model';

/** What the form opens with: a free turn picked in the grid, or the "Nueva reserva" defaults. */
export interface ManualDraft {
  readonly courtId: Id;
  readonly date: IsoDate;
  readonly start: number;
  readonly end: number;
  readonly price: number;
}

/** "18:30" → 1110; "00:00" as an end → 1440 (midnight). NaN when empty or invalid. */
function minutesOf(value: string, asEnd: boolean): number {
  const match = /^(\d{2}):(\d{2})$/.exec(value);
  if (!match) return NaN;
  const minutes = Number(match[1]) * 60 + Number(match[2]);
  return asEnd && minutes === 0 ? DAY_MINUTES : minutes;
}

/**
 * A booking the club took by phone or at the desk. It blocks the court exactly like an app booking
 * (the same no-overlap rule in the database), is confirmed at once and is paid at the club.
 */
@Component({
  selector: 'fi-manual-booking-form',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './manual-booking-form.html',
  styleUrl: './manual-booking-form.scss',
})
export class ManualBookingForm {
  private readonly api = inject(BookingsApi);

  readonly courts = input.required<readonly AgendaCourt[]>();
  readonly draft = input.required<ManualDraft>();
  readonly saved = output<Id>();
  readonly cancelled = output<void>();

  protected readonly courtId = linkedSignal(() => this.draft().courtId);
  protected readonly date = linkedSignal(() => this.draft().date);
  protected readonly from = linkedSignal(() => clockOf(this.draft().start));
  protected readonly to = linkedSignal(() => clockOf(this.draft().end));
  protected readonly price = linkedSignal(() => String(this.draft().price || ''));
  protected readonly customer = signal('');
  protected readonly collected = signal(false);
  protected readonly tried = signal(false);
  protected readonly saving = signal(false);
  protected readonly serverError = signal<string | null>(null);

  private readonly court = computed(() => this.courts().find((c) => c.id === this.courtId()) ?? null);
  private readonly start = computed(() => minutesOf(this.from(), false));
  private readonly end = computed(() => minutesOf(this.to(), true));

  /** Free turns of that court and day (when the day is loaded): one tap fills times and price. */
  protected readonly freeTurns = computed(() => {
    const court = this.court();
    if (!court || !isIsoDate(this.date())) return [];
    return buildColumn(court, this.date(), Date.now()).cells.filter((c) => c.kind === 'free' && !c.past);
  });

  /** Something already there, so the club knows before sending (the server has the last word). */
  protected readonly clash = computed(() => {
    const court = this.court();
    const start = this.start();
    const end = this.end();
    if (!court || !isIsoDate(this.date()) || !(start < end)) return null;
    const cell = buildColumn(court, this.date(), Date.now()).cells.find(
      (c) => c.kind !== 'free' && c.start < end && start < c.end,
    );
    if (!cell) return null;
    const what = cell.booking ? `la reserva de ${cell.booking.who}` : 'un bloqueo';
    return `Se pisa con ${what} (${clockOf(cell.start)} – ${clockOf(cell.end)}).`;
  });

  protected readonly errors = computed(() => {
    const errors: Record<string, string> = {};
    if (!this.court()) errors['court'] = 'Elegí la cancha.';
    const start = this.start();
    const end = this.end();
    if (!isIsoDate(this.date())) errors['period'] = 'Elegí el día.';
    else if (Number.isNaN(start) || Number.isNaN(end)) errors['period'] = 'Completá desde y hasta qué hora.';
    else if (end <= start) errors['period'] = 'La reserva tiene que terminar después de empezar.';
    else if (Date.parse(localInstant(this.date(), end)) <= Date.now()) errors['period'] = 'Ese horario ya pasó.';
    if (!this.customer().trim()) errors['customer'] = 'Poné a nombre de quién es la reserva.';
    else if (this.customer().trim().length > 120) errors['customer'] = 'Hasta 120 caracteres.';
    const price = Number(this.price());
    if (this.price().trim() === '' || !Number.isFinite(price) || price < 0) errors['price'] = 'Poné el precio (puede ser 0).';
    return errors;
  });

  protected readonly visible = computed(() => (this.tried() ? this.errors() : {}));

  protected useTurn(start: number, end: number, price: number): void {
    this.from.set(clockOf(start));
    this.to.set(clockOf(end));
    this.price.set(String(price));
  }

  protected isTurn(start: number, end: number): boolean {
    return this.start() === start && this.end() === end;
  }

  protected async submit(): Promise<void> {
    this.tried.set(true);
    this.serverError.set(null);
    if (Object.keys(this.errors()).length > 0 || this.saving()) return;

    this.saving.set(true);
    try {
      const booking = await firstValueFrom(
        this.api.createManual({
          courtId: this.courtId(),
          startsAt: localInstant(this.date(), this.start()),
          endsAt: localInstant(this.date(), this.end()),
          customerName: this.customer().trim(),
          price: Number(this.price()),
          paidAtClub: this.collected(),
        }),
      );
      this.saved.emit(booking.id);
    } catch (error) {
      this.serverError.set(ApiError.from(error).message);
    } finally {
      this.saving.set(false);
    }
  }

  protected value(event: Event): string {
    return (event.target as HTMLInputElement).value;
  }

  protected readonly clockOf = clockOf;
  protected readonly formatArs = formatArs;
}
