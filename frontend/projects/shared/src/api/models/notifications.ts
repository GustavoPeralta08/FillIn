import type { Id, IsoDateTime } from './common';

export type NotificationKind = 'booking_confirmed' | 'payment_pending' | 'match_complete' | 'reminder';

export interface NotificationItem {
  readonly id: Id;
  readonly kind: NotificationKind;
  readonly title: string;
  readonly body: string;
  /** In-app path to open. */
  readonly url: string;
  readonly createdAt: IsoDateTime;
  readonly read: boolean;
}

export interface NotificationListResponse {
  readonly items: readonly NotificationItem[];
  readonly unreadCount: number;
}

export interface UnreadCountResponse {
  readonly count: number;
}

/** webPushPublicKey null: the server has no VAPID keys, Web Push is off. */
export interface PushConfigResponse {
  readonly webPushPublicKey: string | null;
}

export type PushPlatform = 'web' | 'android' | 'ios';

export interface PushSubscriptionRequest {
  readonly platform: PushPlatform;
  /** Web: from PushSubscription.toJSON(). */
  readonly endpoint?: string;
  readonly keys?: { readonly p256dh: string; readonly auth: string };
  /** Native (Capacitor): the device token. */
  readonly token?: string;
}
