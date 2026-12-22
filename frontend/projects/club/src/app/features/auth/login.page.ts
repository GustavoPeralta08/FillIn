import { ChangeDetectionStrategy, Component, ElementRef, inject, input, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import {
  ApiError,
  AuthFrame,
  AuthService,
  Icon,
  TwoFactorRequiredError,
  injectPostSignIn,
  normalizeIdentifier,
} from '@fillin/shared';
import { PendingTwoFactorStore } from './pending-two-factor';

/** Club panel sign-in (club_admin). Without a club yet, the guard sends them to the club sign-up. */
@Component({
  selector: 'fi-login-page',
  imports: [ReactiveFormsModule, RouterLink, AuthFrame, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './login.page.html',
  styleUrl: '../../../../../shared/src/auth/auth-pages.scss',
})
export class LoginPage {
  private readonly auth = inject(AuthService);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly postSignIn = injectPostSignIn();
  private readonly router = inject(Router);
  private readonly pendingTwoFactor = inject(PendingTwoFactorStore);

  /** ?volver=/agenda: where the admin was going before being asked to sign in. */
  readonly volver = input<string>();

  protected readonly showPassword = signal(false);
  protected readonly submitting = signal(false);
  protected readonly submitted = signal(false);
  protected readonly formError = signal<string | null>(null);

  protected readonly form = new FormGroup({
    identifier: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    password: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
  });

  /** Carries what was typed into the forgot-password screen. */
  protected forgotParams(): Record<string, string> {
    const typed = this.form.controls.identifier.value.trim();
    return typed ? { cuenta: typed } : {};
  }

  protected errorFor(field: 'identifier' | 'password'): string | null {
    const control = this.form.controls[field];
    if (!control.invalid || !(control.touched || this.submitted())) return null;
    return field === 'identifier' ? 'Ingresá el email o el celular de tu cuenta.' : 'Ingresá tu contraseña.';
  }

  protected async submit(): Promise<void> {
    if (this.submitting()) return;
    this.submitted.set(true);
    this.formError.set(null);
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      setTimeout(() => this.host.nativeElement.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus());
      return;
    }

    const { identifier, password } = this.form.getRawValue();
    this.submitting.set(true);
    try {
      await this.auth.login({ identifier: normalizeIdentifier(identifier), password, app: 'club' });
      await this.postSignIn(this.volver());
    } catch (error) {
      // Right password, but club accounts need the 2FA step (the code, or enrolling the first time).
      if (error instanceof TwoFactorRequiredError) {
        this.pendingTwoFactor.current.set({ challenge: error.challenge, volver: this.volver() });
        await this.router.navigateByUrl('/ingresar/dos-pasos');
        return;
      }
      // Wrong credentials, too many attempts (the API throttles) or network: one message, password cleared.
      this.formError.set(ApiError.from(error).message);
      this.submitted.set(false);
      this.form.controls.password.reset();
      setTimeout(() => this.host.nativeElement.querySelector<HTMLElement>('#password')?.focus());
    } finally {
      this.submitting.set(false);
    }
  }
}
