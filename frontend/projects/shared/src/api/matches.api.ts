import { Injectable } from '@angular/core';
import { ApiBase } from './api-base';
import type { Id } from './models/common';
import type { CreateMatchRequest, MatchDetailResponse, MatchResponse, MatchSearchQuery, MatchSearchResult } from './models/matches';

/** /api/matches (open matches). */
@Injectable({ providedIn: 'root' })
export class MatchesApi extends ApiBase {
  /** Public. */
  search(query: MatchSearchQuery = {}) {
    return this.http.get<MatchSearchResult[]>(this.url('/api/matches'), { params: this.params(query) });
  }

  /** Public; signed in it also says whether I can join and my slot. */
  get(matchId: Id) {
    return this.http.get<MatchDetailResponse>(this.url(`/api/matches/${matchId}`));
  }

  create(request: CreateMatchRequest) {
    return this.http.post<MatchResponse>(this.url('/api/matches'), request);
  }

  join(matchId: Id) {
    return this.http.post<MatchResponse>(this.url(`/api/matches/${matchId}/join`), null);
  }

  leave(matchId: Id) {
    return this.http.post<MatchResponse>(this.url(`/api/matches/${matchId}/leave`), null);
  }
}
