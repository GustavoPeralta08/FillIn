import type { Routes } from '@angular/router';

export default [
  { path: '', title: 'Partidos', loadComponent: () => import('./matches.page').then((m) => m.MatchesPage) },
] satisfies Routes;
