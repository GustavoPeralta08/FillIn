import { inject } from '@angular/core';
import { Router, type CanActivateFn } from '@angular/router';
import type { RoleName } from '../../api/models/common';
import { APP_CONFIG } from '../config/app-config';
import { AuthService } from './auth.service';

/** Signed-in users only; others go to the login page and come back afterwards. */
export const authGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  if (auth.isAuthenticated()) return true;
  return inject(Router).createUrlTree([inject(APP_CONFIG).loginPath], { queryParams: { volver: state.url } });
};

/** Signed-in users with the role; signed-in users without it go to `otherwise`. */
export function roleGuard(role: RoleName, otherwise: string): CanActivateFn {
  return (route, state) => {
    const signedIn = authGuard(route, state);
    if (signedIn !== true) return signedIn;
    return inject(AuthService).hasRole(role) ? true : inject(Router).parseUrl(otherwise);
  };
}

/** For login/register pages: signed-in users skip them. */
export function guestGuard(home: string): CanActivateFn {
  return () => (inject(AuthService).isAuthenticated() ? inject(Router).parseUrl(home) : true);
}
