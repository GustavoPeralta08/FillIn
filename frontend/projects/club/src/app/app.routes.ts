import type { Routes } from '@angular/router';
import { authGuard, roleGuard } from '@fillin/shared';
import { clubGuard } from './core/club.guard';
import { ClubShell } from './layout/club-shell';
import authRoutes from './features/auth/auth.routes';

export const routes: Routes = [
  ...authRoutes,
  {
    path: 'alta',
    title: 'Registrá tu club',
    canActivate: [authGuard],
    loadComponent: () => import('./features/onboarding/onboarding.page').then((m) => m.OnboardingPage),
  },

  {
    // FillIn back office: review clubs. platform_admin only; anyone else goes back to their panel.
    path: 'admin',
    title: 'Administración · Clubes',
    canActivate: [roleGuard('platform_admin', '/')],
    loadComponent: () => import('./features/admin/admin-clubs.page').then((m) => m.AdminClubsPage),
  },

  {
    path: '',
    component: ClubShell,
    // Only club admins with a club; a signed-in user without one goes to the sign-up of their club.
    canActivate: [clubGuard],
    children: [
      { path: '', loadChildren: () => import('./features/clubs/clubs.routes') },
      { path: 'agenda', loadChildren: () => import('./features/bookings/bookings.routes') },
      { path: 'cobros', loadChildren: () => import('./features/payments/payments.routes') },
      { path: 'perfil', loadChildren: () => import('./features/profile/profile.routes') },
    ],
  },

  { path: '**', redirectTo: '' },
];
