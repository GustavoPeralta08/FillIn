import type { AgendaBooking, AgendaCourt } from '@fillin/shared';
import { buildColumn, localInstant, mondayOf, summarize, visibleRange, withLanes } from './agenda-model';

const DATE = '2026-12-14';
const at = (time: string, date = DATE) => `${date}T${time}:00-03:00`;
const turn = (from: string, to: string, price = 30000) => ({
  startsAt: at(from),
  endsAt: to === '00:00' ? at('00:00', '2026-12-15') : at(to),
  price,
});
const booking = (id: string, from: string, to: string, extra: Partial<AgendaBooking> = {}): AgendaBooking => ({
  id,
  startsAt: at(from),
  endsAt: at(to),
  status: 'confirmed',
  source: 'app',
  paymentMode: 'full',
  isOpenMatch: false,
  price: 30000,
  paidAmount: 0,
  payment: 'pending',
  who: 'Lucía',
  players: 1,
  totalSlots: 4,
  holdExpiresAt: null,
  ...extra,
});

const court: AgendaCourt = {
  id: 'k1',
  name: 'Cancha 1',
  sport: 'padel',
  format: null,
  indoor: true,
  turns: [turn('18:00', '19:30'), turn('19:30', '21:00'), turn('21:00', '22:30'), turn('22:30', '00:00', 35000)],
  bookings: [
    booking('pending', '19:30', '21:00'),
    booking('paid', '21:00', '22:30', { payment: 'paid', paidAmount: 30000 }),
    booking('manual', '10:00', '11:00', { source: 'manual', paymentMode: 'offline', payment: 'at_club', price: 20000 }),
  ],
  blocks: [{ id: 'x', startsAt: at('22:00'), endsAt: at('00:00', '2026-12-15'), reason: 'event' }],
};

describe('agenda model', () => {
  const now = Date.parse(at('19:00'));
  const column = buildColumn(court, DATE, now);

  it('shows bookings, blocks and only the turns nothing occupies', () => {
    expect(column.cells.map((c) => [c.kind, c.start, c.end])).toEqual([
      ['booked', 600, 660],
      ['free', 1080, 1170],
      ['booked', 1170, 1260],
      ['paid', 1260, 1350],
      ['blocked', 1320, 1440],
    ]);
    expect(column.cells.find((c) => c.kind === 'free')?.price).toBe(30000);
  });

  it('marks what is over as past', () => {
    expect(column.cells.filter((c) => c.past).map((c) => c.key)).toEqual(['k1|2026-12-14|b-manual']);
  });

  it('puts overlapping items side by side', () => {
    const paid = column.cells.find((c) => c.kind === 'paid')!;
    const blocked = column.cells.find((c) => c.kind === 'blocked')!;
    expect([paid.lane, paid.lanes, blocked.lane, blocked.lanes]).toEqual([0, 2, 1, 2]);
    expect(column.cells.find((c) => c.kind === 'free')!.lanes).toBe(1);
    expect(withLanes([{ start: 0, end: 60 }, { start: 60, end: 120 }]).map((c) => c.lanes)).toEqual([1, 1]);
  });

  it('shows whole hours from the first to the last turn or booking', () => {
    expect(visibleRange([column])).toEqual({ start: 600, end: 1440 });
    expect(visibleRange([])).toEqual({ start: 480, end: 1380 });
  });

  it('sums occupancy and money', () => {
    const summary = summarize([column]);
    expect(summary).toEqual({
      free: 1,
      booked: 2,
      paid: 1,
      blocked: 1,
      occupancy: 3 / 4,
      collected: 30000,
      toCollect: 50000,
    });
  });

  it('leaves a day without turns or bookings empty', () => {
    const next = buildColumn(court, '2026-12-15', now);
    expect(next.cells).toEqual([]);
    expect(next.hours).toBeNull();
  });

  it('does date helpers in Córdoba time', () => {
    expect(mondayOf('2026-12-14')).toBe('2026-12-14');
    expect(mondayOf('2026-12-20')).toBe('2026-12-14');
    expect(localInstant('2026-12-14', 18 * 60 + 30)).toBe('2026-12-14T18:30:00-03:00');
    expect(localInstant('2026-12-14', 1440)).toBe('2026-12-15T00:00:00-03:00');
  });
});
