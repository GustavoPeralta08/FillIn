import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiError, AuthService, Brand, ClubsApi, Icon, ThemeSwitcher, type ClubResponse, type CourtResponse } from '@fillin/shared';
import { ClubStore } from '../../core/club.store';
import { ClubStatus } from '../clubs/club-status';
import { ClubStep } from './club-step';
import { CourtsStep } from './courts-step';

type Step = 'loading' | 'error' | 'club' | 'courts' | 'done';

const STEPS = [
  { key: 'account', label: 'Tu cuenta' },
  { key: 'club', label: 'Datos del club' },
  { key: 'courts', label: 'Canchas' },
  { key: 'done', label: 'Revisión' },
] as const;

/**
 * The club sign-up after the admin's account exists: club data, its courts, then the "pending"
 * status until FillIn verifies it. Coming back later resumes where it was left.
 */
@Component({
  selector: 'fi-onboarding-page',
  imports: [Brand, ClubStatus, ClubStep, CourtsStep, Icon, ThemeSwitcher],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './onboarding.page.html',
  styleUrl: './onboarding.page.scss',
})
export class OnboardingPage {
  private readonly api = inject(ClubsApi);
  private readonly store = inject(ClubStore);
  private readonly router = inject(Router);
  protected readonly auth = inject(AuthService);

  protected readonly steps = STEPS;
  protected readonly step = signal<Step>('loading');
  protected readonly loadError = signal<string | null>(null);
  protected readonly club = signal<ClubResponse | null>(null);
  protected readonly courtCount = signal<number | null>(null);

  /** Index in the stepper (the account is always done here). */
  protected readonly current = computed(() => {
    switch (this.step()) {
      case 'courts':
        return 2;
      case 'done':
        return 3;
      default:
        return 1;
    }
  });

  constructor() {
    void this.load();
  }

  protected async load(): Promise<void> {
    this.step.set('loading');
    this.loadError.set(null);
    try {
      const club = await this.store.load(true);
      this.club.set(club);
      if (!club) {
        this.step.set('club');
        return;
      }
      if (club.status === 'verified') {
        // Nothing left to sign up: courts are managed from the panel.
        await this.router.navigateByUrl('/', { replaceUrl: true });
        return;
      }
      const courts = await firstValueFrom(this.api.courts(club.id));
      this.courtCount.set(courts.length);
      this.step.set('courts');
    } catch (error) {
      this.loadError.set(ApiError.from(error).message);
      this.step.set('error');
    }
  }

  protected clubSaved(club: ClubResponse): void {
    this.club.set(club);
    this.store.set(club);
    this.step.set('courts');
  }

  /** The dev shortcut approved the club on the last step. */
  protected clubChanged(club: ClubResponse): void {
    this.club.set(club);
    this.store.set(club);
  }

  protected finished(courts: readonly CourtResponse[]): void {
    this.courtCount.set(courts.length);
    this.step.set('done');
    window.scrollTo({ top: 0 });
  }

  protected async openPanel(): Promise<void> {
    await this.router.navigateByUrl('/');
  }
}
