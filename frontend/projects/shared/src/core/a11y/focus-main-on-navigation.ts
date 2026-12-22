import { DestroyRef, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router } from '@angular/router';
import { filter, skip } from 'rxjs';

/**
 * After each in-app navigation (not the first load), moves focus to the main region so screen
 * reader and keyboard users start at the new page's content. Call from a layout's constructor.
 */
export function focusMainOnNavigation(mainId = 'contenido'): void {
  const router = inject(Router);
  router.events
    .pipe(
      filter((event) => event instanceof NavigationEnd),
      skip(1),
      takeUntilDestroyed(inject(DestroyRef)),
    )
    .subscribe(() => {
      requestAnimationFrame(() => document.getElementById(mainId)?.focus({ preventScroll: true }));
    });
}
