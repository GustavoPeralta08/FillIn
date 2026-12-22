import { describe, expect, it } from 'vitest';
import {
  clock,
  copyDay,
  endMinutes,
  findProblems,
  fromResponse,
  generateTurns,
  parseClock,
  replaceDays,
  sameSchedule,
  toRequest,
  type DraftTurn,
} from './schedule-model';

const turn = (key: string, weekday: DraftTurn['weekday'], start: string, end: string, price = 1000): DraftTurn => ({
  key,
  weekday,
  start: parseClock(start)!,
  end: parseClock(end, true)!,
  price,
});

describe('schedule model', () => {
  it('reads midnight as the end of the day and writes it back as 00:00', () => {
    expect(endMinutes('00:00:00')).toBe(1440);
    expect(clock(1440)).toBe('00:00');
    const [t] = fromResponse([{ id: 'x', weekday: 'friday', startTime: '22:30:00', endTime: '00:00:00', price: 5000 }]);
    expect(t.end).toBe(1440);
    expect(toRequest([t])[0]).toEqual({ weekday: 'friday', startTime: '22:30:00', endTime: '00:00:00', price: 5000 });
  });

  it('parses the clock of time inputs', () => {
    expect(parseClock('18:30')).toBe(1110);
    expect(parseClock('00:00')).toBe(0);
    expect(parseClock('00:00', true)).toBe(1440);
    expect(parseClock('25:00')).toBeNull();
    expect(parseClock('')).toBeNull();
  });

  it('generates consecutive turns and a peak price from a time on', () => {
    const turns = generateTurns({ from: 8 * 60, to: 23 * 60, duration: 90, price: 24000, peakFrom: 18 * 60, peakPrice: 32000 });
    expect(turns).toHaveLength(10);
    expect(turns.map((t) => clock(t.start))).toEqual(['08:00', '09:30', '11:00', '12:30', '14:00', '15:30', '17:00', '18:30', '20:00', '21:30']);
    expect(turns.at(-1)).toEqual({ start: 21 * 60 + 30, end: 23 * 60, price: 32000 });
    expect(turns[6].price).toBe(24000); // 17:00 starts before the peak
    // A remainder shorter than a turn is left out.
    expect(generateTurns({ from: 600, to: 700, duration: 60, price: 1 })).toHaveLength(1);
  });

  it('replaces whole days and copies a day onto others', () => {
    const base = [turn('a', 'monday', '18:00', '19:30'), turn('b', 'tuesday', '10:00', '11:00')];
    const replaced = replaceDays(base, ['monday', 'wednesday'], [{ start: 600, end: 660, price: 5 }]);
    expect(replaced.map((t) => `${t.weekday} ${clock(t.start)}`)).toEqual(['monday 10:00', 'tuesday 10:00', 'wednesday 10:00']);

    const copied = copyDay(base, 'monday', ['tuesday', 'monday', 'sunday']);
    expect(copied.map((t) => `${t.weekday} ${clock(t.start)}`)).toEqual(['monday 18:00', 'tuesday 18:00', 'sunday 18:00']);
  });

  it('flags overlapping turns on the same day only, and backwards turns', () => {
    const problems = findProblems([
      turn('a', 'monday', '18:00', '19:30'),
      turn('b', 'monday', '19:00', '20:00'),
      turn('c', 'tuesday', '19:00', '20:00'),
      turn('d', 'monday', '21:00', '20:00'),
      turn('e', 'friday', '22:30', '00:00'),
    ]);
    expect([...problems].sort()).toEqual(['a', 'b', 'd']);
  });

  it('compares schedules without looking at the local keys', () => {
    expect(sameSchedule([turn('a', 'monday', '18:00', '19:00')], [turn('z', 'monday', '18:00', '19:00')])).toBe(true);
    expect(sameSchedule([turn('a', 'monday', '18:00', '19:00')], [turn('a', 'monday', '18:00', '19:00', 2)])).toBe(false);
  });
});
