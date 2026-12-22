import type { Routes } from '@angular/router';
import { authGuard } from '@fillin/shared';
import { PlayerShell } from './layout/player-shell';
import authRoutes from './features/auth/auth.routes';

export const routes: Routes = [
  // Full-screen pages, outside the tab layout.
  ...authRoutes,
  {
    path: 'bienvenida',
    title: 'Tu categoría',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./features/profile/category-onboarding.page').then((m) => m.CategoryOnboardingPage),
  },
  // Booking flow: focused steps with their own top bar and a pinned action.
  {
    path: 'reservar/turno',
    title: 'Detalle del turno',
    loadComponent: () => import('./features/clubs/turn-detail.page').then((m) => m.TurnDetailPage),
  },
  {
    // Also where Mercado Pago sends the player back (PlayerReturnUrl: /pago?bookingId=…&paymentId=…).
    path: 'pago',
    title: 'Pagar la reserva',
    canActivate: [authGuard],
    loadComponent: () => import('./features/payments/payment.page').then((m) => m.PaymentPage),
  },
  {
    // Open match detail: public; joining asks to sign in.
    path: 'partidos/:id',
    title: 'Partido abierto',
    loadComponent: () => import('./features/matches/match-detail.page').then((m) => m.MatchDetailPage),
  },
  {
    // Link the organizer shares (split and alias). The preview is public; joining asks to sign in.
    path: 'unirse/:code',
    title: 'Invitación',
    loadComponent: () => import('./features/bookings/join.page').then((m) => m.JoinPage),
  },

  {
    path: '',
    component: PlayerShell,
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'reservar' },
      // Browsing is open to everyone; acting (booking, joining, paying) asks to sign in.
      { path: 'reservar', loadChildren: () => import('./features/clubs/clubs.routes') },
      { path: 'partidos', loadChildren: () => import('./features/matches/matches.routes') },
      { path: 'mis-turnos', canActivate: [authGuard], loadChildren: () => import('./features/bookings/bookings.routes') },
      {
        path: 'notificaciones',
        title: 'Notificaciones',
        canActivate: [authGuard],
        loadComponent: () => import('./features/notifications/notifications.page').then((m) => m.NotificationsPage),
      },
      { path: 'perfil', canActivate: [authGuard], loadChildren: () => import('./features/profile/profile.routes') },
    ],
  },

  { path: '**', redirectTo: '' },
];
