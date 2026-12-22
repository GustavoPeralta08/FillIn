import type { Ars, FootballFormat, Id, IsoDate, IsoDateTime, PadelCategory, Sport } from './common';

export type BookingStatus = 'held' | 'confirmed' | 'cancelled';
export type BookingSource = 'app' | 'manual';
export type PaymentMode = 'full' | 'split' | 'alias' | 'offline';
export type ParticipantPaymentStatus = 'pending' | 'claims_paid' | 'paid';

export interface AvailabilitySlot {
  readonly startsAt: IsoDateTime;
  readonly endsAt: IsoDateTime;
  readonly price: Ars;
  readonly available: boolean;
}

export interface AvailabilityResponse {
  readonly courtId: Id;
  readonly date: IsoDate;
  readonly slots: readonly AvailabilitySlot[];
}

/** `startsAt` must be the start of one of the court's turns (from availability). */
export interface CreateBookingRequest {
  readonly courtId: Id;
  readonly startsAt: IsoDateTime;
  /** Regular bookings: full or alias (split is for open matches). */
  readonly paymentMode: Exclude<PaymentMode, 'offline' | 'split'>;
}

/** For the club: any period, confirmed right away, paid at the club. */
export interface ManualBookingRequest {
  readonly courtId: Id;
  readonly startsAt: IsoDateTime;
  readonly endsAt: IsoDateTime;
  readonly customerName: string;
  readonly price: Ars;
  /** Already collected at the club. */
  readonly paidAtClub?: boolean;
}

export interface BookingResponse {
  readonly id: Id;
  readonly courtId: Id;
  readonly startsAt: IsoDateTime;
  readonly endsAt: IsoDateTime;
  readonly status: BookingStatus;
  readonly source: BookingSource;
  readonly paymentMode: PaymentMode;
  readonly price: Ars;
  /** Pay before this or the turn is released. */
  readonly holdExpiresAt: IsoDateTime | null;
  readonly customerName: string | null;
  /** Open match: its screen is /partidos/{id}. */
  readonly isOpenMatch: boolean;
}

export interface ParticipantResponse {
  readonly userId: Id;
  readonly isOrganizer: boolean;
  readonly amount: Ars;
  readonly paymentStatus: ParticipantPaymentStatus;
}

// ---- Court search (public)

/** All optional. `from`/`to` are local "HH:mm"; `to` "00:00" means until midnight. */
export interface CourtSearchQuery {
  readonly sport?: Sport;
  readonly date?: IsoDate;
  readonly from?: string;
  readonly to?: string;
  readonly clubId?: Id;
}

export interface SearchCourt {
  readonly id: Id;
  readonly name: string;
  readonly sport: Sport;
  readonly format: FootballFormat | null;
  readonly indoor: boolean;
  /** Photo URLs, cover first (through the `fiMedia` pipe). Empty when the club hasn't uploaded any. */
  readonly images: readonly string[];
}

export interface SearchClub {
  readonly id: Id;
  readonly name: string;
  readonly area: string;
  readonly address: string;
}

/** A court with its free turns in the searched window (only available ones, by start time). */
export interface CourtSearchResult {
  readonly court: SearchCourt;
  readonly club: SearchClub;
  readonly slots: readonly AvailabilitySlot[];
}

export interface CourtSearchResponse {
  readonly date: IsoDate;
  readonly results: readonly CourtSearchResult[];
}

/** One of the player's bookings (organizer or participant), with court and club. */
export interface BookingDetailResponse {
  readonly booking: BookingResponse;
  readonly court: SearchCourt;
  readonly club: SearchClub;
}

// ---- Payment plan (regular bookings)

/** The organizer picks how the court is paid; `players` is how many split it (split and alias). */
export interface SetPaymentPlanRequest {
  readonly paymentMode: Exclude<PaymentMode, 'offline'>;
  readonly players?: number | null;
}

/** court: the whole court · share: my part · remainder: what's missing after the split deadline. */
export type ChargeKind = 'court' | 'share' | 'remainder';

export interface PayableCharge {
  readonly kind: ChargeKind;
  readonly amount: Ars;
  readonly payBefore: IsoDateTime;
}

export interface PaymentPlayer {
  readonly userId: Id;
  readonly name: string;
  /** Profile photo (through `fiMedia`); null: initials. */
  readonly avatarUrl: string | null;
  readonly isOrganizer: boolean;
  readonly isMe: boolean;
  readonly amount: Ars;
  readonly paymentStatus: ParticipantPaymentStatus;
}

/** The payment screen, from the point of view of the signed-in user. */
export interface BookingPaymentResponse {
  readonly booking: BookingResponse;
  readonly court: SearchCourt;
  readonly club: SearchClub;
  readonly players: number;
  readonly minPlayers: number;
  readonly maxPlayers: number;
  readonly sharePerPerson: Ars;
  readonly isOrganizer: boolean;
  readonly canChangePlan: boolean;
  /** Organizer first, then in join order. */
  readonly participants: readonly PaymentPlayer[];
  readonly placesLeft: number;
  /** Alias mode: where the others transfer (the organizer's alias). */
  readonly payeeAlias: string | null;
  /** Organizer only, split and alias: code of the link to share (/unirse/{code}). */
  readonly inviteCode: string | null;
  /** Split: others pay through the app until then; afterwards the organizer pays the rest. */
  readonly splitDeadline: IsoDateTime | null;
  /** Split: what the court still needs. */
  readonly remainder: Ars | null;
  /** What I can pay now through Mercado Pago. */
  readonly myCharge: PayableCharge | null;
  /** Why I can't pay now (ready to show). */
  readonly myChargeBlockedReason: string | null;
}

/** Preview of an invite link, before joining. */
export interface BookingInviteResponse {
  readonly bookingId: Id;
  readonly court: SearchCourt;
  readonly club: SearchClub;
  readonly startsAt: IsoDateTime;
  readonly endsAt: IsoDateTime;
  readonly paymentMode: PaymentMode;
  readonly players: number;
  readonly sharePerPerson: Ars;
  readonly placesLeft: number;
  readonly organizerName: string;
  readonly alreadyIn: boolean;
  readonly joinable: boolean;
}

/** One line of the player's history (GET /api/bookings/mine). */
export interface MyBookingItem {
  readonly id: Id;
  readonly court: SearchCourt;
  readonly club: SearchClub;
  readonly startsAt: IsoDateTime;
  readonly endsAt: IsoDateTime;
  readonly status: BookingStatus;
  readonly paymentMode: PaymentMode;
  readonly isOpenMatch: boolean;
  readonly isOrganizer: boolean;
  readonly category: PadelCategory | null;
  readonly price: Ars;
  readonly players: number;
  /** What I pay (organizer: what they cover; 0 when paid at the club). */
  readonly myAmount: Ars;
  readonly myPaymentStatus: ParticipantPaymentStatus;
  /** Held bookings: pay before this or the turn is released. */
  readonly holdExpiresAt: IsoDateTime | null;
}

export type BookingsWhen = 'upcoming' | 'past';

/** Where the court's money stands, for the club. */
export type CourtPayment = 'paid' | 'partial' | 'pending' | 'at_club';

/** A turn of the court's schedule placed on a day (local times). */
export interface AgendaTurn {
  readonly startsAt: IsoDateTime;
  readonly endsAt: IsoDateTime;
  readonly price: Ars;
}

export interface AgendaBooking {
  readonly id: Id;
  readonly startsAt: IsoDateTime;
  readonly endsAt: IsoDateTime;
  readonly status: BookingStatus;
  readonly source: BookingSource;
  readonly paymentMode: PaymentMode;
  readonly isOpenMatch: boolean;
  readonly price: Ars;
  readonly paidAmount: Ars;
  readonly payment: CourtPayment;
  /** The customer the club typed, or the organizer's name. */
  readonly who: string;
  readonly players: number;
  readonly totalSlots: number;
  readonly holdExpiresAt: IsoDateTime | null;
}

export interface AgendaBlock {
  readonly id: Id;
  readonly startsAt: IsoDateTime;
  readonly endsAt: IsoDateTime;
  readonly reason: 'maintenance' | 'event' | 'manual_booking';
}

export interface AgendaCourt {
  readonly id: Id;
  readonly name: string;
  readonly sport: Sport;
  readonly format: FootballFormat | null;
  readonly indoor: boolean;
  readonly turns: readonly AgendaTurn[];
  readonly bookings: readonly AgendaBooking[];
  readonly blocks: readonly AgendaBlock[];
}

export interface ClubAgendaResponse {
  readonly from: IsoDate;
  /** Last day shown (inclusive). */
  readonly to: IsoDate;
  readonly courts: readonly AgendaCourt[];
}
