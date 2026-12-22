import { Injectable } from '@angular/core';
import { ApiBase } from './api-base';
import type { Id, Sport } from './models/common';
import type {
  AdminClubResponse,
  BlockRequest,
  BlockResponse,
  CalendarFeedResponse,
  ClubDirectoryEntry,
  ClubRequest,
  ClubResponse,
  ClubStatus,
  ClubStatusRequest,
  CourtRequest,
  CourtImageResponse,
  CourtResponse,
  WeeklyScheduleRequest,
  WeeklyScheduleResponse,
} from './models/clubs';

/** /api/clubs (club_admin, own club only) and /api/admin/clubs (platform_admin). */
@Injectable({ providedIn: 'root' })
export class ClubsApi extends ApiBase {
  /** Public: verified clubs players can book at, optionally only those with courts of `sport`. */
  directory(sport?: Sport) {
    return this.http.get<ClubDirectoryEntry[]>(this.url('/api/clubs/directory'), { params: this.params({ sport }) });
  }

  create(request: ClubRequest) {
    return this.http.post<ClubResponse>(this.url('/api/clubs'), request);
  }

  mine() {
    return this.http.get<ClubResponse[]>(this.url('/api/clubs/mine'));
  }

  get(clubId: Id) {
    return this.http.get<ClubResponse>(this.url(`/api/clubs/${clubId}`));
  }

  update(clubId: Id, request: ClubRequest) {
    return this.http.put<ClubResponse>(this.url(`/api/clubs/${clubId}`), request);
  }

  archive(clubId: Id) {
    return this.http.delete<void>(this.url(`/api/clubs/${clubId}`));
  }

  // Courts

  courts(clubId: Id) {
    return this.http.get<CourtResponse[]>(this.url(`/api/clubs/${clubId}/courts`));
  }

  createCourt(clubId: Id, request: CourtRequest) {
    return this.http.post<CourtResponse>(this.url(`/api/clubs/${clubId}/courts`), request);
  }

  updateCourt(clubId: Id, courtId: Id, request: CourtRequest) {
    return this.http.put<CourtResponse>(this.url(`/api/clubs/${clubId}/courts/${courtId}`), request);
  }

  archiveCourt(clubId: Id, courtId: Id) {
    return this.http.delete<void>(this.url(`/api/clubs/${clubId}/courts/${courtId}`));
  }

  /** Club panel: adds a photo to a court (JPG, PNG or WebP; the API checks type and size). */
  uploadCourtImage(clubId: Id, courtId: Id, file: Blob) {
    const form = new FormData();
    form.append('file', file);
    return this.http.post<CourtImageResponse>(this.url(`/api/clubs/${clubId}/courts/${courtId}/images`), form);
  }

  deleteCourtImage(clubId: Id, courtId: Id, imageId: Id) {
    return this.http.delete<void>(this.url(`/api/clubs/${clubId}/courts/${courtId}/images/${imageId}`));
  }

  // Weekly schedule and prices

  schedule(clubId: Id, courtId: Id) {
    return this.http.get<WeeklyScheduleResponse>(this.url(`/api/clubs/${clubId}/courts/${courtId}/schedule`));
  }

  replaceSchedule(clubId: Id, courtId: Id, request: WeeklyScheduleRequest) {
    return this.http.put<WeeklyScheduleResponse>(this.url(`/api/clubs/${clubId}/courts/${courtId}/schedule`), request);
  }

  // Blocks

  /** Blocks overlapping [from, to) (ISO with offset); without them, the API's default range. */
  blocks(clubId: Id, courtId: Id, range: { from?: string; to?: string } = {}) {
    return this.http.get<BlockResponse[]>(this.url(`/api/clubs/${clubId}/courts/${courtId}/blocks`), {
      params: this.params(range),
    });
  }

  createBlock(clubId: Id, courtId: Id, request: BlockRequest) {
    return this.http.post<BlockResponse>(this.url(`/api/clubs/${clubId}/courts/${courtId}/blocks`), request);
  }

  updateBlock(clubId: Id, courtId: Id, blockId: Id, request: BlockRequest) {
    return this.http.put<BlockResponse>(this.url(`/api/clubs/${clubId}/courts/${courtId}/blocks/${blockId}`), request);
  }

  deleteBlock(clubId: Id, courtId: Id, blockId: Id) {
    return this.http.delete<void>(this.url(`/api/clubs/${clubId}/courts/${courtId}/blocks/${blockId}`));
  }

  // Read-only calendar (ICS)

  createCalendarFeed(clubId: Id) {
    return this.http.post<CalendarFeedResponse>(this.url(`/api/clubs/${clubId}/calendar-feed`), null);
  }

  revokeCalendarFeed(clubId: Id) {
    return this.http.delete<void>(this.url(`/api/clubs/${clubId}/calendar-feed`));
  }

  // Platform admin

  adminList(status?: ClubStatus) {
    return this.http.get<AdminClubResponse[]>(this.url('/api/admin/clubs'), { params: this.params({ status }) });
  }

  adminSetStatus(clubId: Id, request: ClubStatusRequest) {
    return this.http.put<ClubResponse>(this.url(`/api/admin/clubs/${clubId}/status`), request);
  }

  /** Development API only (404 elsewhere): the owner approves their own club to test without an admin. */
  devApprove(clubId: Id) {
    return this.http.post<ClubResponse>(this.url(`/api/clubs/${clubId}/dev-approve`), null);
  }
}
