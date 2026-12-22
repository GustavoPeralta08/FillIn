import { describe, expect, it } from 'vitest';
import { formatPhone, normalizeIdentifier, toE164 } from './phone';

describe('phone', () => {
  it.each([
    ['351 123 4567', '+5493511234567'],
    ['0351 123-4567', '+5493511234567'],
    ['+54 9 351 123 4567', '+5493511234567'],
    ['54 9 351 1234567', '+5493511234567'],
    ['11 2345 6789', '+5491123456789'],
    ['+1 415 555 2671', '+14155552671'],
  ])('normalizes %s', (input, expected) => expect(toE164(input)).toBe(expected));

  it.each(['351 123', '', 'abc', '+0123'])('rejects %s', (input) => expect(toE164(input)).toBeNull());

  it('formats Córdoba numbers', () => expect(formatPhone('+5493511234567')).toBe('+54 9 351 123-4567'));

  it('keeps emails and normalizes phones in the login identifier', () => {
    expect(normalizeIdentifier('  ana@mail.com ')).toBe('ana@mail.com');
    expect(normalizeIdentifier('351 123 4567')).toBe('+5493511234567');
  });
});
