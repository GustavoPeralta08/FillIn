import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import {
  LOCALE_ID,
  inject,
  provideAppInitializer,
  provideBrowserGlobalErrorListeners,
  type EnvironmentProviders,
  type Provider,
} from '@angular/core';
import { registerLocaleData } from '@angular/common';
import localeEsAr from '@angular/common/locales/es-AR';
import { TitleStrategy } from '@angular/router';
import { authInterceptor } from './auth/auth.interceptor';
import { AuthService } from './auth/auth.service';
import { APP_CONFIG, type FillInAppConfig } from './config/app-config';
import { ThemeService } from './theme/theme.service';
import { FillInTitleStrategy } from './title-strategy';

registerLocaleData(localeEsAr);

/** Everything both apps share: HTTP + auth, theme, Spanish (Argentina) locale, page titles. */
export function provideFillInCore(config: FillInAppConfig): (Provider | EnvironmentProviders)[] {
  return [
    provideBrowserGlobalErrorListeners(),
    { provide: APP_CONFIG, useValue: config },
    { provide: LOCALE_ID, useValue: 'es-AR' },
    { provide: TitleStrategy, useClass: FillInTitleStrategy },
    provideHttpClient(withFetch(), withInterceptors([authInterceptor])),
    provideAppInitializer(() => {
      inject(ThemeService); // Applies the theme before the first render.
      return inject(AuthService).restore();
    }),
  ];
}
