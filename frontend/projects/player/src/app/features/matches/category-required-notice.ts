import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthService, Icon, ProfileStore } from '@fillin/shared';

/** Shown on open-match screens to signed-in players who haven't chosen a category yet. */
@Component({
  selector: 'fi-category-required-notice',
  imports: [Icon, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (auth.isAuthenticated() && store.profile() && !store.canUseOpenMatches()) {
      <div class="notice" role="status">
        <span class="icon" aria-hidden="true"><fi-icon name="trophy" /></span>
        <div class="text">
          <p class="title">Elegí tu categoría para jugar partidos abiertos</p>
          <p class="body">Sin categoría no podés crear partidos ni sumarte a los que buscan jugadores.</p>
          <a class="btn btn-primary cta" routerLink="/bienvenida" [queryParams]="{ volver: '/partidos' }">
            <span>Elegir mi categoría</span>
          </a>
        </div>
      </div>
    }
  `,
  styles: `
    .notice {
      display: grid;
      grid-template-columns: auto 1fr;
      gap: var(--space-3);
      padding: var(--space-4);
      border-radius: var(--radius-lg);
      background: var(--color-primary-soft);
      color: var(--color-on-primary-soft);
      animation: fi-message-in var(--duration-base) var(--ease-out);
    }
    .icon {
      display: grid; place-items: center; width: 40px; height: 40px;
      border-radius: var(--radius-pill);
      background: var(--color-surface);
    }
    .text { display: grid; gap: var(--space-1); }
    .title { font-weight: var(--weight-bold); }
    .body { font-size: var(--text-sm); }
    .cta { justify-self: start; min-height: 44px; margin-top: var(--space-2); padding: 0 var(--space-5); font-size: var(--text-sm); }
    @media (prefers-reduced-motion: reduce) { .notice { animation: none; } }
  `,
})
export class CategoryRequiredNotice {
  protected readonly auth = inject(AuthService);
  protected readonly store = inject(ProfileStore);

  constructor() {
    if (this.auth.isAuthenticated()) this.store.load().catch(() => undefined);
  }
}
