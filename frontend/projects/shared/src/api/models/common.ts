// Types shared by every module. They mirror the .NET API: JSON in camelCase, enums as
// snake_case strings, money as numbers in ARS, times as ISO 8601 strings.

/** A UUID. */
export type Id = string;
/** ISO 8601 date-time. With offset ("2026-12-20T18:00:00-03:00") or UTC ("…Z"). */
export type IsoDateTime = string;
/** "2026-12-20" (local Córdoba date). */
export type IsoDate = string;
/** "18:00:00" (local Córdoba time). */
export type IsoTime = string;
/** Pesos argentinos. */
export type Ars = number;

export type RoleName = 'player' | 'club_admin' | 'coach' | 'platform_admin';

export type Sport = 'padel' | 'football';
export type FootballFormat = 'f5' | 'f7' | 'f11';
export type PadelCategory = 'seventh' | 'sixth' | 'fifth' | 'fourth' | 'third' | 'second';
export type Weekday = 'sunday' | 'monday' | 'tuesday' | 'wednesday' | 'thursday' | 'friday' | 'saturday';
