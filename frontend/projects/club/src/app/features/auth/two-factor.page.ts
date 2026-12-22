import { ChangeDetectionStrategy, Component, ElementRef, inject, isDevMode, signal, viewChild } from '@angular/core';
import { DomSanitizer, type SafeHtml } from '@angular/platform-browser';
import { NgTemplateOutlet } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { ApiError, AuthFrame, AuthService, Icon, OtpInput, injectPostSignIn } from '@fillin/shared';
import { PendingTwoFactorStore } from './pending-two-factor';

/**
 * enroll: first sign-in of a club account, set up the authenticator app (key + first code).
 * recovery: 2FA is on and the session started; show the recovery codes once.
 * code: 2FA already on, type the current code (or a recovery code).
 */
type Stage = 'loading' | 'enroll' | 'recovery' | 'code';

/** The challenge expired or was used: only signing in again helps. */
const EXPIRED = 'two_factor_challenge_invalid';

/**
 * Second step of the club sign-in. The API asks for it (HTTP 202) for every club_admin: with setupRequired the
 * account must enable 2FA first; afterwards every sign-in needs the code. In a dev build a shortcut skips it
 * (the API only offers that endpoint in Development).
 */
@Component({
  selector: 'fi-two-factor-page',
  imports: [NgTemplateOutlet, FormsModule, AuthFrame, Icon, OtpInput],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './two-factor.page.html',
  styleUrls: ['../../../../../shared/src/auth/auth-pages.scss', './two-factor.page.scss'],
})
export class TwoFactorPage {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly pending = inject(PendingTwoFactorStore);
  private readonly postSignIn = injectPostSignIn();
  private readonly otp = viewChild(OtpInput);

  protected readonly devMode = isDevMode();
  protected readonly stage = signal<Stage>('loading');
  protected readonly busy = signal(false);
  protected readonly code = signal('');
  protected readonly error = signal<{ code: string; message: string } | null>(null);
  protected readonly sharedKey = signal('');
  protected readonly otpAuthUri = signal('');
  /** The otpauth URI as an SVG QR code (null while it renders, or if it couldn't). */
  protected readonly qrSvg = signal<SafeHtml | null>(null);
  private readonly sanitizer = inject(DomSanitizer);
  protected readonly recoveryCodes = signal<readonly string[]>([]);
  protected readonly useRecoveryCode = signal(false);
  protected readonly recoveryCodeInput = signal('');
  protected readonly copied = signal<'key' | 'codes' | null>(null);

  private readonly volver = this.pending.current()?.volver;

  constructor() {
    const pending = this.pending.current();
    if (!pending) {
      // Reloaded or opened directly: there is no password step to continue.
      void this.router.navigateByUrl('/ingresar', { replaceUrl: true });
      return;
    }
    if (pending.challenge.setupRequired) void this.startEnrollment();
    else this.stage.set('code');
  }

  protected get expired(): boolean {
    return this.error()?.code === EXPIRED;
  }

  /** Asks the API for a new authenticator secret (bound to this login's challenge). */
  protected async startEnrollment(): Promise<void> {
    this.stage.set('loading');
    this.error.set(null);
    try {
      const setup = await this.auth.setUpTwoFactor(this.token());
      this.sharedKey.set(setup.sharedKey);
      this.otpAuthUri.set(setup.otpAuthUri);
      void this.renderQr(setup.otpAuthUri);
    } catch (error) {
      this.fail(error);
    }
    this.stage.set('enroll');
  }

  /** Enrollment: the first code proves the app works; the API turns 2FA on and starts the session. */
  protected async enable(code: string): Promise<void> {
    if (code.length !== 6 || this.busy()) return;
    await this.run(async () => {
      const enabled = await this.auth.enableTwoFactor(code, this.token());
      this.recoveryCodes.set(enabled.recoveryCodes);
      this.pending.current.set(null);
      this.stage.set('recovery');
    });
  }

  protected async verify(code: string): Promise<void> {
    if (this.busy()) return;
    const recovery = this.useRecoveryCode();
    if (!recovery && code.length !== 6) return;
    if (recovery && !code.trim()) {
      this.error.set({ code: 'empty', message: 'Ingresá uno de tus códigos de recuperación.' });
      return;
    }
    await this.run(async () => {
      await this.auth.completeTwoFactorLogin(this.token(), code.trim(), recovery);
      await this.finish();
    });
  }

  protected async skip(): Promise<void> {
    if (this.busy()) return;
    await this.run(async () => {
      await this.auth.skipTwoFactorInDevelopment(this.token());
      await this.finish();
    });
  }

  protected toggleRecovery(): void {
    this.useRecoveryCode.update((on) => !on);
    this.error.set(null);
    this.code.set('');
    this.recoveryCodeInput.set('');
    setTimeout(() =>
      this.useRecoveryCode()
        ? this.host.nativeElement.querySelector<HTMLElement>('#recovery-code')?.focus()
        : this.otp()?.focus(),
    );
  }

  protected async copy(what: 'key' | 'codes'): Promise<void> {
    const text = what === 'key' ? this.sharedKey().replace(/\s/g, '') : this.recoveryCodes().join('\n');
    try {
      await navigator.clipboard.writeText(text);
      this.copied.set(what);
      setTimeout(() => this.copied.set(null), 2000);
    } catch {
      // Clipboard blocked: the text stays on screen to copy by hand.
    }
  }

  protected async finish(): Promise<void> {
    this.pending.current.set(null);
    await this.postSignIn(this.volver);
  }

  protected async startOver(): Promise<void> {
    this.pending.current.set(null);
    await this.router.navigateByUrl('/ingresar', { replaceUrl: true });
  }

  /**
   * Draws the QR with the `qrcode` package (loaded only on this screen). Its colors are swapped for
   * currentColor / transparent so the --color-qr-* tokens paint it. The SVG is ours, built from the API's URI.
   */
  private async renderQr(uri: string): Promise<void> {
    this.qrSvg.set(null);
    try {
      const { toString } = await import('qrcode');
      const svg = await toString(uri, {
        type: 'svg',
        errorCorrectionLevel: 'M',
        margin: 0,
        color: { dark: '#000000ff', light: '#ffffff00' },
      });
      const themed = svg
        .replaceAll('#000000', 'currentColor')
        .replace('<svg ', '<svg role="img" aria-label="Código QR para agregar FillIn a tu app de autenticación" ');
      this.qrSvg.set(this.sanitizer.bypassSecurityTrustHtml(themed));
    } catch {
      // No QR: the key and the "open in the app" link still work.
    }
  }

  private token(): string {
    return this.pending.current()?.challenge.challengeToken ?? '';
  }

  private async run(action: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await action();
    } catch (error) {
      this.fail(error);
      this.otp()?.shake();
      this.otp()?.clear();
    } finally {
      this.busy.set(false);
    }
  }

  private fail(error: unknown): void {
    const apiError = ApiError.from(error);
    // The API's text speaks of the app's code; a recovery code needs its own wording.
    const message =
      apiError.code === 'invalid_two_factor_code' && this.useRecoveryCode()
        ? 'Ese código de recuperación no es válido o ya se usó.'
        : apiError.message;
    this.error.set({ code: apiError.code, message });
  }
}
