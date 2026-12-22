import { Injectable, InjectionToken, inject } from '@angular/core';

/**
 * Opens a page outside the app (Mercado Pago's checkout) on the native app. Not installed yet: Capacitor isn't set up
 * in this project (no @capacitor/* packages). In the Capacitor step, provide this token with an implementation over
 * @capacitor/browser (`Browser.open({ url })`), so the checkout opens in the system's in-app browser and the app
 * stays alive; the player returns through the back_url (an https link that opens the app, or the close button).
 */
export interface NativeBrowserBridge {
  open(url: string): Promise<void>;
}

export const NATIVE_BROWSER = new InjectionToken<NativeBrowserBridge>('NATIVE_BROWSER');

/** Web: a full-page redirect (Mercado Pago sends the player back with back_urls). Native: the Capacitor Browser. */
@Injectable({ providedIn: 'root' })
export class ExternalBrowser {
  private readonly native = inject(NATIVE_BROWSER, { optional: true });

  async open(url: string): Promise<void> {
    if (this.native) {
      await this.native.open(url);
      return;
    }
    window.location.assign(url);
  }
}
