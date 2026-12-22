import { describe, expect, it } from 'vitest';
import {
  addDays,
  cordobaDateOf,
  dayParts,
  formatArs,
  formatCountdown,
  formatDayLong,
  formatDuration,
  formatRelative,
  formatTime,
  initials,
  isIsoDate,
  shareOf,
  sportLabel,
  todayInCordoba,
} from './format';

describe('format', () => {
  it('formats pesos without cents unless there are any', () => {
    expect(formatArs(30000).replace(/\s/g, ' ')).toBe('$ 30.000');
    expect(formatArs(7500.5).replace(/\s/g, ' ')).toBe('$ 7.500,50');
  });

  it('shows times in Córdoba whatever the offset they come with', () => {
    expect(formatTime('2026-12-20T18:00:00-03:00')).toBe('18:00');
    expect(formatTime('2026-12-20T21:00:00Z')).toBe('18:00');
  });

  it('takes the date in Córdoba', () => {
    expect(todayInCordoba(new Date('2026-12-10T02:30:00Z'))).toBe('2026-12-09');
    expect(cordobaDateOf('2026-12-21T01:00:00Z')).toBe('2026-12-20');
  });

  it('adds days across months and years', () => {
    expect(addDays('2026-12-30', 3)).toBe('2027-01-02');
    expect(isIsoDate('2026-02-28')).toBe(true);
    expect(isIsoDate('2026-02-30')).toBe(false);
    expect(isIsoDate('mañana')).toBe(false);
  });

  it('labels days for the picker and the detail', () => {
    expect(dayParts('2026-12-14')).toEqual({ weekday: 'lun', day: '14', month: 'dic' });
    expect(formatDayLong('2026-12-09', '2026-12-09')).toBe('Hoy');
    expect(formatDayLong('2026-12-10', '2026-12-09')).toBe('Mañana');
    expect(formatDayLong('2026-12-16', '2026-12-09')).toBe('miércoles, 16 de diciembre');
  });

  it('formats durations, countdowns and sports', () => {
    expect(formatDuration('2026-12-20T18:00:00-03:00', '2026-12-20T19:30:00-03:00')).toBe('1 h 30 min');
    expect(formatDuration('2026-12-20T18:00:00-03:00', '2026-12-20T19:00:00-03:00')).toBe('1 h');
    expect(formatCountdown(9 * 60_000 + 41_200)).toBe('9:42');
    expect(formatCountdown(-5)).toBe('0:00');
    expect(sportLabel('football', 'f7')).toBe('Fútbol 7');
    expect(sportLabel('padel')).toBe('Pádel');
  });

  it('splits the court rounding up to the cent and makes initials', () => {
    expect(shareOf(30000, 4)).toBe(7500);
    expect(shareOf(10000, 3)).toBe(3333.34);
    expect(initials('Ana Pérez')).toBe('AP');
    expect(initials('  juan ')).toBe('J');
  });

  it('says how long ago something happened', () => {
    const now = Date.parse('2026-12-09T15:00:00-03:00');
    expect(formatRelative('2026-12-09T14:59:40-03:00', now)).toBe('recién');
    expect(formatRelative('2026-12-09T14:35:00-03:00', now)).toBe('hace 25 min');
    expect(formatRelative('2026-12-09T09:00:00-03:00', now)).toBe('hace 6 h');
    expect(formatRelative('2026-12-08T19:30:00-03:00', now)).toBe('ayer 19:30');
    expect(formatRelative('2026-12-01T10:00:00-03:00', now)).toBe('1 dic');
  });
});
