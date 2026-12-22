import { Injectable } from '@angular/core';
import { ApiBase } from './api-base';
import type { Id } from './models/common';
import type {
  NotificationListResponse,
  PushConfigResponse,
  PushSubscriptionRequest,
  UnreadCountResponse,
} from './models/notifications';

/** /api/notifications (the player's notification center) and /api/push (their devices). */
@Injectable({ providedIn: 'root' })
export class NotificationsApi extends ApiBase {
  list() {
    return this.http.get<NotificationListResponse>(this.url('/api/notifications'));
  }

  unreadCount() {
    return this.http.get<UnreadCountResponse>(this.url('/api/notifications/unread-count'));
  }

  markRead(id: Id) {
    return this.http.post<UnreadCountResponse>(this.url(`/api/notifications/${id}/read`), null);
  }

  markAllRead() {
    return this.http.post<UnreadCountResponse>(this.url('/api/notifications/read-all'), null);
  }

  /** Public. */
  pushConfig() {
    return this.http.get<PushConfigResponse>(this.url('/api/push/config'));
  }

  subscribe(request: PushSubscriptionRequest) {
    return this.http.put<void>(this.url('/api/push/subscriptions'), request);
  }

  unsubscribe(request: { readonly endpoint?: string; readonly token?: string }) {
    return this.http.post<void>(this.url('/api/push/subscriptions/remove'), request);
  }
}
