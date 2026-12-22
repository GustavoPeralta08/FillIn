import type { IsoDate, MatchSearchQuery, PadelCategory } from '@fillin/shared';
import { PADEL_CATEGORIES, addDays, isIsoDate, todayInCordoba } from '@fillin/shared';
import { TIME_WINDOWS, type TimeWindow } from '../clubs/search-filters';

/** Days offered one by one; with no day chosen the API searches the next 7. */
export const MATCH_DAYS = 7;

/** Filters as they live in the URL (?dia=2026-12-10&franja=noche&categoria=quinta), already validated. */
export interface MatchFilters {
  /** null: the next days. */
  readonly date: IsoDate | null;
  readonly window: TimeWindow;
  /** null: every category. */
  readonly category: PadelCategory | null;
}

export interface MatchParams {
  readonly dia?: string;
  readonly franja?: string;
  readonly categoria?: string;
}

/** Spanish slugs in the URL: ?categoria=quinta. */
const CATEGORY_SLUGS = PADEL_CATEGORIES.map((c) => ({ value: c.value, slug: c.name.normalize('NFD').replace(/\p{Diacritic}/gu, '').toLowerCase() }));

export function readMatchFilters(params: MatchParams, today: IsoDate = todayInCordoba()): MatchFilters {
  const date = isIsoDate(params.dia) && params.dia >= today && params.dia <= addDays(today, MATCH_DAYS - 1) ? params.dia : null;
  return {
    date,
    window: TIME_WINDOWS.some((w) => w.value === params.franja) ? (params.franja as TimeWindow) : 'todo',
    category: CATEGORY_SLUGS.find((c) => c.slug === params.categoria)?.value ?? null,
  };
}

/** Back to URL params; defaults are left out. */
export function toMatchParams(filters: MatchFilters): Record<string, string | null> {
  return {
    dia: filters.date,
    franja: filters.window === 'todo' ? null : filters.window,
    categoria: CATEGORY_SLUGS.find((c) => c.value === filters.category)?.slug ?? null,
  };
}

export function toMatchQuery(filters: MatchFilters): MatchSearchQuery {
  const window = TIME_WINDOWS.find((w) => w.value === filters.window)!;
  return {
    date: filters.date ?? undefined,
    from: window.from,
    to: window.to,
    category: filters.category ?? undefined,
  };
}
