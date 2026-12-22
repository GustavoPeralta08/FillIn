import { ChangeDetectionStrategy, Component, ElementRef, computed, inject, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators, type AbstractControl } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import {
  ApiError,
  ARGENTINA_MOBILE_PREFIX,
  AuthFrame,
  AuthService,
  Icon,
  toE164,
  VerificationSettingsService,
} from '@fillin/shared';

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
/** Optional phone: empty is fine, anything typed must be a valid number. */
const optionalPhoneValidator = (control: AbstractControl) => (control.value?.trim() ? phoneValidator(control) : null);

/**
 * Step 1 of a club's sign-up: the admin's own account. The email is verified with a code next, then the club is
 * loaded. The phone is required and verified by SMS only where an SMS provider is configured; otherwise optional.
 */
@Component({
  selector: 'fi-register-page',
  imports: [ReactiveFormsModule, RouterLink, AuthFrame, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './register.page.html',
  styleUrl: '../../../../../shared/src/auth/auth-pages.scss',
})
export class RegisterPage {
  private readonly auth = inject(AuthService);
  private readonly verification = inject(VerificationSettingsService);
  protected readonly smsAvailable = computed(() => this.verification.settings()?.phoneVerificationAvailable ?? false);
  private readonly router = inject(Router);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  protected readonly phonePrefix = ARGENTINA_MOBILE_PREFIX;
  protected readonly showPassword = signal(false);
  protected readonly submitting = signal(false);
  protected readonly submitted = signal(false);
  protected readonly serverErrors = signal<Partial<Record<Field, { code: string; message: string }>>>({});
  protected readonly formError = signal<string | null>(null);

  protected readonly form = new FormGroup({
    name: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.minLength(2), Validators.maxLength(120)] }),
    email: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.email] }),
    phone: new FormControl('', { nonNullable: true, validators: [optionalPhoneValidator] }),
    password: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.minLength(8), Validators.pattern(/\d/)] }),
  });

  constructor() {
    void this.verification.load().then((settings) => {
      const phone = this.form.controls.phone;
      phone.setValidators(settings.phoneVerificationAvailable ? [Validators.required, phoneValidator] : [optionalPhoneValidator]);
      phone.updateValueAndValidity();
    });
  }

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
        return e['required'] ? 'Ingresá tu email.' : 'Revisá el email: parece que le falta algo (por ejemplo, club@gmail.com).';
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
      await this.auth.register({ name: name.trim(), email: email.trim(), phone: phone.trim() ? toE164(phone) : null, password });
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
    setTimeout(() => this.host.nativeElement.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus());
  }
}
