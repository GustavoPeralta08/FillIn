import type { Routes } from '@angular/router';

export default [
  { path: '', title: 'Cobros', loadComponent: () => import('./collections.page').then((m) => m.CollectionsPage) },
] satisfies Routes;
