import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { Brand } from '../brand/brand';
import { ThemeSwitcher } from '../theme-switcher/theme-switcher';

/** Full-screen frame for sign-in and sign-up pages (outside the app layouts). */
@Component({
  selector: 'fi-auth-frame',
  imports: [Brand, ThemeSwitcher],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <main id="contenido" class="frame" tabindex="-1">
      <fi-brand class="brand" [suffix]="brandSuffix()" />
      <div class="card"><ng-content /></div>
      <fi-theme-switcher />
    </main>
  `,
  styles: `
    .frame {
      min-height: 100dvh;
      display: grid;
      align-content: center;
      justify-items: center;
      gap: var(--space-6);
      padding: calc(var(--safe-top) + var(--space-8)) calc(var(--safe-right) + var(--space-4))
        calc(var(--safe-bottom) + var(--space-8)) calc(var(--safe-left) + var(--space-4));
      outline: none;
    }
    .card {
      width: min(100%, 440px);
      padding: var(--space-6);
      border-radius: var(--radius-xl);
      background: var(--color-surface);
      border: 1px solid var(--color-border);
      box-shadow: var(--shadow-md);
    }
    /* Phones: the screen is the card. */
    @media (max-width: 479px) {
      .frame {
        align-content: start;
        padding-top: calc(var(--safe-top) + var(--space-6));
      }
      .card {
        padding: 0;
        border: 0;
        background: transparent;
        box-shadow: none;
      }
    }
  `,
})
export class AuthFrame {
  readonly brandSuffix = input<string>();
}
