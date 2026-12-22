import { HttpContextToken, HttpErrorResponse, type HttpInterceptorFn, type HttpRequest } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, from, switchMap, throwError } from 'rxjs';
import { APP_CONFIG } from '../config/app-config';
import { AuthService } from './auth.service';

/** Set on a request to send it without the access token. */
export const SKIP_AUTH = new HttpContextToken<boolean>(() => false);

const ANONYMOUS_AUTH_ROUTES = ['/api/auth/login', '/api/auth/register', '/api/auth/refresh', '/api/auth/logout', '/api/auth/external/', '/api/auth/2fa/login'];

/**
 * Sends the access token to the FillIn API (and only to it). On a 401 it refreshes the session
 * once and retries; if that fails the user is signed out.
 */
export const authInterceptor: HttpInterceptorFn = (request, next) => {
  const auth = inject(AuthService);
  const { apiBaseUrl } = inject(APP_CONFIG);

  if (!isApiRequest(request, apiBaseUrl) || request.context.get(SKIP_AUTH)) {
    return next(request);
  }

  const withToken = (token: string | null) =>
    token ? request.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : request;

  return from(auth.getAccessToken()).pipe(
    switchMap((token) =>
      next(withToken(token)).pipe(
        catchError((error: unknown) => {
          if (!(error instanceof HttpErrorResponse) || error.status !== 401 || !token) {
            return throwError(() => error);
          }

          // The token was rejected (revoked, roles changed, clock skew): refresh once and retry.
          return from(auth.refresh()).pipe(
            switchMap((refreshed) => (refreshed ? from(auth.getAccessToken()) : Promise.resolve(null))),
            switchMap((fresh) => {
              if (!fresh) {
                void auth.sessionExpired();
                return throwError(() => error);
              }
              return next(withToken(fresh));
            }),
          );
        }),
      ),
    ),
  );
};

function isApiRequest(request: HttpRequest<unknown>, apiBaseUrl: string): boolean {
  const path = apiBaseUrl && request.url.startsWith(apiBaseUrl) ? request.url.slice(apiBaseUrl.length) : request.url;
  return path.startsWith('/api/') && !ANONYMOUS_AUTH_ROUTES.some((route) => path.startsWith(route));
}
