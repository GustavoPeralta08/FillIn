import type { Routes } from '@angular/router';

export default [
  { path: '', title: 'Reservar', loadComponent: () => import('./search.page').then((m) => m.SearchPage) },
] satisfies Routes;
