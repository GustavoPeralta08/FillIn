import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import {
  ApiError,
  ClubsApi,
  Icon,
  formatArs,
  sportLabel,
  type ClubResponse,
  type CourtResponse,
  type Weekday,
} from '@fillin/shared';
import {
  ALL_DAYS,
  MINUTES_PER_DAY,
  WEEK,
  WEEKDAYS,
  WEEKEND,
  clock,
  copyDay,
  findProblems,
  fromResponse,
  newKey,
  parseClock,
  replaceDays,
  sameSchedule,
  sortTurns,
  toRequest,
  type DraftTurn,
} from './schedule-model';
import { TurnGenerator, type GeneratedTurns } from './turn-generator';

const MAX_UNDO = 30;

/**
 * The weekly turns and prices of one court. Everything happens on a local draft (select turns
 * to change their price or time, build whole days, copy a day) and is saved in one go.
 */
@Component({
  selector: 'fi-schedule-editor',
  imports: [Icon, TurnGenerator],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './schedule-editor.html',
  styleUrls: ['./schedule-editor.scss', './schedule-bars.scss'],
  host: { '(window:beforeunload)': 'onBeforeUnload($event)', '(document:keydown.escape)': 'clearSelection()' },
})
export class ScheduleEditor {
  private readonly api = inject(ClubsApi);

  readonly club = input.required<ClubResponse>();
  readonly court = input.required<CourtResponse>();
  /** All the club's courts, to copy the week to others. */
  readonly courts = input<readonly CourtResponse[]>([]);

  protected readonly week = WEEK;
  protected readonly loading = signal(true);
  protected readonly loadError = signal<string | null>(null);
  private readonly saved = signal<readonly DraftTurn[]>([]);
  protected readonly draft = signal<readonly DraftTurn[]>([]);
  private readonly history = signal<readonly (readonly DraftTurn[])[]>([]);
  protected readonly selected = signal<ReadonlySet<string>>(new Set());

  protected readonly showGenerator = signal(false);
  protected readonly copyFrom = signal<Weekday | null>(null);
  protected readonly copyTargets = signal<ReadonlySet<Weekday>>(new Set());
  protected readonly showCopyCourts = signal(false);
  protected readonly copyCourtTargets = signal<ReadonlySet<string>>(new Set());
  protected readonly copyingCourts = signal(false);
  protected readonly copyCourtsResult = signal<{ ok: string[]; failed: string[] } | null>(null);

  protected readonly saving = signal(false);
  protected readonly saveError = signal<string | null>(null);
  protected readonly notice = signal<string | null>(null);
  private noticeTimer: ReturnType<typeof setTimeout> | undefined;

  // Bulk edit fields
  protected readonly bulkPrice = signal('');
  protected readonly bulkStart = signal('');
  protected readonly bulkEnd = signal('');
  protected readonly bulkError = signal<string | null>(null);

  readonly dirty = computed(() => !sameSchedule(this.saved(), this.draft()));
  protected readonly problems = computed(() => findProblems(this.draft()));
  protected readonly canUndo = computed(() => this.history().length > 0);
  protected readonly days = computed(() =>
    WEEK.map((d) => ({ ...d, turns: this.draft().filter((t) => t.weekday === d.value) })),
  );
  protected readonly selectedTurns = computed(() => this.draft().filter((t) => this.selected().has(t.key)));
  protected readonly summary = computed(() => {
    const turns = this.draft();
    if (turns.length === 0) return null;
    const prices = turns.map((t) => t.price);
    const open = new Set(turns.map((t) => t.weekday)).size;
    return { count: turns.length, open, min: Math.min(...prices), max: Math.max(...prices) };
  });
  protected readonly otherCourts = computed(() => this.courts().filter((c) => c.id !== this.court().id));
  protected readonly defaultDuration = computed(() => (this.court().sport === 'padel' ? 90 : 60));

  constructor() {
    // A different court: load its week (the page confirms before leaving unsaved changes).
    effect(() => {
      const court = this.court();
      untracked(() => void this.load(court));
    });

    // One turn selected: its times prefill the bulk bar; several: only the price.
    effect(() => {
      const turns = this.selectedTurns();
      untracked(() => {
        this.bulkError.set(null);
        if (turns.length === 1) {
          this.bulkStart.set(clock(turns[0].start));
          this.bulkEnd.set(clock(turns[0].end));
        }
        const prices = new Set(turns.map((t) => t.price));
        this.bulkPrice.set(prices.size === 1 ? String([...prices][0]) : '');
      });
    });
  }

  protected async load(court = this.court()): Promise<void> {
    this.loading.set(true);
    this.loadError.set(null);
    this.reset([]);
    try {
      const response = await firstValueFrom(this.api.schedule(this.club().id, court.id));
      if (court.id !== this.court().id) return;
      const turns = fromResponse(response.slots);
      this.reset(turns);
      this.showGenerator.set(turns.length === 0);
    } catch (error) {
      this.loadError.set(ApiError.from(error).message);
    } finally {
      this.loading.set(false);
    }
  }

  // ---- Selection

  protected isSelected(key: string): boolean {
    return this.selected().has(key);
  }

  protected toggle(key: string): void {
    this.selected.update((set) => {
      const next = new Set(set);
      if (next.has(key)) next.delete(key);
      else next.add(key);
      return next;
    });
  }

  protected dayState(day: Weekday): 'all' | 'some' | 'none' {
    const turns = this.draft().filter((t) => t.weekday === day);
    const count = turns.filter((t) => this.selected().has(t.key)).length;
    return count === 0 ? 'none' : count === turns.length ? 'all' : 'some';
  }

  protected toggleDay(day: Weekday): void {
    const keys = this.draft().filter((t) => t.weekday === day).map((t) => t.key);
    const all = this.dayState(day) === 'all';
    this.selected.update((set) => {
      const next = new Set(set);
      keys.forEach((k) => (all ? next.delete(k) : next.add(k)));
      return next;
    });
  }

  clearSelection(): void {
    if (this.selected().size) this.selected.set(new Set());
  }

  // ---- Edits (all undoable)

  protected addTurn(day: Weekday): void {
    const list = this.draft().filter((t) => t.weekday === day);
    const slot = freeSlot(list, this.defaultDuration());
    if (!slot) {
      this.flash(`El ${this.dayName(day).toLowerCase()} ya está completo: no queda lugar para otro turno.`);
      return;
    }
    const turn: DraftTurn = { key: newKey(), weekday: day, ...slot, price: list.at(-1)?.price ?? 0 };
    this.mutate((turns) => sortTurns([...turns, turn]), `Agregaste un turno el ${this.dayName(day).toLowerCase()}. Ajustá horario y precio abajo.`);
    this.selected.set(new Set([turn.key]));
  }

  protected applyPrice(): void {
    const value = this.bulkPrice().trim();
    const price = Number(value);
    if (value === '' || !Number.isFinite(price) || price < 0) {
      this.bulkError.set('Poné un precio válido.');
      return;
    }
    const keys = this.selected();
    this.mutate(
      (turns) => turns.map((t) => (keys.has(t.key) ? { ...t, price } : t)),
      `Precio actualizado en ${keys.size === 1 ? '1 turno' : keys.size + ' turnos'}.`,
    );
  }

  protected applyTimes(): void {
    const [turn] = this.selectedTurns();
    const start = parseClock(this.bulkStart());
    const end = parseClock(this.bulkEnd(), true);
    if (!turn || start === null || end === null) {
      this.bulkError.set('Completá el horario.');
      return;
    }
    if (end <= start) {
      this.bulkError.set('El turno tiene que terminar después de empezar.');
      return;
    }
    this.mutate((turns) => sortTurns(turns.map((t) => (t.key === turn.key ? { ...t, start, end } : t))), 'Horario actualizado.');
  }

  protected removeSelected(): void {
    const keys = this.selected();
    const count = keys.size;
    this.mutate((turns) => turns.filter((t) => !keys.has(t.key)), count === 1 ? 'Quitaste 1 turno.' : `Quitaste ${count} turnos.`);
    this.selected.set(new Set());
  }

  protected generated(result: GeneratedTurns): void {
    this.mutate(
      (turns) => replaceDays(turns, result.days, result.turns),
      `Armaste ${result.turns.length} turnos en ${result.days.length === 1 ? '1 día' : result.days.length + ' días'}.`,
    );
    this.selected.set(new Set());
    this.showGenerator.set(false);
  }

  protected clearDay(day: Weekday): void {
    this.mutate((turns) => turns.filter((t) => t.weekday !== day), `El ${this.dayName(day).toLowerCase()} quedó cerrado.`);
  }

  protected openCopy(day: Weekday): void {
    this.copyFrom.set(this.copyFrom() === day ? null : day);
    this.copyTargets.set(new Set());
  }

  protected toggleCopyTarget(day: Weekday): void {
    this.copyTargets.update((set) => toggled(set, day));
  }

  protected setCopyTargets(days: readonly Weekday[]): void {
    const from = this.copyFrom();
    this.copyTargets.set(new Set(days.filter((d) => d !== from)));
  }

  protected applyCopy(): void {
    const from = this.copyFrom();
    const targets = ALL_DAYS.filter((d) => this.copyTargets().has(d));
    if (!from || targets.length === 0) return;
    this.mutate(
      (turns) => copyDay(turns, from, targets),
      `Copiaste el ${this.dayName(from).toLowerCase()} a ${targets.length === 1 ? this.dayName(targets[0]).toLowerCase() : targets.length + ' días'}.`,
    );
    this.copyFrom.set(null);
  }

  protected undo(): void {
    const history = this.history();
    if (!history.length) return;
    this.draft.set(history.at(-1)!);
    this.history.set(history.slice(0, -1));
    this.selected.set(new Set());
    this.flash('Deshiciste el último cambio.');
  }

  protected discard(): void {
    this.reset(this.saved());
    this.flash('Descartaste los cambios.');
  }

  // ---- Save

  protected async save(): Promise<void> {
    if (this.saving()) return;
    if (this.problems().size > 0) {
      this.saveError.set('Hay turnos que se pisan o terminan antes de empezar (marcados en rojo). Corregilos para guardar.');
      return;
    }
    this.saving.set(true);
    this.saveError.set(null);
    try {
      const response = await firstValueFrom(
        this.api.replaceSchedule(this.club().id, this.court().id, { slots: toRequest(this.draft()) }),
      );
      this.reset(fromResponse(response.slots));
      this.flash('¡Listo! Guardaste los horarios.');
    } catch (error) {
      this.saveError.set(ApiError.from(error).message);
    } finally {
      this.saving.set(false);
    }
  }

  // ---- Copy the (saved) week to other courts

  protected toggleCopyCourt(id: string): void {
    this.copyCourtTargets.update((set) => toggled(set, id));
  }

  protected async copyToCourts(): Promise<void> {
    const targets = this.otherCourts().filter((c) => this.copyCourtTargets().has(c.id));
    if (!targets.length || this.copyingCourts()) return;
    this.copyingCourts.set(true);
    const slots = toRequest(this.saved());
    const results = await Promise.allSettled(
      targets.map((c) => firstValueFrom(this.api.replaceSchedule(this.club().id, c.id, { slots }))),
    );
    this.copyCourtsResult.set({
      ok: targets.filter((_, i) => results[i].status === 'fulfilled').map((c) => c.name),
      failed: targets.filter((_, i) => results[i].status === 'rejected').map((c) => c.name),
    });
    this.copyingCourts.set(false);
    if (results.every((r) => r.status === 'fulfilled')) {
      this.showCopyCourts.set(false);
      this.copyCourtTargets.set(new Set());
      this.flash(`Copiaste la semana a ${targets.map((c) => c.name).join(', ')}.`);
    }
  }

  // ---- Helpers

  onBeforeUnload(event: BeforeUnloadEvent): void {
    if (this.dirty()) event.preventDefault();
  }

  protected dayName(day: Weekday): string {
    return WEEK.find((d) => d.value === day)!.long;
  }

  protected turnLabel(t: DraftTurn): string {
    const state = this.problems().has(t.key) ? ', se pisa con otro turno' : '';
    return `${this.dayName(t.weekday)} de ${clock(t.start)} a ${clock(t.end)}, ${formatArs(t.price)}${state}`;
  }

  private mutate(change: (turns: readonly DraftTurn[]) => readonly DraftTurn[], message: string): void {
    this.history.update((h) => [...h.slice(-MAX_UNDO + 1), this.draft()]);
    this.draft.set(change(this.draft()));
    this.saveError.set(null);
    this.flash(message);
  }

  private reset(turns: readonly DraftTurn[]): void {
    this.saved.set(turns);
    this.draft.set(turns);
    this.history.set([]);
    this.selected.set(new Set());
    this.copyFrom.set(null);
    this.copyCourtsResult.set(null);
    this.saveError.set(null);
  }

  private flash(message: string): void {
    this.notice.set(message);
    clearTimeout(this.noticeTimer);
    this.noticeTimer = setTimeout(() => this.notice.set(null), 4000);
  }

  protected readonly clock = clock;
  protected readonly formatArs = formatArs;
  protected readonly sportLabel = sportLabel;
  protected readonly weekdays = WEEKDAYS;
  protected readonly weekend = WEEKEND;
  protected readonly allDays = ALL_DAYS;
}

/**
 * Where a new turn fits: right after the last one (as long as the last, cut at midnight), else
 * right before the first one, else nothing. An empty day starts at 18:00.
 */
function freeSlot(day: readonly DraftTurn[], defaultDuration: number): { start: number; end: number } | null {
  const first = day[0];
  const last = day.at(-1);
  if (!first || !last) return { start: 18 * 60, end: 18 * 60 + defaultDuration };
  const duration = last.end - last.start;
  if (last.end < MINUTES_PER_DAY) return { start: last.end, end: Math.min(last.end + duration, MINUTES_PER_DAY) };
  if (first.start > 0) return { start: Math.max(0, first.start - duration), end: first.start };
  return null;
}

function toggled<T>(set: ReadonlySet<T>, value: T): ReadonlySet<T> {
  const next = new Set(set);
  if (next.has(value)) next.delete(value);
  else next.add(value);
  return next;
}
