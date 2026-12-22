import { readMatchFilters, toMatchParams, toMatchQuery } from './match-filters';

describe('match filters', () => {
  const today = '2026-12-09';

  it('reads valid params and falls back to defaults', () => {
    expect(readMatchFilters({ dia: '2026-12-11', franja: 'noche', categoria: 'quinta' }, today)).toEqual({
      date: '2026-12-11',
      window: 'noche',
      category: 'fifth',
    });
    expect(readMatchFilters({ dia: '2026-12-30', franja: 'madrugada', categoria: 'fifth' }, today)).toEqual({
      date: null,
      window: 'todo',
      category: null,
    });
    expect(readMatchFilters({ dia: '2026-12-08' }, today).date).toBeNull();
  });

  it('writes short URLs and API queries', () => {
    const filters = { date: null, window: 'tarde', category: 'second' } as const;
    expect(toMatchParams(filters)).toEqual({ dia: null, franja: 'tarde', categoria: 'segunda' });
    expect(toMatchQuery(filters)).toEqual({ date: undefined, from: '12:00', to: '18:00', category: 'second' });
    expect(toMatchParams({ date: '2026-12-10', window: 'todo', category: null })).toEqual({
      dia: '2026-12-10',
      franja: null,
      categoria: null,
    });
  });
});
