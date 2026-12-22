import type { Ars, IsoTime, PriceSlotRequest, PriceSlotResponse, Weekday } from '@fillin/shared';

/**
 * The weekly schedule as the club edits it: each turn is one bookable slot with its price
 * (e.g. Monday 18:00–19:30, $ 32.000). Times are minutes from midnight; an end of 1440 is
 * midnight (the API's "00:00:00" end).
 */
export interface DraftTurn {
  /** Local identity while editing (not the API id: the whole week is replaced on save). */
  readonly key: string;
  readonly weekday: Weekday;
  readonly start: number;
  readonly end: number;
  readonly price: Ars;
}

export interface TurnShape {
  readonly start: number;
  readonly end: number;
  readonly price: Ars;
}

export const MINUTES_PER_DAY = 24 * 60;

/** Monday first, as Argentine calendars show it. */
export const WEEK: readonly { readonly value: Weekday; readonly short: string; readonly long: string }[] = [
  { value: 'monday', short: 'Lun', long: 'Lunes' },
  { value: 'tuesday', short: 'Mar', long: 'Martes' },
  { value: 'wednesday', short: 'Mié', long: 'Miércoles' },
  { value: 'thursday', short: 'Jue', long: 'Jueves' },
  { value: 'friday', short: 'Vie', long: 'Viernes' },
  { value: 'saturday', short: 'Sáb', long: 'Sábado' },
  { value: 'sunday', short: 'Dom', long: 'Domingo' },
];

export const WEEKDAYS: readonly Weekday[] = ['monday', 'tuesday', 'wednesday', 'thursday', 'friday'];
export const WEEKEND: readonly Weekday[] = ['saturday', 'sunday'];
export const ALL_DAYS: readonly Weekday[] = WEEK.map((d) => d.value);

let nextKey = 0;
export function newKey(): string {
  return `t${++nextKey}`;
}

/** "18:30:00" → 1110. */
export function startMinutes(time: IsoTime): number {
  const [h, m] = time.split(':').map(Number);
  return h * 60 + m;
}

/** Like startMinutes, but "00:00:00" as an end means midnight (1440). */
export function endMinutes(time: IsoTime): number {
  const minutes = startMinutes(time);
  return minutes === 0 ? MINUTES_PER_DAY : minutes;
}

/** 1110 → "18:30:00"; 1440 → "00:00:00". */
export function toIsoTime(minutes: number): IsoTime {
  const m = minutes % MINUTES_PER_DAY;
  return `${String(Math.floor(m / 60)).padStart(2, '0')}:${String(m % 60).padStart(2, '0')}:00`;
}

/** 1110 → "18:30"; 1440 → "00:00". */
export function clock(minutes: number): string {
  return toIsoTime(minutes).slice(0, 5);
}

/** "18:30" (an <input type=time> value) → 1110, or null. As an end, "00:00" is midnight. */
export function parseClock(value: string, asEnd = false): number | null {
  const match = /^(\d{1,2}):(\d{2})$/.exec(value.trim());
  if (!match) return null;
  const minutes = Number(match[1]) * 60 + Number(match[2]);
  if (Number(match[1]) > 23 || Number(match[2]) > 59) return null;
  return asEnd && minutes === 0 ? MINUTES_PER_DAY : minutes;
}

export function fromResponse(slots: readonly PriceSlotResponse[]): DraftTurn[] {
  return sortTurns(
    slots.map((s) => ({
      key: newKey(),
      weekday: s.weekday,
      start: startMinutes(s.startTime),
      end: endMinutes(s.endTime),
      price: s.price,
    })),
  );
}

export function toRequest(turns: readonly DraftTurn[]): PriceSlotRequest[] {
  return sortTurns(turns).map((t) => ({
    weekday: t.weekday,
    startTime: toIsoTime(t.start),
    endTime: toIsoTime(t.end),
    price: t.price,
  }));
}

export function sortTurns(turns: readonly DraftTurn[]): DraftTurn[] {
  const order = new Map(ALL_DAYS.map((d, i) => [d, i]));
  return [...turns].sort((a, b) => order.get(a.weekday)! - order.get(b.weekday)! || a.start - b.start);
}

export interface GenerateOptions {
  readonly from: number;
  readonly to: number;
  readonly duration: number;
  readonly price: Ars;
  /** Optional higher price from this time on (turns starting at or after it). */
  readonly peakFrom?: number | null;
  readonly peakPrice?: Ars | null;
}

/** Consecutive turns of `duration` from `from` until `to`; a remainder too short for a turn is left out. */
export function generateTurns(options: GenerateOptions): TurnShape[] {
  const { from, to, duration, price, peakFrom, peakPrice } = options;
  if (duration <= 0 || to <= from) return [];
  const turns: TurnShape[] = [];
  for (let start = from; start + duration <= to; start += duration) {
    const peak = peakFrom != null && peakPrice != null && start >= peakFrom;
    turns.push({ start, end: start + duration, price: peak ? peakPrice : price });
  }
  return turns;
}

/** Replaces the turns of `days` with `shape` on each of them. */
export function replaceDays(turns: readonly DraftTurn[], days: readonly Weekday[], shape: readonly TurnShape[]): DraftTurn[] {
  const kept = turns.filter((t) => !days.includes(t.weekday));
  const added = days.flatMap((weekday) => shape.map((s) => ({ key: newKey(), weekday, ...s })));
  return sortTurns([...kept, ...added]);
}

/** Copies one day's turns onto other days (their turns are replaced). */
export function copyDay(turns: readonly DraftTurn[], from: Weekday, to: readonly Weekday[]): DraftTurn[] {
  const shape = turns.filter((t) => t.weekday === from).map(({ start, end, price }) => ({ start, end, price }));
  return replaceDays(turns, to.filter((d) => d !== from), shape);
}

/** Keys of turns that are invalid (end before start) or overlap another turn of the same day. */
export function findProblems(turns: readonly DraftTurn[]): ReadonlySet<string> {
  const bad = new Set<string>();
  for (const day of ALL_DAYS) {
    const list = turns.filter((t) => t.weekday === day).sort((a, b) => a.start - b.start);
    list.forEach((t, i) => {
      if (t.end <= t.start || t.price < 0) bad.add(t.key);
      const previous = list[i - 1];
      if (previous && t.start < previous.end) {
        bad.add(t.key);
        bad.add(previous.key);
      }
    });
  }
  return bad;
}

/** Same turns (ignoring keys)? To tell whether the draft has unsaved changes. */
export function sameSchedule(a: readonly DraftTurn[], b: readonly DraftTurn[]): boolean {
  const flat = (turns: readonly DraftTurn[]) => JSON.stringify(toRequest(turns));
  return flat(a) === flat(b);
}

/** "1 h 30 min", "1 h", "45 min". */
export function formatMinutes(minutes: number): string {
  const h = Math.floor(minutes / 60);
  const m = minutes % 60;
  if (h === 0) return `${m} min`;
  return m === 0 ? `${h} h` : `${h} h ${m} min`;
}
