import { Injectable } from '@angular/core';
import { ApiBase } from './api-base';
import type { Id, IsoDate } from './models/common';
import type {
  AgendaBooking,
  AvailabilityResponse,
  BookingDetailResponse,
  BookingInviteResponse,
  BookingPaymentResponse,
  BookingsWhen,
  MyBookingItem,
  BookingResponse,
  ClubAgendaResponse,
  CourtSearchQuery,
  CourtSearchResponse,
  CreateBookingRequest,
  ManualBookingRequest,
  ParticipantResponse,
  SetPaymentPlanRequest,
} from './models/bookings';

/** /api/bookings and court availability. */
@Injectable({ providedIn: 'root' })
export class BookingsApi extends ApiBase {
  /** Public. `date` is a local Córdoba date. */
  availability(courtId: Id, date: IsoDate) {
    return this.http.get<AvailabilityResponse>(this.url(`/api/courts/${courtId}/availability`), {
      params: this.params({ date }),
    });
  }

  /** Public. Free turns of every bookable court that matches the filters. */
  search(query: CourtSearchQuery) {
    return this.http.get<CourtSearchResponse>(this.url('/api/courts/search'), { params: this.params({ ...query }) });
  }

  /** One of my bookings (organizer or participant); 404 otherwise. */
  get(bookingId: Id) {
    return this.http.get<BookingDetailResponse>(this.url(`/api/bookings/${bookingId}`));
  }

  /** The player's history: upcoming (soonest first) or past (latest first). */
  mine(when: BookingsWhen = 'upcoming') {
    return this.http.get<MyBookingItem[]>(this.url('/api/bookings/mine'), { params: { when } });
  }

  /** Payment screen: plan, players and what I can pay now. */
  payment(bookingId: Id) {
    return this.http.get<BookingPaymentResponse>(this.url(`/api/bookings/${bookingId}/payment`));
  }

  /** Organizer, while held and nobody paid: full, split or alias, and how many players split it. */
  setPaymentPlan(bookingId: Id, request: SetPaymentPlanRequest) {
    return this.http.put<BookingPaymentResponse>(this.url(`/api/bookings/${bookingId}/payment`), request);
  }

  /** Public preview of an invite link. */
  invite(code: string) {
    return this.http.get<BookingInviteResponse>(this.url(`/api/booking-invites/${encodeURIComponent(code)}`));
  }

  /** Join through an invite link (idempotent). */
  joinInvite(code: string) {
    return this.http.post<BookingPaymentResponse>(this.url(`/api/booking-invites/${encodeURIComponent(code)}/join`), null);
  }

  /** Holds the turn for 10 minutes until it is paid. 409 `slot_taken` if someone got it first. */
  create(request: CreateBookingRequest) {
    return this.http.post<BookingResponse>(this.url('/api/bookings'), request);
  }

  /** Club only. */
  createManual(request: ManualBookingRequest) {
    return this.http.post<BookingResponse>(this.url('/api/bookings/manual'), request);
  }

  /** Club only: courts with turns, bookings and blocks for 1 to 7 days from `from`. */
  agenda(clubId: Id, from: IsoDate, days: number) {
    return this.http.get<ClubAgendaResponse>(this.url(`/api/clubs/${clubId}/agenda`), { params: { from, days } });
  }

  /** Club only: a manual booking collected at the club (or the mark taken back). */
  setPaidAtClub(bookingId: Id, paid: boolean) {
    return this.http.put<AgendaBooking>(this.url(`/api/bookings/${bookingId}/paid-at-club`), { paid });
  }

  participants(bookingId: Id) {
    return this.http.get<ParticipantResponse[]>(this.url(`/api/bookings/${bookingId}/participants`));
  }

  /** Alias mode: "I already transferred my share". */
  claimPaid(bookingId: Id) {
    return this.http.post<ParticipantResponse>(this.url(`/api/bookings/${bookingId}/participants/me/claim-paid`), null);
  }

  /** Alias mode, organizer: "I received it". */
  confirmPaid(bookingId: Id, userId: Id) {
    return this.http.post<ParticipantResponse>(
      this.url(`/api/bookings/${bookingId}/participants/${userId}/confirm-paid`),
      null,
    );
  }
}
