import { describe, expect, it } from 'vitest';
import { PADEL_CATEGORIES, isValidPaymentAlias, padelCategoryInfo } from './padel-categories';

describe('padel categories', () => {
  it('go from seventh (beginner) to second', () => {
    expect(PADEL_CATEGORIES.map((c) => c.value)).toEqual(['seventh', 'sixth', 'fifth', 'fourth', 'third', 'second']);
    expect(padelCategoryInfo('fifth')?.short).toBe('5ª');
    expect(padelCategoryInfo(null)).toBeNull();
  });

  it.each(['ana.perez.mp', 'cancha-123', '0000003100010000000001'])('accepts the payment alias %s', (alias) =>
    expect(isValidPaymentAlias(alias)).toBe(true),
  );

  it.each(['ana', 'ana perez mp', 'alias_con_guion_bajo', 'a'.repeat(21), '123456789012345678901'])(
    'rejects the payment alias %s',
    (alias) => expect(isValidPaymentAlias(alias)).toBe(false),
  );
});
