import { inject } from '@angular/core';
import { Router, type CanActivateFn, type UrlTree } from '@angular/router';
import { AuthService, roleGuard } from '@fillin/shared';
import { ClubStore } from './club.store';

const ONBOARDING = '/alta';
const ADMIN = '/admin';

/**
 * The panel: signed in, club_admin, and with a club. Otherwise, the club sign-up; except FillIn admins without a
 * club of their own, who land on the back office.
 */
export const clubGuard: CanActivateFn = (route, state) => {
  const auth = inject(AuthService);
  if (auth.hasRole('platform_admin') && !auth.hasRole('club_admin')) return inject(Router).parseUrl(ADMIN);

  // roleGuard answers synchronously (true or a redirect).
  const role = roleGuard('club_admin', ONBOARDING)(route, state) as boolean | UrlTree;
  if (role !== true) return role;

  // Inject before awaiting: the injection context ends at the first await.
  const router = inject(Router);
  const store = inject(ClubStore);
  return store.load().then(
    (club) => (club ? true : router.parseUrl(ONBOARDING)),
    // API down: let the panel open and show its own errors.
    () => true,
  );
};
