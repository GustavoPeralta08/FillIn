import type { ApplicationConfig } from '@angular/core';
import {
  provideRouter,
  withComponentInputBinding,
  withInMemoryScrolling,
  withViewTransitions,
} from '@angular/router';
import { provideFillInCore, runtimeApiBaseUrl } from '@fillin/shared';
import { routes } from './app.routes';

export const appConfig: ApplicationConfig = {
  providers: [
    provideFillInCore({
      // From config.js: empty = same origin (dev server proxy.conf.json, or the production nginx forwards /api).
      apiBaseUrl: runtimeApiBaseUrl(),
      appName: 'FillIn Club',
      loginPath: '/ingresar',
    }),
    provideRouter(
      routes,
      withComponentInputBinding(),
      withInMemoryScrolling({ scrollPositionRestoration: 'enabled' }),
      withViewTransitions({ skipInitialTransition: true }),
    ),
  ],
};
