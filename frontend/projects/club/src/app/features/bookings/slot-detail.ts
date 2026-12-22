import { ChangeDetectionStrategy, Component, computed, inject, input, output, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiError, BookingsApi, Icon, formatArs, formatDayLong, formatTime, type AgendaBooking } from '@fillin/shared';
import { BLOCK_LABEL, KIND_LABEL, PAYMENT_LABEL, clockOf, type AgendaCell } from './agenda-model';

const MODE_LABEL: Record<AgendaBooking['paymentMode'], string> = {
  full: 'Paga la cancha completa por Mercado Pago',
  split: 'Cada jugador paga su parte por Mercado Pago',
  alias: 'Paga la cancha por Mercado Pago (los demás le transfieren)',
  offline: 'Se paga en el club',
};

/** Details of a booking or a block picked in the calendar. Manual bookings can be marked as collected. */
@Component({
  selector: 'fi-slot-detail',
  imports: [Icon, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './slot-detail.html',
  styleUrl: './slot-detail.scss',
})
export class SlotDetail {
  private readonly api = inject(BookingsApi);

  readonly cell = input.required<AgendaCell>();
  readonly changed = output<AgendaBooking>();

  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly booking = computed(() => this.cell().booking ?? null);
  protected readonly when = computed(() => {
    const c = this.cell();
    return `${formatDayLong(c.date)} · ${clockOf(c.start)} – ${clockOf(c.end)}`;
  });
  protected readonly progress = computed(() => {
    const b = this.booking();
    return b && b.price > 0 ? Math.min(100, Math.round((b.paidAmount / b.price) * 100)) : 0;
  });

  protected async setCollected(paid: boolean): Promise<void> {
    const b = this.booking();
    if (!b || this.saving()) return;
    this.saving.set(true);
    this.error.set(null);
    try {
      this.changed.emit(await firstValueFrom(this.api.setPaidAtClub(b.id, paid)));
    } catch (error) {
      this.error.set(ApiError.from(error).message);
    } finally {
      this.saving.set(false);
    }
  }

  protected readonly KIND_LABEL = KIND_LABEL;
  protected readonly PAYMENT_LABEL = PAYMENT_LABEL;
  protected readonly BLOCK_LABEL = BLOCK_LABEL;
  protected readonly MODE_LABEL = MODE_LABEL;
  protected readonly formatArs = formatArs;
  protected readonly formatTime = formatTime;
}
