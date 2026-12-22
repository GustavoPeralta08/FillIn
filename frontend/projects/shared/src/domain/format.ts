import type { Ars, FootballFormat, IsoDate, IsoDateTime, Sport } from '../api/models/common';

/** Every date and time in the app is shown in Córdoba's time, whatever the device's zone. */
export const CORDOBA_TIME_ZONE = 'America/Argentina/Cordoba';
const LOCALE = 'es-AR';

const ars = new Intl.NumberFormat(LOCALE, { style: 'currency', currency: 'ARS', maximumFractionDigits: 0 });
const arsCents = new Intl.NumberFormat(LOCALE, { style: 'currency', currency: 'ARS', minimumFractionDigits: 2 });
const time = new Intl.DateTimeFormat(LOCALE, { timeZone: CORDOBA_TIME_ZONE, hour: '2-digit', minute: '2-digit', hourCycle: 'h23' });
const isoDay = new Intl.DateTimeFormat('en-CA', { timeZone: CORDOBA_TIME_ZONE, year: 'numeric', month: '2-digit', day: '2-digit' });

/** "$ 30.000" (cents only when there are any: "$ 7.500,50"). */
export function formatArs(amount: Ars): string {
  return (Number.isInteger(amount) ? ars : arsCents).format(amount);
}

/** "18:00", in Córdoba. */
export function formatTime(instant: IsoDateTime | Date): string {
  return time.format(new Date(instant));
}

/** "18:00 – 19:30". */
export function formatTimeRange(startsAt: IsoDateTime, endsAt: IsoDateTime): string {
  return `${formatTime(startsAt)} – ${formatTime(endsAt)}`;
}

/** "1 h 30 min", "1 h", "45 min". */
export function formatDuration(startsAt: IsoDateTime, endsAt: IsoDateTime): string {
  const minutes = Math.round((new Date(endsAt).getTime() - new Date(startsAt).getTime()) / 60_000);
  const h = Math.floor(minutes / 60);
  const m = minutes % 60;
  if (h === 0) return `${m} min`;
  return m === 0 ? `${h} h` : `${h} h ${m} min`;
}

/** Today's date in Córdoba, "2026-12-09". */
export function todayInCordoba(now: Date = new Date()): IsoDate {
  return isoDay.format(now);
}

/** The local date of an instant, in Córdoba. */
export function cordobaDateOf(instant: IsoDateTime): IsoDate {
  return isoDay.format(new Date(instant));
}

/** Calendar arithmetic on "yyyy-mm-dd" (no time zone involved). */
export function addDays(date: IsoDate, days: number): IsoDate {
  const d = parseIsoDate(date);
  d.setUTCDate(d.getUTCDate() + days);
  return d.toISOString().slice(0, 10);
}

export function isIsoDate(value: string | null | undefined): value is IsoDate {
  if (!value || !/^\d{4}-\d{2}-\d{2}$/.test(value)) return false;
  const parsed = parseIsoDate(value);
  return !Number.isNaN(parsed.getTime()) && parsed.toISOString().slice(0, 10) === value;
}

/** Parts for a day picker: "lun", "9", "dic". */
export function dayParts(date: IsoDate): { weekday: string; day: string; month: string } {
  const d = parseIsoDate(date);
  const opts = { timeZone: 'UTC' } as const;
  return {
    weekday: new Intl.DateTimeFormat(LOCALE, { ...opts, weekday: 'short' }).format(d).replace('.', ''),
    day: String(d.getUTCDate()),
    month: new Intl.DateTimeFormat(LOCALE, { ...opts, month: 'short' }).format(d).replace('.', ''),
  };
}

/** "Hoy", "Mañana" or "miércoles 16 de diciembre". */
export function formatDayLong(date: IsoDate, today: IsoDate = todayInCordoba()): string {
  if (date === today) return 'Hoy';
  if (date === addDays(today, 1)) return 'Mañana';
  return new Intl.DateTimeFormat(LOCALE, { timeZone: 'UTC', weekday: 'long', day: 'numeric', month: 'long' }).format(
    parseIsoDate(date),
  );
}

/** "9:41" for a countdown; never negative. */
export function formatCountdown(milliseconds: number): string {
  const total = Math.max(0, Math.ceil(milliseconds / 1000));
  return `${Math.floor(total / 60)}:${String(total % 60).padStart(2, '0')}`;
}

/** "Pádel", "Fútbol 5"… */
export function sportLabel(sport: Sport, format?: FootballFormat | null): string {
  if (sport === 'padel') return 'Pádel';
  return format ? `Fútbol ${format.slice(1)}` : 'Fútbol';
}

function parseIsoDate(date: IsoDate): Date {
  return new Date(`${date}T00:00:00Z`);
}

/** Players a turn is for: padel 4, football 5/7/11-a-side 10/14/22 (as the API counts them). */
export function playersPerTurn(sport: Sport, format?: FootballFormat | null): number {
  if (sport === 'padel') return 4;
  return format === 'f5' ? 10 : format === 'f7' ? 14 : 22;
}

/** Equal share per player, rounded up to the cent so the court is always covered (as the API does). */
export function shareOf(price: Ars, players: number): Ars {
  return Math.ceil((price / players) * 100) / 100;
}

/** "AP" from "Ana Pérez"; one letter for single names. */
export function initials(name: string): string {
  const parts = name.trim().split(/\s+/).filter(Boolean);
  return ((parts[0]?.[0] ?? '?') + (parts.length > 1 ? parts.at(-1)![0] : '')).toUpperCase();
}

/** "recién", "hace 5 min", "hace 3 h", "ayer 19:30" or "10 dic" (Córdoba time). */
export function formatRelative(iso: IsoDateTime, now: number = Date.now()): string {
  const minutes = Math.floor((now - Date.parse(iso)) / 60_000);
  if (minutes < 1) return 'recién';
  if (minutes < 60) return `hace ${minutes} min`;
  const date = cordobaDateOf(iso);
  const today = cordobaDateOf(new Date(now).toISOString());
  if (date === today) return `hace ${Math.floor(minutes / 60)} h`;
  if (date === addDays(today, -1)) return `ayer ${formatTime(iso)}`;
  const { day, month } = dayParts(date);
  return `${day} ${month}`;
}
