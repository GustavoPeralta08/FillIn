import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, input, signal, viewChild } from '@angular/core';
import { Router } from '@angular/router';
import { AuthApi } from '../api/auth.api';
import type { OtpChannel } from '../api/models/identity';
import { ProfileApi } from '../api/profile.api';
import { AuthService } from '../core/auth/auth.service';
import { VerificationSettingsService } from '../core/auth/verification-settings';
import { ApiError } from '../core/http/api-error';
import { AuthFrame } from '../ui/auth-frame/auth-frame';
import { Icon } from '../ui/icon/icon';
import { OtpInput } from '../ui/otp-input/otp-input';
import { firstValueFrom } from 'rxjs';
import { formatPhone } from './phone';

interface Step {
  readonly channel: OtpChannel;
  readonly destination: string;
}

type Status = 'loading' | 'ready' | 'verifying' | 'verified';

const SUCCESS_PAUSE_MS = 900;

/**
 * After sign-up: enter the 6-digit code sent to the email, then the phone's (SMS) only where that step is required
 * (Verification:RequirePhone with an SMS provider). Without it the phone stays optional and never blocks: the step
 * is left out, skipped if the API answers sms_unavailable, and a phone step that isn't required can be skipped.
 * When everything is verified, continues to `next` (route data), or `?volver=`. Used by both apps.
 */
@Component({
  selector: 'fi-verify-page',
  imports: [AuthFrame, Icon, OtpInput],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './verify.page.html',
  styleUrls: ['./auth-pages.scss', './verify.page.scss'],
})
export class VerifyPage {
  private readonly authApi = inject(AuthApi);
  private readonly profiles = inject(ProfileApi);
  private readonly router = inject(Router);
  private readonly verification = inject(VerificationSettingsService);
  protected readonly auth = inject(AuthService);

  /** ?volver=…: where to go afterwards when this isn't a fresh sign-up (e.g. after login). */
  readonly volver = input<string>();
  /** ?canal=celular: the user asked to verify their phone (from the profile), even where it isn't required. */
  readonly canal = input<string>();
  /** Route data: where a fresh sign-up continues (player: category onboarding; club: club sign-up). */
  readonly next = input('/');
  /** Route data: "Club" in the club panel. */
  readonly brandSuffix = input<string | undefined>(undefined);

  private readonly otp = viewChild(OtpInput);

  protected readonly steps = signal<readonly Step[]>([]);
  protected readonly stepIndex = signal(0);
  protected readonly step = computed(() => this.steps()[this.stepIndex()] ?? null);
  private readonly phoneRequired = signal(false);
  /** A phone step the user chose (from the profile) but doesn't have to finish. */
  protected readonly canSkip = computed(() => this.step()?.channel === 'phone' && !this.phoneRequired());
  protected readonly status = signal<Status>('loading');
  protected readonly code = signal('');
  protected readonly error = signal<{ code: string; message: string } | null>(null);
  protected readonly loadError = signal<string | null>(null);
  protected readonly resendIn = signal(0);
  protected readonly resending = signal(false);
  protected readonly resentNotice = signal(false);

  /** Codes that can't be retried: the user needs a new one. */
  protected readonly needsNewCode = computed(() =>
    ['otp_expired', 'otp_too_many_attempts'].includes(this.error()?.code ?? ''),
  );

  private timer: ReturnType<typeof setInterval> | undefined;

  constructor() {
    inject(DestroyRef).onDestroy(() => clearInterval(this.timer));
    void this.load();
  }

  protected async load(): Promise<void> {
    this.status.set('loading');
    this.loadError.set(null);
    try {
      const [profile, settings] = await Promise.all([firstValueFrom(this.profiles.get()), this.verification.load(true)]);
      this.phoneRequired.set(settings.phoneVerificationRequired);
      const steps: Step[] = [];
      if (profile.email && !profile.emailVerified) steps.push({ channel: 'email', destination: profile.email });
      const wantsPhone =
        settings.phoneVerificationRequired || (settings.phoneVerificationAvailable && this.canal() === 'celular');
      if (wantsPhone && profile.phone && !profile.phoneVerified) {
        steps.push({ channel: 'phone', destination: formatPhone(profile.phone) });
      }
      this.steps.set(steps);
      if (steps.length === 0) {
        await this.finish();
        return;
      }
      await this.startStep(0);
    } catch (error) {
      this.loadError.set(ApiError.from(error).message);
    }
  }

  protected async verify(code: string): Promise<void> {
    const step = this.step();
    if (!step || code.length !== 6 || this.status() !== 'ready') return;

    this.status.set('verifying');
    this.error.set(null);
    this.resentNotice.set(false);
    try {
      await firstValueFrom(this.authApi.verifyOtp({ channel: step.channel, code }));
      this.status.set('verified');
      await new Promise((resolve) => setTimeout(resolve, SUCCESS_PAUSE_MS));
      if (this.stepIndex() + 1 < this.steps().length) {
        await this.startStep(this.stepIndex() + 1);
      } else {
        await this.finish();
      }
    } catch (error) {
      const apiError = ApiError.from(error);
      if (apiError.code === 'otp_already_verified' || apiError.code === 'sms_unavailable') {
        await this.skipStep();
        return;
      }
      this.error.set({ code: apiError.code, message: apiError.message });
      this.status.set('ready');
      this.otp()?.shake();
      this.otp()?.clear();
    }
  }

  protected async resend(): Promise<void> {
    if (this.resendIn() > 0 || this.resending()) return;
    this.resending.set(true);
    this.error.set(null);
    const sent = await this.requestCode();
    this.resending.set(false);
    if (sent) {
      this.resentNotice.set(true);
      this.otp()?.clear();
    }
  }

  protected formatSeconds(total: number): string {
    return `${Math.floor(total / 60)}:${String(total % 60).padStart(2, '0')}`;
  }

  private async startStep(index: number): Promise<void> {
    this.stepIndex.set(index);
    this.code.set('');
    this.error.set(null);
    this.resentNotice.set(false);
    this.status.set('loading');
    await this.requestCode();
    if (this.status() === 'loading') this.status.set('ready');
    this.otp()?.focus();
  }

  /** Asks the API to send a code. Returns true if a new code is on its way. */
  private async requestCode(): Promise<boolean> {
    const step = this.step();
    if (!step) return false;
    try {
      const sent = await firstValueFrom(this.authApi.requestOtp({ channel: step.channel }));
      this.countdown(sent.resendAfterSeconds);
      return true;
    } catch (error) {
      const apiError = ApiError.from(error);
      switch (apiError.code) {
        case 'otp_cooldown': {
          // A code was sent a moment ago (e.g. the page was reloaded): that one is still valid.
          const wait = Number(apiError.problem?.['retryAfterSeconds'] ?? 60);
          this.countdown(Number.isFinite(wait) ? wait : 60);
          return false;
        }
        case 'otp_already_verified':
        case 'otp_no_destination':
        case 'sms_unavailable':
          await this.skipStep();
          return false;
        default:
          this.error.set({ code: apiError.code, message: apiError.message });
          return false;
      }
    }
  }

  /** "Omitir por ahora": leave the phone unverified and go on. */
  protected async skip(): Promise<void> {
    if (!this.canSkip() || this.status() === 'verifying') return;
    await this.skipStep();
  }

  private async skipStep(): Promise<void> {
    if (this.stepIndex() + 1 < this.steps().length) await this.startStep(this.stepIndex() + 1);
    else await this.finish();
  }

  private async finish(): Promise<void> {
    const back = this.volver();
    const target = back?.startsWith('/') && !back.startsWith('//') ? back : this.next();
    await this.router.navigateByUrl(target, { replaceUrl: true });
  }

  private countdown(seconds: number): void {
    clearInterval(this.timer);
    this.resendIn.set(Math.max(0, Math.ceil(seconds)));
    this.timer = setInterval(() => {
      this.resendIn.update((s) => Math.max(0, s - 1));
      if (this.resendIn() === 0) clearInterval(this.timer);
    }, 1000);
  }
}
