import { ChangeDetectionStrategy, Component, ElementRef, computed, inject, input, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { AuthApi } from '../api/auth.api';
import { ApiError } from '../core/http/api-error';
import { AuthFrame } from '../ui/auth-frame/auth-frame';
import { Icon } from '../ui/icon/icon';

type Status = 'form' | 'saving' | 'done' | 'invalid-link';

/**
 * Opened from the emailed link (?identifier=…&token=…): the user picks a new password.
 * On success every session of the account is closed, so they sign in again. Used by both apps.
 */
@Component({
  selector: 'fi-reset-password-page',
  imports: [ReactiveFormsModule, RouterLink, AuthFrame, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './reset-password.page.html',
  styleUrls: ['./auth-pages.scss', './password-pages.scss'],
})
export class ResetPasswordPage {
  private readonly authApi = inject(AuthApi);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  readonly identifier = input<string>();
  readonly token = input<string>();
  /** Route data: "Club" in the club panel. */
  readonly brandSuffix = input<string | undefined>(undefined);

  protected readonly password = new FormControl('', {
    nonNullable: true,
    validators: [Validators.required, Validators.minLength(8), Validators.pattern(/\d/)],
  });
  protected readonly form = new FormGroup({ password: this.password });
  private readonly value = toSignal(this.password.valueChanges, { initialValue: '' });

  /** Live checklist under the field: each rule ticks as it is met. */
  protected readonly rules = computed(() => [
    { label: 'Al menos 8 caracteres', met: this.value().length >= 8 },
    { label: 'Al menos un número', met: /\d/.test(this.value()) },
  ]);

  protected readonly showPassword = signal(false);
  protected readonly submitted = signal(false);
  protected readonly serverError = signal<string | null>(null);
  protected readonly manualStatus = signal<Status>('form');
  protected readonly status = computed<Status>(() =>
    this.identifier() && this.token() ? this.manualStatus() : 'invalid-link',
  );

  protected fieldError(): string | null {
    if (this.serverError()) return this.serverError();
    if (!this.password.invalid || !(this.password.touched || this.submitted())) return null;
    return this.password.hasError('required')
      ? 'Elegí una contraseña nueva.'
      : 'Tiene que tener al menos 8 caracteres y un número.';
  }

  protected async submit(): Promise<void> {
    if (this.status() !== 'form') return;
    this.submitted.set(true);
    this.serverError.set(null);
    if (this.password.invalid) {
      this.password.markAsTouched();
      setTimeout(() => this.host.nativeElement.querySelector<HTMLElement>('#new-password')?.focus());
      return;
    }

    this.manualStatus.set('saving');
    try {
      await firstValueFrom(
        this.authApi.resetPassword({ identifier: this.identifier()!, token: this.token()!, newPassword: this.password.value }),
      );
      this.manualStatus.set('done');
      setTimeout(() => this.host.nativeElement.querySelector<HTMLElement>('h1')?.focus());
    } catch (error) {
      const apiError = ApiError.from(error);
      if (apiError.code === 'invalid_reset_token') {
        this.manualStatus.set('invalid-link');
        return;
      }
      this.serverError.set(apiError.message);
      this.manualStatus.set('form');
      setTimeout(() => this.host.nativeElement.querySelector<HTMLElement>('#new-password')?.focus());
    }
  }
}
