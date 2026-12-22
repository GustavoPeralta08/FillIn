import type { Routes } from '@angular/router';

export default [
  { path: '', title: 'Mis turnos', loadComponent: () => import('./my-bookings.page').then((m) => m.MyBookingsPage) },
] satisfies Routes;
