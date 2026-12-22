import type { Ars, FootballFormat, Id, IsoDateTime, IsoTime, Sport, Weekday } from './common';

/** pending: waiting for FillIn's review; verified: visible to players; rejected: has to fix something (see the reason). */
export type ClubStatus = 'pending' | 'verified' | 'rejected';
export type BlockReason = 'maintenance' | 'event' | 'manual_booking';

export interface ClubRequest {
  readonly name: string;
  readonly address: string;
  readonly area: string;
  readonly depositPercentage: number;
  readonly cancellationNoticeHours: number;
}

export interface ClubResponse {
  readonly id: Id;
  readonly name: string;
  readonly address: string;
  readonly area: string;
  readonly status: ClubStatus;
  readonly mpAccountConnected: boolean;
  readonly depositPercentage: number;
  readonly cancellationNoticeHours: number;
  /** True: a booking needs the online deposit to be confirmed; false: settled at the club. */
  readonly requiresOnlinePayment: boolean;
  readonly hasCalendarFeed: boolean;
  readonly createdAt: IsoDateTime;
  /** Only while rejected: what FillIn asked to fix. */
  readonly rejectionReason?: string | null;
  readonly reviewedAt?: IsoDateTime | null;
}

export interface ClubStatusRequest {
  readonly status: ClubStatus;
  /** Required to reject. */
  readonly reason?: string;
}

/** A club in the FillIn admin review list. */
export interface AdminClubResponse {
  readonly club: ClubResponse;
  readonly ownerName: string;
  readonly ownerEmail: string | null;
  readonly ownerPhone: string | null;
  readonly courtCount: number;
}

export interface CourtRequest {
  readonly name: string;
  readonly sport: Sport;
  /** Football only. */
  readonly format: FootballFormat | null;
  readonly indoor: boolean;
}

export interface CourtResponse {
  readonly id: Id;
  readonly clubId: Id;
  readonly name: string;
  readonly sport: Sport;
  readonly format: FootballFormat | null;
  readonly indoor: boolean;
  /** Photos, cover first. */
  readonly images: readonly CourtImageResponse[];
}

/** A court photo. `url` may be relative to the API ("/media/…"): show it through the `fiMedia` pipe. */
export interface CourtImageResponse {
  readonly id: Id;
  readonly url: string;
}

/** Local Córdoba times. endTime "00:00:00" means until midnight. */
export interface PriceSlotRequest {
  readonly weekday: Weekday;
  readonly startTime: IsoTime;
  readonly endTime: IsoTime;
  readonly price: Ars;
}

/** The whole week; replaces the previous schedule. An empty list closes the court. */
export interface WeeklyScheduleRequest {
  readonly slots: readonly PriceSlotRequest[];
}

export interface PriceSlotResponse extends PriceSlotRequest {
  readonly id: Id;
}

export interface WeeklyScheduleResponse {
  readonly courtId: Id;
  readonly slots: readonly PriceSlotResponse[];
}

/** Send times with their offset; responses are UTC. */
export interface BlockRequest {
  readonly startsAt: IsoDateTime;
  readonly endsAt: IsoDateTime;
  readonly reason: BlockReason;
}

export interface BlockResponse {
  readonly id: Id;
  readonly courtId: Id;
  readonly startsAt: IsoDateTime;
  readonly endsAt: IsoDateTime;
  readonly reason: BlockReason;
}

/** Shown only once; generating a new link revokes the previous one. */
export interface CalendarFeedResponse {
  readonly url: string;
}

/** Public directory entry: a bookable club and the sports of its courts. */
export interface ClubDirectoryEntry {
  readonly id: Id;
  readonly name: string;
  readonly area: string;
  readonly sports: readonly Sport[];
}
