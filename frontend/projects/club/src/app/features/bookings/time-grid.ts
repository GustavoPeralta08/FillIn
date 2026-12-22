import { ChangeDetectionStrategy, Component, ElementRef, afterRenderEffect, computed, input, output, viewChild } from '@angular/core';
import { Icon, formatArs, type IconName } from '@fillin/shared';
import { BLOCK_LABEL, KIND_LABEL, PAYMENT_LABEL, clockOf, minutesInDay, type AgendaCell } from './agenda-model';

export interface GridColumn {
  readonly key: string;
  readonly title: string;
  readonly subtitle: string;
  /** Shows the "now" line. */
  readonly isToday: boolean;
  /** Tints the column (today, in the week view). */
  readonly highlight: boolean;
  readonly cells: readonly AgendaCell[];
}

/** One pixel per minute: a 90-minute turn is 90px tall. */
const PX_PER_MINUTE = 1;

/**
 * The calendar body: a time axis and one column per court (day view) or per day (week view).
 * Every slot is a button: a free turn adds a manual booking, the rest open their details.
 */
@Component({
  selector: 'fi-time-grid',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './time-grid.html',
  styleUrls: ['./time-grid.scss', './time-grid-slots.scss'],
})
export class TimeGrid {
  readonly columns = input.required<readonly GridColumn[]>();
  /** Minutes from midnight shown, e.g. 08:00–24:00. */
  readonly range = input.required<{ start: number; end: number }>();
  readonly today = input.required<string>();
  readonly now = input.required<number>();
  /** A booking to highlight (just created or changed). */
  readonly highlight = input<string | null>(null);
  readonly picked = output<AgendaCell>();
  /** When it changes (another day or week), the grid scrolls to now, or to the first booking. */
  readonly scrollKey = input<string>('');

  private readonly scroller = viewChild.required<ElementRef<HTMLElement>>('scroller');
  private scrolledFor: string | null = null;

  constructor() {
    afterRenderEffect(() => {
      const key = this.scrollKey();
      const columns = this.columns();
      if (key === this.scrolledFor || columns.length === 0) return;
      this.scrolledFor = key;
      const busy = columns.flatMap((c) => c.cells).filter((c) => c.kind === 'booked' || c.kind === 'paid');
      const target = this.nowTop() ?? (busy.length ? Math.min(...busy.map((c) => this.top(c))) : 0);
      this.scroller().nativeElement.scrollTop = Math.max(0, target - 48);
    });
  }

  protected readonly height = computed(() => (this.range().end - this.range().start) * PX_PER_MINUTE);
  protected readonly hours = computed(() => {
    const { start, end } = this.range();
    const hours: { label: string; top: number }[] = [];
    for (let m = start; m < end; m += 60) hours.push({ label: clockOf(m), top: (m - start) * PX_PER_MINUTE });
    return hours;
  });

  /** Position of the "now" line, or null when now is outside the hours shown. */
  protected readonly nowTop = computed(() => {
    const minutes = minutesInDay(new Date(this.now()).toISOString(), this.today());
    const { start, end } = this.range();
    return minutes > start && minutes < end ? (minutes - start) * PX_PER_MINUTE : null;
  });
  protected readonly nowLabel = computed(() => clockOf(minutesInDay(new Date(this.now()).toISOString(), this.today())));

  protected top(cell: AgendaCell): number {
    return (Math.max(cell.start, this.range().start) - this.range().start) * PX_PER_MINUTE;
  }

  protected size(cell: AgendaCell): number {
    const start = Math.max(cell.start, this.range().start);
    const end = Math.min(cell.end, this.range().end);
    return Math.max(0, end - start) * PX_PER_MINUTE;
  }

  protected icon(cell: AgendaCell): IconName {
    if (cell.kind === 'blocked') return 'lock';
    if (cell.kind === 'free') return 'plus';
    if (cell.kind === 'paid') return 'check';
    if (cell.booking?.source === 'manual') return 'phone';
    return cell.booking?.isOpenMatch ? 'users' : 'user';
  }

  /** The state line of a slot: what the club needs to know at a glance. */
  protected status(cell: AgendaCell): string {
    const b = cell.booking;
    if (cell.kind === 'blocked') return BLOCK_LABEL[cell.block!.reason];
    if (cell.kind === 'free') return formatArs(cell.price);
    if (!b) return KIND_LABEL[cell.kind];
    if (b.status === 'held' && !b.isOpenMatch) return 'Pagando…';
    if (b.isOpenMatch && b.status === 'held') return `Partido abierto · ${b.players}/${b.totalSlots}`;
    if (b.payment === 'partial') return `${formatArs(b.paidAmount)} de ${formatArs(b.price)}`;
    return PAYMENT_LABEL[b.payment];
  }

  protected label(cell: AgendaCell): string {
    const when = `${cell.courtName}, ${clockOf(cell.start)} a ${clockOf(cell.end)}`;
    if (cell.kind === 'free') {
      return cell.past ? `${when}, libre (ya pasó)` : `${when}, libre, ${formatArs(cell.price)}. Agregar una reserva manual`;
    }
    if (cell.kind === 'blocked') return `${when}, bloqueado: ${this.status(cell)}. Ver detalle`;
    return `${when}, ${KIND_LABEL[cell.kind].toLowerCase()}, ${cell.booking!.who}, ${this.status(cell)}. Ver detalle`;
  }

  protected readonly clockOf = clockOf;
}
