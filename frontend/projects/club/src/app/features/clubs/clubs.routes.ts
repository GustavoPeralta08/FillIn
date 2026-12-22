import type { Routes } from '@angular/router';

export default [
  { path: '', title: 'Resumen', loadComponent: () => import('./club-dashboard.page').then((m) => m.ClubDashboardPage) },
  {
    path: 'canchas',
    title: 'Canchas y horarios',
    // Unsaved schedule changes: ask before leaving.
    canDeactivate: [(page: { canLeave(): boolean }) => page.canLeave()],
    loadComponent: () => import('./courts.page').then((m) => m.CourtsPage),
  },
  { path: 'mi-club', title: 'Mi club', loadComponent: () => import('./club-settings.page').then((m) => m.ClubSettingsPage) },
] satisfies Routes;
