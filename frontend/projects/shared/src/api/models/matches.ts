import type { Ars, FootballFormat, Id, IsoDate, IsoDateTime, PadelCategory, Sport } from './common';

export type MatchPaymentMode = 'split' | 'alias';
export type MatchStatus = 'looking_for_players' | 'confirmed';

export interface CreateMatchRequest {
  readonly courtId: Id;
  /** Start of one of the court's turns. */
  readonly startsAt: IsoDateTime;
  /** Organizer included. Default: the court's capacity. */
  readonly totalSlots?: number | null;
  /** Players still needed. */
  readonly freeSlots: number;
  /** Padel only; null = any level. */
  readonly category?: PadelCategory | null;
  readonly paymentMode: MatchPaymentMode;
}

export interface MatchResponse {
  readonly id: Id;
  readonly courtId: Id;
  readonly startsAt: IsoDateTime;
  readonly endsAt: IsoDateTime;
  readonly status: MatchStatus;
  readonly category: PadelCategory | null;
  readonly totalSlots: number;
  readonly freeSlots: number;
  readonly costPerPerson: Ars;
  readonly fillDeadline: IsoDateTime;
}

export interface MatchSearchQuery {
  readonly sport?: Sport;
  readonly date?: IsoDate;
  /** "18:00" */
  readonly from?: string;
  readonly to?: string;
  readonly category?: PadelCategory;
}

export interface MatchSearchResult {
  readonly id: Id;
  readonly club: { readonly id: Id; readonly name: string; readonly area: string };
  readonly court: {
    readonly id: Id;
    readonly name: string;
    readonly sport: Sport;
    readonly format: FootballFormat | null;
    readonly indoor: boolean;
    /** Photo URLs, cover first (through the `fiMedia` pipe). */
    readonly images: readonly string[];
  };
  readonly startsAt: IsoDateTime;
  readonly endsAt: IsoDateTime;
  readonly category: PadelCategory | null;
  readonly freeSlots: number;
  readonly totalSlots: number;
  readonly costPerPerson: Ars;
  readonly paymentMode: MatchPaymentMode;
}

export type MatchPlayerPaymentStatus = 'pending' | 'claims_paid' | 'paid';

/** Can the signed-in user (or a visitor) take a slot? */
export type MatchJoinState = 'can_join' | 'joined' | 'organizer' | 'full' | 'closed' | 'category_required';

export interface MatchPlayer {
  /** Short name ("Juan G."). */
  readonly name: string;
  /** Profile photo (through `fiMedia`); null: initials. */
  readonly avatarUrl: string | null;
  readonly isOrganizer: boolean;
  readonly isMe: boolean;
  /** Only for players in the match. */
  readonly paymentStatus: MatchPlayerPaymentStatus | null;
}

export interface MatchDetailResponse {
  readonly id: Id;
  readonly club: { readonly id: Id; readonly name: string; readonly area: string; readonly address: string };
  readonly court: MatchSearchResult['court'];
  readonly startsAt: IsoDateTime;
  readonly endsAt: IsoDateTime;
  readonly status: MatchStatus;
  readonly category: PadelCategory | null;
  readonly totalSlots: number;
  readonly freeSlots: number;
  readonly price: Ars;
  readonly costPerPerson: Ars;
  readonly paymentMode: MatchPaymentMode;
  /** Must fill before this or it's released. */
  readonly fillDeadline: IsoDateTime;
  readonly organizerName: string;
  /** Players the organizer brings, themself included. */
  readonly organizerBrings: number;
  /** Organizer first, then who joined through the app. */
  readonly players: readonly MatchPlayer[];
  readonly joinState: MatchJoinState;
  /** My slot, once in. */
  readonly me: { readonly amount: Ars; readonly paymentStatus: MatchPlayerPaymentStatus } | null;
  /** Alias mode, once in: where to transfer my share. */
  readonly payeeAlias: string | null;
}
