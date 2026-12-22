/**
 * Argentine mobile numbers. The user types the area code without the 0 and the number without
 * the 15 (e.g. "351 123 4567"); we send E.164 with the mobile 9: "+5493511234567".
 * A number typed with "+" is sent as is (other countries).
 */
export const ARGENTINA_MOBILE_PREFIX = '+54 9';

export function toE164(input: string): string | null {
  const trimmed = input.trim();
  if (trimmed.startsWith('+')) {
    const compact = '+' + trimmed.slice(1).replace(/\D/g, '');
    return /^\+[1-9]\d{7,14}$/.test(compact) ? compact : null;
  }

  let digits = trimmed.replace(/\D/g, '');
  if (digits.startsWith('549')) digits = digits.slice(3);
  else if (digits.startsWith('54')) digits = digits.slice(2);
  if (digits.startsWith('0')) digits = digits.slice(1);
  return digits.length === 10 ? `+549${digits}` : null;
}

/** "+5493511234567" → "+54 9 351 123-4567" (best effort, for display). */
export function formatPhone(e164: string): string {
  const match = /^\+549(\d{3})(\d{3})(\d{4})$/.exec(e164);
  return match ? `+54 9 ${match[1]} ${match[2]}-${match[3]}` : e164;
}

/** For the login field, which takes an email or a phone. */
export function normalizeIdentifier(input: string): string {
  const trimmed = input.trim();
  return trimmed.includes('@') ? trimmed : (toE164(trimmed) ?? trimmed);
}
