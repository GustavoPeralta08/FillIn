import type { CourtSearchQuery, IsoDate, Sport } from '@fillin/shared';
import { addDays, isIsoDate, todayInCordoba } from '@fillin/shared';

/** Time-of-day presets. `to` 00:00 means until midnight. */
export const TIME_WINDOWS = [
  { value: 'todo', label: 'Cualquier hora', hint: null, from: undefined, to: undefined },
  { value: 'manana', label: 'Mañana', hint: '7 a 12', from: '07:00', to: '12:00' },
  { value: 'tarde', label: 'Tarde', hint: '12 a 18', from: '12:00', to: '18:00' },
  { value: 'noche', label: 'Noche', hint: '18 a 24', from: '18:00', to: '00:00' },
] as const;

export type TimeWindow = (typeof TIME_WINDOWS)[number]['value'];

/** How many days ahead the day picker offers. */
export const SEARCH_DAYS = 14;

/** Filters as they live in the URL (?deporte=padel&dia=2026-12-10&franja=noche&club=…), already validated. */
export interface SearchFilters {
  readonly sport: Sport;
  readonly date: IsoDate;
  readonly window: TimeWindow;
  readonly clubId: string | null;
}

export interface SearchParams {
  readonly deporte?: string;
  readonly dia?: string;
  readonly franja?: string;
  readonly club?: string;
}

export function readFilters(params: SearchParams, today: IsoDate = todayInCordoba()): SearchFilters {
  const date =
    isIsoDate(params.dia) && params.dia >= today && params.dia <= addDays(today, SEARCH_DAYS - 1) ? params.dia : today;
  return {
    sport: params.deporte === 'futbol' ? 'football' : 'padel',
    date,
    window: TIME_WINDOWS.some((w) => w.value === params.franja) ? (params.franja as TimeWindow) : 'todo',
    clubId: params.club && /^[0-9a-f-]{36}$/i.test(params.club) ? params.club : null,
  };
}

/** Back to URL params; defaults are left out so links stay short. */
export function toParams(filters: SearchFilters, today: IsoDate = todayInCordoba()): Record<string, string | null> {
  return {
    deporte: filters.sport === 'football' ? 'futbol' : null,
    dia: filters.date === today ? null : filters.date,
    franja: filters.window === 'todo' ? null : filters.window,
    club: filters.clubId,
  };
}

export function toQuery(filters: SearchFilters): CourtSearchQuery {
  const window = TIME_WINDOWS.find((w) => w.value === filters.window)!;
  return {
    sport: filters.sport,
    date: filters.date,
    from: window.from,
    to: window.to,
    clubId: filters.clubId ?? undefined,
  };
}
