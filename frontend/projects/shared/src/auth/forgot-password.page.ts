import { ChangeDetectionStrategy, Component, DestroyRef, ElementRef, OnInit, inject, input, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { AuthApi } from '../api/auth.api';
import type { PasswordResetApp } from '../api/models/identity';
import { VerificationSettingsService } from '../core/auth/verification-settings';
import { ApiError } from '../core/http/api-error';
import { AuthFrame } from '../ui/auth-frame/auth-frame';
import { Icon } from '../ui/icon/icon';
import { normalizeIdentifier } from './phone';

const RESEND_AFTER_SECONDS = 60;

/**
 * "¿Olvidaste tu contraseña?": asks for the email or phone and sends a link to choose a new password.
 * The API answers the same whether or not the account exists, so the screen does too. Used by both apps.
 */
@Component({
  selector: 'fi-forgot-password-page',
  imports: [ReactiveFormsModule, RouterLink, AuthFrame, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './forgot-password.page.html',
  styleUrls: ['./auth-pages.scss', './password-pages.scss'],
})
export class ForgotPasswordPage implements OnInit {
  private readonly authApi = inject(AuthApi);
  private readonly verification = inject(VerificationSettingsService);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  /** ?cuenta=…: what the user had typed on the sign-in screen. */
  readonly cuenta = input<string>();
  /** Route data: which app the emailed link opens. */
  readonly app = input<PasswordResetApp>('player');
  /** Route data: "Club" in the club panel. */
  readonly brandSuffix = input<string | undefined>(undefined);

  protected readonly identifier = new FormControl('', { nonNullable: true, validators: [Validators.required] });
  protected readonly form = new FormGroup({ identifier: this.identifier });
  protected readonly submitted = signal(false);
  protected readonly sending = signal(false);
  protected readonly formError = signal<string | null>(null);
  /** Set once the request went through: the screen switches to "check your email". */
  protected readonly sentTo = signal<string | null>(null);
  protected readonly resendIn = signal(0);
  protected readonly resentNotice = signal(false);

  private timer: ReturnType<typeof setInterval> | undefined;

  constructor() {
    inject(DestroyRef).onDestroy(() => clearInterval(this.timer));
    void this.verification.load();
  }

  ngOnInit(): void {
    const account = this.cuenta();
    if (account) this.identifier.setValue(account);
  }

  protected fieldError(): string | null {
    if (!this.identifier.invalid || !(this.identifier.touched || this.submitted())) return null;
    return 'Ingresá el email o el celular de tu cuenta.';
  }

  /**
   * Where the link goes, as the API decides: SMS only for a phone with an SMS provider (and verified); otherwise the
   * account's email, even when they typed their phone.
   */
  protected bySms(destination: string): boolean {
    return !this.isEmail(destination) && (this.verification.settings()?.phoneVerificationAvailable ?? false);
  }

  protected isEmail(value: string | null): boolean {
    return !!value?.includes('@');
  }

  protected async submit(): Promise<void> {
    if (this.sending()) return;
    this.submitted.set(true);
    this.formError.set(null);
    if (this.identifier.invalid) {
      this.identifier.markAsTouched();
      setTimeout(() => this.host.nativeElement.querySelector<HTMLElement>('#identifier')?.focus());
      return;
    }
    if (await this.send()) {
      this.sentTo.set(this.identifier.value.trim());
      setTimeout(() => this.host.nativeElement.querySelector<HTMLElement>('h1')?.focus());
    }
  }

  protected async resend(): Promise<void> {
    if (this.resendIn() > 0 || this.sending()) return;
    this.resentNotice.set(false);
    if (await this.send()) this.resentNotice.set(true);
  }

  /** Back to the form, to try another email or phone. */
  protected changeAccount(): void {
    this.sentTo.set(null);
    this.resentNotice.set(false);
    this.formError.set(null);
    setTimeout(() => this.host.nativeElement.querySelector<HTMLElement>('#identifier')?.focus());
  }

  private async send(): Promise<boolean> {
    this.sending.set(true);
    try {
      await firstValueFrom(
        this.authApi.forgotPassword({ identifier: normalizeIdentifier(this.identifier.value), app: this.app() }),
      );
      this.countdown(RESEND_AFTER_SECONDS);
      return true;
    } catch (error) {
      this.formError.set(ApiError.from(error).message);
      return false;
    } finally {
      this.sending.set(false);
    }
  }

  private countdown(seconds: number): void {
    clearInterval(this.timer);
    this.resendIn.set(seconds);
    this.timer = setInterval(() => {
      this.resendIn.update((s) => Math.max(0, s - 1));
      if (this.resendIn() === 0) clearInterval(this.timer);
    }, 1000);
  }
}
