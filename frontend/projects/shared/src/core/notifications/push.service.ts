import { Injectable, InjectionToken, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { NotificationsApi } from '../../api/notifications.api';
import type { PushPlatform } from '../../api/models/notifications';

/**
 * Push on the device, as the profile shows it:
 * - unsupported: this browser can't receive push (e.g. iOS Safari outside a home-screen app).
 * - unavailable: the server has push turned off (no VAPID keys).
 * - denied: the user blocked notifications for FillIn in the browser/OS settings.
 * - off / on: supported and allowed; on = this device is registered.
 */
export type PushState = 'checking' | 'unsupported' | 'unavailable' | 'denied' | 'off' | 'on';

/**
 * Native push for the Capacitor app. Not installed yet: when the mobile app is set up, provide
 * this token with an implementation over @capacitor/push-notifications (requestPermissions,
 * register, and the 'registration' event's token). Until then, web push is used everywhere.
 */
export interface NativePushBridge {
  readonly platform: Exclude<PushPlatform, 'web'>;
  /** Asks permission and returns the device token, or null if the user said no. */
  register(): Promise<string | null>;
  /** Whether the user already allowed notifications for the app. */
  isGranted(): Promise<boolean>;
}

export const NATIVE_PUSH = new InjectionToken<NativePushBridge>('NATIVE_PUSH');

const SERVICE_WORKER_URL = '/sw.js';

@Injectable({ providedIn: 'root' })
export class PushService {
  private readonly api = inject(NotificationsApi);
  private readonly native = inject(NATIVE_PUSH, { optional: true });

  readonly state = signal<PushState>('checking');
  readonly busy = signal(false);

  private nativeToken: string | null = null;

  /** Works out the state, and re-registers this device for the signed-in user if it was on. */
  async refresh(): Promise<PushState> {
    if (this.native) {
      const granted = await this.native.isGranted();
      if (granted) await this.enable();
      else this.state.set('off');
      return this.state();
    }

    if (!this.webSupported()) return this.set('unsupported');
    const key = await this.publicKey();
    if (!key) return this.set('unavailable');
    if (Notification.permission === 'denied') return this.set('denied');

    const subscription = await this.currentSubscription();
    if (!subscription || Notification.permission !== 'granted') return this.set('off');
    // The browser keeps the subscription across sessions: make sure it belongs to this user.
    await firstValueFrom(this.api.subscribe(toRequest(subscription))).catch(() => undefined);
    return this.set('on');
  }

  /** Asks permission (this must come from a tap) and registers this device. */
  async enable(): Promise<PushState> {
    this.busy.set(true);
    try {
      if (this.native) {
        this.nativeToken = await this.native.register();
        if (!this.nativeToken) return this.set('denied');
        await firstValueFrom(this.api.subscribe({ platform: this.native.platform, token: this.nativeToken }));
        return this.set('on');
      }

      if (!this.webSupported()) return this.set('unsupported');
      const key = await this.publicKey();
      if (!key) return this.set('unavailable');

      const permission = await Notification.requestPermission();
      if (permission !== 'granted') return this.set(permission === 'denied' ? 'denied' : 'off');

      const registration = await navigator.serviceWorker.register(SERVICE_WORKER_URL);
      await navigator.serviceWorker.ready;
      const subscription =
        (await registration.pushManager.getSubscription()) ??
        (await registration.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: base64UrlToBytes(key) }));
      await firstValueFrom(this.api.subscribe(toRequest(subscription)));
      return this.set('on');
    } finally {
      this.busy.set(false);
    }
  }

  /** Stops push on this device (also before signing out, so a shared device stops getting them). */
  async disable(): Promise<PushState> {
    this.busy.set(true);
    try {
      if (this.native) {
        if (this.nativeToken) await firstValueFrom(this.api.unsubscribe({ token: this.nativeToken })).catch(() => undefined);
        return this.set('off');
      }
      const subscription = await this.currentSubscription();
      if (subscription) {
        await firstValueFrom(this.api.unsubscribe({ endpoint: subscription.endpoint })).catch(() => undefined);
        await subscription.unsubscribe();
      }
      return this.set(this.webSupported() ? 'off' : 'unsupported');
    } finally {
      this.busy.set(false);
    }
  }

  private set(state: PushState): PushState {
    this.state.set(state);
    return state;
  }

  private webSupported(): boolean {
    return typeof window !== 'undefined' && 'serviceWorker' in navigator && 'PushManager' in window && 'Notification' in window;
  }

  private async currentSubscription(): Promise<PushSubscription | null> {
    const registration = await navigator.serviceWorker.getRegistration(SERVICE_WORKER_URL);
    return (await registration?.pushManager.getSubscription()) ?? null;
  }

  private async publicKey(): Promise<string | null> {
    try {
      return (await firstValueFrom(this.api.pushConfig())).webPushPublicKey;
    } catch {
      return null;
    }
  }
}

function toRequest(subscription: PushSubscription) {
  const json = subscription.toJSON();
  return {
    platform: 'web' as const,
    endpoint: subscription.endpoint,
    keys: { p256dh: json.keys?.['p256dh'] ?? '', auth: json.keys?.['auth'] ?? '' },
  };
}

function base64UrlToBytes(value: string): Uint8Array<ArrayBuffer> {
  const base64 = (value + '='.repeat((4 - (value.length % 4)) % 4)).replace(/-/g, '+').replace(/_/g, '/');
  const raw = atob(base64);
  const bytes = new Uint8Array(new ArrayBuffer(raw.length));
  for (let i = 0; i < raw.length; i++) bytes[i] = raw.charCodeAt(i);
  return bytes;
}
