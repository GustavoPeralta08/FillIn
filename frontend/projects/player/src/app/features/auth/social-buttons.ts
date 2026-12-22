import { ChangeDetectionStrategy, Component, inject, output, signal } from '@angular/core';
import { ApiError, AuthService, Icon, type SocialProvider } from '@fillin/shared';

/** "Continuar con Google / Apple". Same size and prominence, per both brands' guidelines. */
@Component({
  selector: 'fi-social-buttons',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="buttons">
      <button
        type="button"
        class="btn btn-block social google"
        [class.is-loading]="busy() === 'google'"
        [disabled]="busy() !== null"
        (click)="signIn('google')"
      >
        <span class="content">
          <svg class="logo" viewBox="0 0 48 48" aria-hidden="true">
            <path fill="var(--brand-google-red)" d="M24 9.5c3.54 0 6.71 1.22 9.21 3.6l6.85-6.85C35.9 2.38 30.47 0 24 0 14.62 0 6.51 5.38 2.56 13.22l7.98 6.19C12.43 13.72 17.74 9.5 24 9.5z" />
            <path fill="var(--brand-google-blue)" d="M46.98 24.55c0-1.57-.15-3.09-.38-4.55H24v9.02h12.94c-.58 2.96-2.26 5.48-4.78 7.18l7.73 6c4.51-4.18 7.09-10.36 7.09-17.65z" />
            <path fill="var(--brand-google-yellow)" d="M10.53 28.59c-.48-1.45-.76-2.99-.76-4.59s.27-3.14.76-4.59l-7.98-6.19C.92 16.46 0 20.12 0 24c0 3.88.92 7.54 2.56 10.78l7.97-6.19z" />
            <path fill="var(--brand-google-green)" d="M24 48c6.48 0 11.93-2.13 15.89-5.81l-7.73-6c-2.15 1.45-4.92 2.3-8.16 2.3-6.26 0-11.57-4.22-13.47-9.91l-7.98 6.19C6.51 42.62 14.62 48 24 48z" />
          </svg>
          Continuar con Google
        </span>
      </button>
      <button
        type="button"
        class="btn btn-block social apple"
        [class.is-loading]="busy() === 'apple'"
        [disabled]="busy() !== null"
        (click)="signIn('apple')"
      >
        <span class="content">
          <svg class="logo" viewBox="0 0 814 1000" aria-hidden="true">
            <path fill="currentColor" d="M788.1 340.9c-5.8 4.5-108.2 62.2-108.2 190.5 0 148.4 130.3 200.9 134.2 202.2-.6 3.2-20.7 71.9-68.7 141.9-42.8 61.6-87.5 123.1-155.5 123.1s-85.5-39.5-164-39.5c-76.5 0-103.7 40.8-165.9 40.8s-105.6-57-155.5-127C46.7 790.7 0 663 0 541.8c0-194.4 126.4-297.5 250.8-297.5 66.1 0 121.2 43.4 162.7 43.4 39.5 0 101.1-46 176.3-46 28.5 0 130.9 2.6 198.3 99.2zm-234-181.5c31.1-36.9 53.1-88.1 53.1-139.3 0-7.1-.6-14.3-1.9-20.1-50.6 1.9-110.8 33.7-147.1 75.8-28.5 32.4-55.1 83.6-55.1 135.5 0 7.8 1.3 15.6 1.9 18.1 3.2.6 8.4 1.3 13.6 1.3 45.4 0 102.5-30.4 135.5-71.3z" />
          </svg>
          Continuar con Apple
        </span>
      </button>
    </div>
    <div aria-live="polite">
      @if (error()) {
        <p class="alert alert-danger"><fi-icon name="alert" size="sm" />{{ error() }}</p>
      }
    </div>
  `,
  styles: `
    :host {
      display: grid;
      gap: var(--space-3);
    }
    .buttons {
      display: grid;
      gap: var(--space-3);
    }
    .content {
      display: inline-flex;
      align-items: center;
      gap: var(--space-3);
    }
    .logo {
      width: 20px;
      height: 20px;
    }
    .google {
      background: var(--color-google-bg);
      color: var(--color-google-fg);
      border-color: var(--color-google-border);
    }
    .apple {
      background: var(--color-apple-bg);
      color: var(--color-apple-fg);
      border-color: var(--color-apple-bg);
    }
    .google:hover:not(:disabled),
    .apple:hover:not(:disabled) {
      filter: brightness(0.96);
    }
  `,
})
export class SocialButtons {
  private readonly auth = inject(AuthService);

  /** Signed in: the parent decides where to go. */
  readonly signedIn = output<void>();

  protected readonly busy = signal<SocialProvider | null>(null);
  protected readonly error = signal<string | null>(null);

  protected async signIn(provider: SocialProvider): Promise<void> {
    this.busy.set(provider);
    this.error.set(null);
    try {
      if (await this.auth.loginWithProvider(provider)) this.signedIn.emit();
    } catch (error) {
      this.error.set(ApiError.from(error).message);
    } finally {
      this.busy.set(null);
    }
  }
}
