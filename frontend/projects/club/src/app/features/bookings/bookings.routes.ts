import type { Routes } from '@angular/router';

export default [
  { path: '', title: 'Agenda', loadComponent: () => import('./agenda.page').then((m) => m.AgendaPage) },
] satisfies Routes;
