import { ChangeDetectionStrategy, Component, ElementRef, inject, input, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { ApiError, AuthFrame, AuthService, Icon, injectPostSignIn, normalizeIdentifier } from '@fillin/shared';
import { SocialButtons } from './social-buttons';

@Component({
  selector: 'fi-login-page',
  imports: [ReactiveFormsModule, RouterLink, AuthFrame, Icon, SocialButtons],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './login.page.html',
  styleUrl: '../../../../../shared/src/auth/auth-pages.scss',
})
export class LoginPage {
  private readonly auth = inject(AuthService);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly postSignIn = injectPostSignIn();

  /** ?volver=/mis-turnos: where the user was going before being asked to sign in. */
  readonly volver = input<string>();
  /** ?cuenta=…: prefilled from "Ingresá con esa cuenta" on the sign-up screen. */
  readonly cuenta = input<string>();

  protected readonly showPassword = signal(false);
  protected readonly submitting = signal(false);
  protected readonly submitted = signal(false);
  protected readonly formError = signal<string | null>(null);

  protected readonly form = new FormGroup({
    identifier: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    password: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
  });

  ngOnInit(): void {
    const account = this.cuenta();
    if (account) this.form.controls.identifier.setValue(account);
  }

  /** Carries what was typed into the forgot-password screen. */
  protected forgotParams(): Record<string, string> {
    const typed = this.form.controls.identifier.value.trim();
    return typed ? { cuenta: typed } : {};
  }

  protected errorFor(field: 'identifier' | 'password'): string | null {
    const control = this.form.controls[field];
    if (!control.invalid || !(control.touched || this.submitted())) return null;
    return field === 'identifier' ? 'Ingresá tu email o tu celular.' : 'Ingresá tu contraseña.';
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
      await this.auth.login({ identifier: normalizeIdentifier(identifier), password, app: 'player' });
      await this.postSignIn(this.volver());
    } catch (error) {
      // Wrong credentials, lockout or network: one message above the button, password cleared.
      this.formError.set(ApiError.from(error).message);
      this.submitted.set(false); // the emptied password isn't a mistake of the user
      this.form.controls.password.reset();
      setTimeout(() => this.host.nativeElement.querySelector<HTMLElement>('#password')?.focus());
    } finally {
      this.submitting.set(false);
    }
  }
}
