import { describe, expect, it } from 'vitest';
import { readFilters, toParams, toQuery } from './search-filters';

const today = '2026-12-09';

describe('search filters', () => {
  it('default to padel, today, any time, every club', () => {
    expect(readFilters({}, today)).toEqual({ sport: 'padel', date: today, window: 'todo', clubId: null });
  });

  it('read valid params and ignore the rest', () => {
    const club = '0193f5a2-7c1e-7a10-8b2a-1234567890ab';
    expect(readFilters({ deporte: 'futbol', dia: '2026-12-12', franja: 'noche', club }, today)).toEqual({
      sport: 'football',
      date: '2026-12-12',
      window: 'noche',
      clubId: club,
    });
    expect(readFilters({ dia: '2026-12-01', franja: 'madrugada', club: 'x' }, today)).toEqual(readFilters({}, today));
    expect(readFilters({ dia: '2027-01-30' }, today).date).toBe(today); // beyond the picker
  });

  it('round-trip through the URL leaving defaults out', () => {
    const filters = readFilters({ dia: '2026-12-10', franja: 'tarde' }, today);
    expect(toParams(filters, today)).toEqual({ deporte: null, dia: '2026-12-10', franja: 'tarde', club: null });
    expect(readFilters({ dia: '2026-12-10', franja: 'tarde' }, today)).toEqual(filters);
  });

  it('turn the time window into the API query', () => {
    expect(toQuery(readFilters({ franja: 'noche' }, today))).toEqual({
      sport: 'padel',
      date: today,
      from: '18:00',
      to: '00:00',
      clubId: undefined,
    });
  });
});
