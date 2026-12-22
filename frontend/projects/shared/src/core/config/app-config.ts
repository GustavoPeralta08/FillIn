import { InjectionToken } from '@angular/core';

/** Per-app settings, provided once by each app through provideFillInCore(). */
export interface FillInAppConfig {
  /** Base URL of the .NET API. Empty in development: the dev server proxies /api. */
  readonly apiBaseUrl: string;
  /** Shown in the document title, e.g. "Agenda · FillIn Club". */
  readonly appName: string;
  /** Where to send users whose session ended. */
  readonly loginPath: string;
}

export const APP_CONFIG = new InjectionToken<FillInAppConfig>('FillInAppConfig');

/** What `config.js` (loaded before the app) may set. The production image writes it when the container starts. */
interface RuntimeConfig {
  readonly apiBaseUrl?: string;
}

/**
 * API base URL chosen at deploy time, not at build time: one image works on any domain. Empty (the default) means
 * same origin: the dev server, or the production nginx, forwards /api and /media to the API.
 */
export function runtimeApiBaseUrl(): string {
  const config = (globalThis as { __FILLIN_CONFIG__?: RuntimeConfig }).__FILLIN_CONFIG__;
  return (config?.apiBaseUrl ?? '').trim().replace(/\/+$/, '');
}
