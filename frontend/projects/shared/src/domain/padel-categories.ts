import type { PadelCategory } from '../api/models/common';

export interface PadelCategoryInfo {
  readonly value: PadelCategory;
  /** "7ª" */
  readonly short: string;
  /** "Séptima" */
  readonly name: string;
  readonly description: string;
  /** 1 (beginner) to 6 (strongest), for level indicators. */
  readonly level: number;
}

/** Argentine padel categories, from beginner to strongest. */
export const PADEL_CATEGORIES: readonly PadelCategoryInfo[] = [
  {
    value: 'seventh',
    short: '7ª',
    name: 'Séptima',
    description: 'Estás empezando: aprendés los golpes básicos y a ubicarte en la cancha.',
    level: 1,
  },
  {
    value: 'sixth',
    short: '6ª',
    name: 'Sexta',
    description: 'Jugás seguido y sostenés peloteos. Empezás a usar las paredes.',
    level: 2,
  },
  {
    value: 'fifth',
    short: '5ª',
    name: 'Quinta',
    description: 'Intermedio: buena regularidad, volea firme y bandeja en desarrollo.',
    level: 3,
  },
  {
    value: 'fourth',
    short: '4ª',
    name: 'Cuarta',
    description: 'Intermedio avanzado: dominás la bandeja, salís bien de la pared y armás los puntos.',
    level: 4,
  },
  {
    value: 'third',
    short: '3ª',
    name: 'Tercera',
    description: 'Avanzado: juego táctico, víbora y remates con intención. Jugás torneos.',
    level: 5,
  },
  {
    value: 'second',
    short: '2ª',
    name: 'Segunda',
    description: 'Muy competitivo: torneos de nivel alto y muy pocos errores no forzados.',
    level: 6,
  },
];

export function padelCategoryInfo(value: PadelCategory | null | undefined): PadelCategoryInfo | null {
  return PADEL_CATEGORIES.find((c) => c.value === value) ?? null;
}

/** Mercado Pago alias (6–20 letters, digits, dots, dashes) or a 22-digit CBU/CVU, as the API checks it. */
export function isValidPaymentAlias(alias: string): boolean {
  return /^[a-zA-Z0-9.-]{6,20}$/.test(alias) || /^\d{22}$/.test(alias);
}
