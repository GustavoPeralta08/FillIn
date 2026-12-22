import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import {
  ApiError,
  ClubsApi,
  Icon,
  addDays,
  cordobaDateOf,
  dayParts,
  formatTime,
  todayInCordoba,
  type BlockReason,
  type BlockResponse,
  type ClubResponse,
  type CourtResponse,
  type IsoDate,
} from '@fillin/shared';

/** Córdoba has no daylight saving time: local times always carry -03:00. */
const CORDOBA_OFFSET = '-03:00';

const REASONS: readonly { value: BlockReason; label: string; hint: string }[] = [
  { value: 'maintenance', label: 'Mantenimiento', hint: 'Arreglos, limpieza, césped' },
  { value: 'event', label: 'Evento', hint: 'Torneo, clase, cumpleaños' },
];

const REASON_LABEL: Record<BlockReason, string> = {
  maintenance: 'Mantenimiento',
  event: 'Evento',
  manual_booking: 'Reserva manual',
};

interface BlockView {
  readonly block: BlockResponse;
  readonly date: string;
  readonly time: string;
  readonly reason: string;
}

/**
 * Blocks: periods when a court can't be booked (maintenance, an event). Players don't see those
 * turns. A block can be created on several courts at once.
 */
@Component({
  selector: 'fi-blocks-panel',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './blocks-panel.html',
  styleUrl: './blocks-panel.scss',
})
export class BlocksPanel {
  private readonly api = inject(ClubsApi);

  readonly club = input.required<ClubResponse>();
  readonly court = input.required<CourtResponse>();
  readonly courts = input<readonly CourtResponse[]>([]);

  protected readonly reasons = REASONS;
  protected readonly blocks = signal<readonly BlockResponse[]>([]);
  protected readonly loading = signal(true);
  protected readonly loadError = signal<string | null>(null);

  protected readonly reason = signal<BlockReason | null>(null);
  protected readonly allDay = signal(false);
  protected readonly fromDate = signal(todayInCordoba());
  protected readonly fromTime = signal('08:00');
  protected readonly toDate = signal(todayInCordoba());
  protected readonly toTime = signal('12:00');
  protected readonly targets = signal<ReadonlySet<string>>(new Set());
  protected readonly submitted = signal(false);
  protected readonly creating = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly removing = signal<string | null>(null);
  protected readonly notice = signal<{ text: string; undo?: BlockResponse } | null>(null);
  private noticeTimer: ReturnType<typeof setTimeout> | undefined;

  protected readonly today = todayInCordoba();

  protected readonly period = computed(() => {
    const from = this.allDay() ? `${this.fromDate()}T00:00` : `${this.fromDate()}T${this.fromTime()}`;
    const to = this.allDay() ? `${addDays(this.toDate(), 1)}T00:00` : `${this.toDate()}T${this.toTime()}`;
    return { startsAt: `${from}:00${CORDOBA_OFFSET}`, endsAt: `${to}:00${CORDOBA_OFFSET}` };
  });

  protected readonly errors = computed(() => {
    const errors: Record<string, string> = {};
    if (!this.reason()) errors['reason'] = 'Elegí el motivo.';
    const { startsAt, endsAt } = this.period();
    const start = Date.parse(startsAt);
    const end = Date.parse(endsAt);
    if (!Number.isFinite(start) || !Number.isFinite(end)) errors['period'] = 'Completá desde y hasta cuándo.';
    else if (end <= start) errors['period'] = 'El bloqueo tiene que terminar después de empezar.';
    else if (end <= Date.now()) errors['period'] = 'Ese horario ya pasó.';
    if (this.targets().size === 0) errors['courts'] = 'Elegí al menos una cancha.';
    return errors;
  });

  protected readonly views = computed<BlockView[]>(() =>
    [...this.blocks()]
      .sort((a, b) => a.startsAt.localeCompare(b.startsAt))
      .map((block) => ({ block, ...describe(block), reason: REASON_LABEL[block.reason] })),
  );

  constructor() {
    effect(() => {
      const court = this.court();
      untracked(() => {
        this.targets.set(new Set([court.id]));
        void this.load(court);
      });
    });
  }

  protected async load(court = this.court()): Promise<void> {
    this.loading.set(true);
    this.loadError.set(null);
    try {
      const blocks = await firstValueFrom(this.api.blocks(this.club().id, court.id));
      if (court.id === this.court().id) this.blocks.set(blocks);
    } catch (error) {
      this.loadError.set(ApiError.from(error).message);
    } finally {
      this.loading.set(false);
    }
  }

  protected setFromDate(value: string): void {
    this.fromDate.set(value);
    // Keep "hasta" not before "desde".
    if (this.toDate() < value) this.toDate.set(value);
  }

  protected toggleTarget(id: string): void {
    this.targets.update((set) => {
      const next = new Set(set);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });
  }

  protected async create(): Promise<void> {
    this.submitted.set(true);
    this.formError.set(null);
    if (Object.keys(this.errors()).length > 0 || this.creating()) return;

    this.creating.set(true);
    const request = { ...this.period(), reason: this.reason()! };
    const courts = this.courts().filter((c) => this.targets().has(c.id));
    const results = await Promise.allSettled(
      courts.map((c) => firstValueFrom(this.api.createBlock(this.club().id, c.id, request))),
    );
    this.creating.set(false);

    const failed = courts
      .map((c, i) => ({ court: c, result: results[i] }))
      .filter((r) => r.result.status === 'rejected')
      .map((r) => `${r.court.name}: ${ApiError.from((r.result as PromiseRejectedResult).reason).message}`);
    const mine = results[courts.findIndex((c) => c.id === this.court().id)];
    if (mine?.status === 'fulfilled') this.blocks.update((list) => [...list, mine.value]);

    if (failed.length) {
      this.formError.set(failed.join(' '));
      return;
    }
    this.submitted.set(false);
    this.flash({ text: courts.length === 1 ? 'Bloqueaste ese horario.' : `Bloqueaste ese horario en ${courts.length} canchas.` });
  }

  protected async remove(block: BlockResponse): Promise<void> {
    if (this.removing()) return;
    this.removing.set(block.id);
    try {
      await firstValueFrom(this.api.deleteBlock(this.club().id, this.court().id, block.id));
      this.blocks.update((list) => list.filter((b) => b.id !== block.id));
      this.flash({ text: 'Quitaste el bloqueo.', undo: block });
    } catch (error) {
      this.flash({ text: ApiError.from(error).message });
    } finally {
      this.removing.set(null);
    }
  }

  protected async undoRemove(block: BlockResponse): Promise<void> {
    this.notice.set(null);
    try {
      const restored = await firstValueFrom(
        this.api.createBlock(this.club().id, this.court().id, { startsAt: block.startsAt, endsAt: block.endsAt, reason: block.reason }),
      );
      this.blocks.update((list) => [...list, restored]);
      this.flash({ text: 'Volviste a bloquear ese horario.' });
    } catch (error) {
      this.flash({ text: ApiError.from(error).message });
    }
  }

  private flash(notice: { text: string; undo?: BlockResponse }): void {
    this.notice.set(notice);
    clearTimeout(this.noticeTimer);
    this.noticeTimer = setTimeout(() => this.notice.set(null), 6000);
  }
}

/** "Sáb 12 dic · 08:00 – 12:00", "Sáb 12 dic · todo el día", "Sáb 12 dic 20:00 → Dom 13 dic 02:00". */
function describe(block: BlockResponse): { date: string; time: string } {
  const startDate = cordobaDateOf(block.startsAt);
  const endDate = cordobaDateOf(block.endsAt);
  const start = formatTime(block.startsAt);
  const end = formatTime(block.endsAt);
  const day = (d: IsoDate) => {
    const p = dayParts(d);
    return `${capitalize(p.weekday)} ${p.day} ${p.month}`;
  };

  if (start === '00:00' && end === '00:00') {
    const last = addDays(endDate, -1);
    return { date: last === startDate ? day(startDate) : `${day(startDate)} al ${day(last)}`, time: 'Todo el día' };
  }
  if (startDate === endDate) return { date: day(startDate), time: `${start} – ${end}` };
  return { date: `${day(startDate)} ${start}`, time: `hasta ${day(endDate)} ${end}` };
}

function capitalize(text: string): string {
  return text.charAt(0).toUpperCase() + text.slice(1);
}
