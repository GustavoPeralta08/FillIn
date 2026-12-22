import { ChangeDetectionStrategy, Component, ElementRef, inject, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators, type AbstractControl } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { ARGENTINA_MOBILE_PREFIX, ApiError, AuthFrame, AuthService, Icon, injectPostSignIn, toE164 } from '@fillin/shared';
import { SocialButtons } from './social-buttons';

type ContactMethod = 'email' | 'phone';
type Field = 'name' | 'email' | 'phone' | 'password';

/** API error code → the field it belongs to (anything else is shown above the button). */
const FIELD_OF: Record<string, Field> = {
  invalid_name: 'name',
  invalid_email: 'email',
  email_taken: 'email',
  invalid_phone: 'phone',
  phone_taken: 'phone',
  weak_password: 'password',
};

const phoneValidator = (control: AbstractControl) => (toE164(control.value ?? '') ? null : { phone: true });

@Component({
  selector: 'fi-register-page',
  imports: [ReactiveFormsModule, RouterLink, AuthFrame, Icon, SocialButtons],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './register.page.html',
  styleUrl: '../../../../../shared/src/auth/auth-pages.scss',
})
export class RegisterPage {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  protected readonly postSignIn = injectPostSignIn();
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  protected readonly phonePrefix = ARGENTINA_MOBILE_PREFIX;
  protected readonly method = signal<ContactMethod>('email');
  protected readonly showPassword = signal(false);
  protected readonly submitting = signal(false);
  protected readonly submitted = signal(false);
  /** Errors from the API, by field; cleared when the user edits that field. */
  protected readonly serverErrors = signal<Partial<Record<Field, { code: string; message: string }>>>({});
  protected readonly formError = signal<string | null>(null);

  protected readonly form = new FormGroup({
    name: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.minLength(2), Validators.maxLength(120)] }),
    email: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.email] }),
    phone: new FormControl('', { nonNullable: true }),
    password: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.minLength(8), Validators.pattern(/\d/)] }),
  });

  protected setMethod(method: ContactMethod): void {
    if (method === this.method()) return;
    this.method.set(method);
    const { email, phone } = this.form.controls;
    email.setValidators(method === 'email' ? [Validators.required, Validators.email] : null);
    phone.setValidators(method === 'phone' ? [Validators.required, phoneValidator] : null);
    email.updateValueAndValidity();
    phone.updateValueAndValidity();
    this.clearServerError(method === 'email' ? 'phone' : 'email');
  }

  /** The message to show under a field, or null. Client rules show after blur or submit. */
  protected errorFor(field: Field): string | null {
    const server = this.serverErrors()[field];
    if (server) return server.message;

    const control = this.form.controls[field];
    if (!control.invalid || !(control.touched || this.submitted())) return null;
    const e = control.errors ?? {};
    switch (field) {
      case 'name':
        return e['required'] ? 'Ingresá tu nombre.' : 'Tu nombre tiene que tener entre 2 y 120 caracteres.';
      case 'email':
        return e['required'] ? 'Ingresá tu email.' : 'Revisá el email: parece que le falta algo (por ejemplo, ana@gmail.com).';
      case 'phone':
        return e['required'] ? 'Ingresá tu celular.' : 'Revisá el número: código de área sin 0 y número sin 15, por ejemplo 351 123 4567.';
      case 'password':
        return e['required'] ? 'Elegí una contraseña.' : 'Tu contraseña necesita al menos 8 caracteres y un número.';
    }
  }

  protected isTaken(field: Field): boolean {
    const code = this.serverErrors()[field]?.code;
    return code === 'email_taken' || code === 'phone_taken';
  }

  protected clearServerError(field: Field): void {
    if (this.serverErrors()[field]) this.serverErrors.update(({ [field]: _, ...rest }) => rest);
    this.formError.set(null);
  }

  protected async submit(): Promise<void> {
    if (this.submitting()) return;
    this.submitted.set(true);
    this.formError.set(null);
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      this.focusFirstError();
      return;
    }

    const { name, email, phone, password } = this.form.getRawValue();
    this.submitting.set(true);
    try {
      await this.auth.register({
        name: name.trim(),
        email: this.method() === 'email' ? email.trim() : null,
        phone: this.method() === 'phone' ? toE164(phone) : null,
        password,
      });
      await this.router.navigateByUrl('/verificar', { replaceUrl: true });
    } catch (error) {
      const apiError = ApiError.from(error);
      const field = FIELD_OF[apiError.code];
      if (field) {
        this.serverErrors.update((errors) => ({ ...errors, [field]: { code: apiError.code, message: apiError.message } }));
        this.focusFirstError();
      } else {
        this.formError.set(apiError.message);
      }
    } finally {
      this.submitting.set(false);
    }
  }

  private focusFirstError(): void {
    // After the error messages render.
    setTimeout(() => this.host.nativeElement.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus());
  }
}
