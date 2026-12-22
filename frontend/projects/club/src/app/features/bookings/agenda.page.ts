import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, input, linkedSignal, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { of } from 'rxjs';
import {
  BookingsApi,
  Icon,
  addDays,
  dayParts,
  formatArs,
  formatDayLong,
  isIsoDate,
  sportLabel,
  todayInCordoba,
  type AgendaBooking,
  type ClubAgendaResponse,
  type Id,
} from '@fillin/shared';
import { ClubStore } from '../../core/club.store';
import { Sheet } from '../../ui/sheet';
import {
  KIND_LABEL,
  buildColumn,
  mondayOf,
  summarize,
  visibleRange,
  type AgendaCell,
  type AgendaColumn,
  type CellKind,
} from './agenda-model';
import { CalendarFeed } from './calendar-feed';
import { ManualBookingForm, type ManualDraft } from './manual-booking-form';
import { SlotDetail } from './slot-detail';
import { TimeGrid, type GridColumn } from './time-grid';

type View = 'dia' | 'semana';
type Panel = { kind: 'new'; draft: ManualDraft } | { kind: 'detail'; cell: AgendaCell } | { kind: 'feed' };

const REFRESH_MS = 60_000;

/**
 * Occupancy calendar: a day of every court side by side, or a week of one court. Free turns add a
 * manual booking; bookings and blocks open their details. Refreshes every minute.
 */
@Component({
  selector: 'fi-agenda-page',
  imports: [CalendarFeed, Icon, ManualBookingForm, RouterLink, Sheet, SlotDetail, TimeGrid],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './agenda.page.html',
  styleUrls: ['./agenda.page.scss', './agenda-toolbar.scss'],
})
export class AgendaPage {
  private readonly api = inject(BookingsApi);
  private readonly router = inject(Router);
  protected readonly store = inject(ClubStore);

  /** ?fecha=2026-12-14 */
  readonly fecha = input<string>();
  /** ?vista=semana */
  readonly vista = input<string>();
  /** ?cancha=<id> (week view) */
  readonly cancha = input<string>();

  protected readonly now = signal(Date.now());
  protected readonly today = computed(() => todayInCordoba(new Date(this.now())));
  protected readonly date = computed(() => (isIsoDate(this.fecha()) ? this.fecha()! : this.today()));
  protected readonly view = computed<View>(() => (this.vista() === 'semana' ? 'semana' : 'dia'));
  private readonly from = computed(() => (this.view() === 'semana' ? mondayOf(this.date()) : this.date()));

  protected readonly agenda = rxResource({
    params: () => ({ club: this.store.club()?.id, from: this.from(), days: this.view() === 'semana' ? 7 : 1 }),
    stream: ({ params }) =>
      params.club ? this.api.agenda(params.club, params.from, params.days) : of<ClubAgendaResponse | null>(null),
  });
  protected readonly courts = computed(() => (this.agenda.hasValue() ? (this.agenda.value()?.courts ?? []) : []));
  protected readonly court = computed(() => this.courts().find((c) => c.id === this.cancha()) ?? this.courts()[0] ?? null);

  private readonly modelColumns = computed<AgendaColumn[]>(() => {
    const now = this.now();
    if (this.view() === 'dia') return this.courts().map((c) => buildColumn(c, this.date(), now));
    const court = this.court();
    return court ? Array.from({ length: 7 }, (_, i) => buildColumn(court, addDays(this.from(), i), now)) : [];
  });

  protected readonly columns = computed<GridColumn[]>(() =>
    this.modelColumns().map((col) => {
      const court = this.courts().find((c) => c.id === col.courtId)!;
      if (this.view() === 'dia') {
        return {
          key: col.key,
          title: col.courtName,
          subtitle: `${sportLabel(court.sport, court.format)} · ${court.indoor ? 'Techada' : 'Al aire libre'}`,
          isToday: col.date === this.today(),
          highlight: false,
          cells: col.cells,
        };
      }
      const parts = dayParts(col.date);
      return {
        key: col.key,
        title: `${parts.weekday} ${parts.day}`,
        subtitle: col.date === this.today() ? 'Hoy' : parts.month,
        isToday: col.date === this.today(),
        highlight: col.date === this.today(),
        cells: col.cells,
      };
    }),
  );
  protected readonly range = computed(() => visibleRange(this.modelColumns()));
  protected readonly summary = computed(() => summarize(this.modelColumns()));
  protected readonly legend = computed(() => {
    const s = this.summary();
    return (['free', 'booked', 'paid', 'blocked'] as const).map((kind: CellKind) => ({ kind, label: KIND_LABEL[kind], count: s[kind] }));
  });

  protected readonly rangeLabel = computed(() => {
    if (this.view() === 'dia') {
      const long = formatDayLong(this.date(), this.today());
      const full = formatDayLong(this.date(), '0000-01-01'); // a 'today' that never matches: always the full date
      return long === full ? full : `${long} · ${full}`;
    }
    const first = dayParts(this.from());
    const last = dayParts(addDays(this.from(), 6));
    return first.month === last.month
      ? `${first.day} al ${last.day} de ${last.month}`
      : `${first.day} de ${first.month} al ${last.day} de ${last.month}`;
  });

  private readonly panelState = signal<Panel | null>(null);
  protected readonly panel = this.panelState.asReadonly();
  protected readonly highlight = signal<Id | null>(null);
  protected readonly toast = signal<string | null>(null);
  private toastTimer?: ReturnType<typeof setTimeout>;

  /** What the sheet shows: the last panel stays while the sheet slides out. */
  protected readonly shown = linkedSignal<Panel | null, Panel | null>({
    source: this.panel,
    computation: (panel, previous) => panel ?? previous?.value ?? null,
  });

  /** Counts openings: the sheet's content is re-created on each one, so it starts fresh. */
  private openings = 0;
  protected readonly shownList = computed(() => {
    const shown = this.shown();
    return shown ? [{ seq: this.openings, panel: shown }] : [];
  });

  protected readonly panelTitle = computed(() => {
    const p = this.shown();
    if (!p) return '';
    if (p.kind === 'new') return 'Nueva reserva manual';
    if (p.kind === 'feed') return 'Sincronizar con tu calendario';
    return p.cell.booking ? p.cell.booking.who : 'Horario bloqueado';
  });

  constructor() {
    const timer = setInterval(() => {
      this.now.set(Date.now());
      if (!this.panel() && document.visibilityState === 'visible') this.agenda.reload();
    }, REFRESH_MS);
    inject(DestroyRef).onDestroy(() => {
      clearInterval(timer);
      clearTimeout(this.toastTimer);
    });
  }

  // ---- Navigation (kept in the URL, so a reload or a shared link shows the same thing)

  protected setView(view: View): void {
    this.navigate({ vista: view === 'semana' ? 'semana' : null });
  }

  protected step(direction: -1 | 1): void {
    this.navigate({ fecha: addDays(this.date(), direction * (this.view() === 'semana' ? 7 : 1)) });
  }

  protected goToday(): void {
    this.navigate({ fecha: null });
  }

  protected pickDate(value: string): void {
    if (isIsoDate(value)) this.navigate({ fecha: value === this.today() ? null : value });
  }

  protected pickCourt(id: Id): void {
    this.navigate({ cancha: id });
  }

  private navigate(params: Record<string, string | null>): void {
    void this.router.navigate([], { queryParams: params, queryParamsHandling: 'merge', replaceUrl: true });
  }

  // ---- Panels

  protected pick(cell: AgendaCell): void {
    if (cell.kind === 'free') {
      this.setPanel({ kind: 'new', draft: { courtId: cell.courtId, date: cell.date, start: cell.start, end: cell.end, price: cell.price } });
    } else {
      this.setPanel({ kind: 'detail', cell });
    }
  }

  /** "Nueva reserva": the next free turn on screen, or an empty form for the first court. */
  protected newBooking(): void {
    const next = this.modelColumns()
      .flatMap((c) => c.cells)
      .filter((c) => c.kind === 'free' && !c.past)
      .sort((a, b) => Date.parse(a.startsAt) - Date.parse(b.startsAt))[0];
    if (next) return this.pick(next);
    const court = this.court();
    if (!court) return;
    this.setPanel({ kind: 'new', draft: { courtId: court.id, date: this.date(), start: 18 * 60, end: 19 * 60 + 30, price: 0 } });
  }

  protected openFeed(): void {
    this.setPanel({ kind: 'feed' });
  }

  private setPanel(panel: Panel | null): void {
    if (panel && !this.panelState()) this.openings++;
    this.panelState.set(panel);
  }

  protected closePanel(): void {
    this.setPanel(null);
  }

  protected onSaved(id: Id): void {
    this.setPanel(null);
    this.highlight.set(id);
    this.flash('Listo: la reserva quedó cargada y el turno ocupado.');
    this.agenda.reload();
  }

  protected onChanged(booking: AgendaBooking): void {
    const p = this.panel();
    if (p?.kind === 'detail') {
      this.setPanel({ kind: 'detail', cell: { ...p.cell, booking, kind: booking.payment === 'paid' ? 'paid' : 'booked' } });
    }
    this.highlight.set(booking.id);
    this.flash(booking.payment === 'paid' ? 'Marcaste la reserva como cobrada.' : 'La reserva volvió a quedar a cobrar.');
    this.agenda.reload();
  }

  private flash(text: string): void {
    this.toast.set(text);
    clearTimeout(this.toastTimer);
    this.toastTimer = setTimeout(() => this.toast.set(null), 4000);
  }

  protected readonly formatArs = formatArs;
  protected readonly Math = Math;
}
