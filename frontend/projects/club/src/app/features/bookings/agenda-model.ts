import {
  addDays,
  type AgendaBlock,
  type AgendaBooking,
  type AgendaCourt,
  type Ars,
  type Id,
  type IsoDate,
  type IsoDateTime,
} from '@fillin/shared';

/** What the club sees in a slot of the calendar. */
export type CellKind = 'free' | 'booked' | 'paid' | 'blocked';

export interface AgendaCell {
  readonly key: string;
  readonly kind: CellKind;
  readonly courtId: Id;
  readonly courtName: string;
  readonly date: IsoDate;
  /** Minutes from the local midnight of `date`, clipped to the day (0–1440). */
  readonly start: number;
  readonly end: number;
  readonly startsAt: IsoDateTime;
  readonly endsAt: IsoDateTime;
  /** The turn's price (free), or the booking's price. 0 for blocks. */
  readonly price: Ars;
  readonly booking?: AgendaBooking;
  readonly block?: AgendaBlock;
  /** Already over: a free turn there can't be booked anymore. */
  readonly past: boolean;
  /** Side-by-side position when items overlap (a block over a booking). */
  readonly lane: number;
  readonly lanes: number;
}

export interface AgendaColumn {
  readonly key: string;
  readonly courtId: Id;
  readonly courtName: string;
  readonly date: IsoDate;
  readonly cells: readonly AgendaCell[];
  /** From the first turn or booking of the day to the last (minutes); null on a day without either. */
  readonly hours: { readonly start: number; readonly end: number } | null;
}

export interface AgendaSummary {
  readonly free: number;
  readonly booked: number;
  readonly paid: number;
  readonly blocked: number;
  /** Booked or paid, out of every bookable turn (blocked ones don't count). 0–1. */
  readonly occupancy: number;
  readonly collected: Ars;
  readonly toCollect: Ars;
}

export const DAY_MINUTES = 24 * 60;

/** Córdoba has no daylight saving time: always UTC−3. */
const OFFSET = '-03:00';

export function dayStartMs(date: IsoDate): number {
  return Date.parse(`${date}T00:00:00${OFFSET}`);
}

/** Minutes from the local midnight of `date`, clipped to that day. */
export function minutesInDay(instant: IsoDateTime, date: IsoDate): number {
  const minutes = Math.round((Date.parse(instant) - dayStartMs(date)) / 60_000);
  return Math.min(DAY_MINUTES, Math.max(0, minutes));
}

/** "2026-12-09T18:00:00-03:00" for a local date and minutes (1440 = next midnight). */
export function localInstant(date: IsoDate, minutes: number): IsoDateTime {
  const day = minutes >= DAY_MINUTES ? addDays(date, 1) : date;
  const m = minutes % DAY_MINUTES;
  const hh = String(Math.floor(m / 60)).padStart(2, '0');
  const mm = String(m % 60).padStart(2, '0');
  return `${day}T${hh}:${mm}:00${OFFSET}`;
}

/** Monday of the week of `date`. */
export function mondayOf(date: IsoDate): IsoDate {
  const weekday = new Date(`${date}T00:00:00Z`).getUTCDay();
  return addDays(date, -((weekday + 6) % 7));
}

function overlaps(a: { startsAt: string; endsAt: string }, b: { startsAt: string; endsAt: string }): boolean {
  return Date.parse(a.startsAt) < Date.parse(b.endsAt) && Date.parse(b.startsAt) < Date.parse(a.endsAt);
}

/**
 * One court on one day: its bookings and blocks as they are, plus every turn of the day that
 * nothing occupies (free). A turn belongs to the day it starts.
 */
export function buildColumn(court: AgendaCourt, date: IsoDate, now: number): AgendaColumn {
  const day = { startsAt: new Date(dayStartMs(date)).toISOString(), endsAt: new Date(dayStartMs(addDays(date, 1))).toISOString() };
  const bookings = court.bookings.filter((b) => overlaps(b, day));
  const blocks = court.blocks.filter((b) => overlaps(b, day));
  const busy = [...bookings, ...blocks];

  const base = (key: string, kind: CellKind, item: { startsAt: string; endsAt: string }, price: Ars) => ({
    key: `${court.id}|${date}|${key}`,
    kind,
    courtId: court.id,
    courtName: court.name,
    date,
    start: minutesInDay(item.startsAt, date),
    end: minutesInDay(item.endsAt, date),
    startsAt: item.startsAt,
    endsAt: item.endsAt,
    price,
    past: Date.parse(item.endsAt) <= now,
  });

  const dayTurns = court.turns.filter(
    (t) => Date.parse(t.startsAt) >= dayStartMs(date) && Date.parse(t.startsAt) < dayStartMs(addDays(date, 1)),
  );
  const spans = [...dayTurns, ...bookings].map((t) => [minutesInDay(t.startsAt, date), minutesInDay(t.endsAt, date)]);
  const hours = spans.length
    ? { start: Math.min(...spans.map(([s]) => s)), end: Math.max(...spans.map(([, e]) => e)) }
    : null;

  const cells = [
    ...bookings.map((b) => ({ ...base(`b-${b.id}`, b.payment === 'paid' ? 'paid' : 'booked', b, b.price), booking: b })),
    ...blocks.map((b) => ({ ...base(`x-${b.id}`, 'blocked', b, 0), block: b })),
    ...dayTurns
      .filter((t) => !busy.some((b) => overlaps(t, b)))
      .map((t) => base(`t-${t.startsAt}`, 'free', t, t.price)),
  ].sort((a, b) => a.start - b.start || b.end - a.end);

  return { key: `${court.id}|${date}`, courtId: court.id, courtName: court.name, date, cells: withLanes(cells), hours };
}

/** Overlapping items share the width: each group of overlaps gets as many lanes as it needs. */
export function withLanes<T extends { start: number; end: number }>(sorted: readonly T[]): (T & { lane: number; lanes: number })[] {
  const result: (T & { lane: number; lanes: number })[] = [];
  let group: (T & { lane: number; lanes: number })[] = [];
  let laneEnds: number[] = [];
  let groupEnd = -1;

  const close = () => {
    const lanes = laneEnds.length;
    group.forEach((item) => (item.lanes = lanes));
    result.push(...group);
    group = [];
    laneEnds = [];
  };

  for (const item of sorted) {
    if (item.start >= groupEnd && group.length) close();
    let lane = laneEnds.findIndex((end) => end <= item.start);
    if (lane === -1) lane = laneEnds.push(0) - 1;
    laneEnds[lane] = item.end;
    groupEnd = Math.max(groupEnd, item.end);
    group.push({ ...item, lane, lanes: 1 });
  }
  if (group.length) close();
  return result;
}

/** Hours shown: from the earliest to the latest turn or booking (whole hours), 08–23 when there are none. */
export function visibleRange(columns: readonly AgendaColumn[]): { start: number; end: number } {
  const hours = columns.flatMap((c) => (c.hours ? [c.hours] : []));
  if (!hours.length) return { start: 8 * 60, end: 23 * 60 };
  const start = Math.min(...hours.map((h) => h.start));
  const end = Math.max(...hours.map((h) => h.end));
  return { start: Math.floor(start / 60) * 60, end: Math.min(DAY_MINUTES, Math.ceil(end / 60) * 60) };
}

export function summarize(columns: readonly AgendaColumn[]): AgendaSummary {
  const cells = columns.flatMap((c) => c.cells);
  const count = (kind: CellKind) => cells.filter((c) => c.kind === kind).length;
  const free = count('free');
  const booked = count('booked');
  const paid = count('paid');
  const bookings = cells.flatMap((c) => (c.booking ? [c.booking] : []));
  return {
    free,
    booked,
    paid,
    blocked: count('blocked'),
    occupancy: free + booked + paid === 0 ? 0 : (booked + paid) / (free + booked + paid),
    collected: bookings.reduce((sum, b) => sum + b.paidAmount, 0),
    toCollect: bookings.reduce((sum, b) => sum + Math.max(0, b.price - b.paidAmount), 0),
  };
}

export const KIND_LABEL: Record<CellKind, string> = {
  free: 'Libre',
  booked: 'Reservado',
  paid: 'Pagado',
  blocked: 'Bloqueado',
};

export const PAYMENT_LABEL: Record<AgendaBooking['payment'], string> = {
  paid: 'Pagado',
  partial: 'Pago parcial',
  pending: 'Pago pendiente',
  at_club: 'A cobrar en el club',
};

export const BLOCK_LABEL: Record<AgendaBlock['reason'], string> = {
  maintenance: 'Mantenimiento',
  event: 'Evento',
  manual_booking: 'Reserva manual',
};

/** "18:00", from minutes (1440 → "00:00"). */
export function clockOf(minutes: number): string {
  const m = minutes % DAY_MINUTES;
  return `${String(Math.floor(m / 60)).padStart(2, '0')}:${String(m % 60).padStart(2, '0')}`;
}
