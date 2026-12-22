import { ChangeDetectionStrategy, Component, ElementRef, computed, inject, input, signal } from '@angular/core';
import { Router } from '@angular/router';
import {
  ApiError,
  Brand,
  Icon,
  PADEL_CATEGORIES,
  ProfileStore,
  isValidPaymentAlias,
  type PadelCategory,
} from '@fillin/shared';

const SUCCESS_PAUSE_MS = 650;

/**
 * Right after sign-up (and from "choose your category" prompts): pick the padel category and,
 * optionally, the payment alias for matches paid by alias.
 */
@Component({
  selector: 'fi-category-onboarding-page',
  imports: [Brand, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './category-onboarding.page.html',
  styleUrl: './category-onboarding.page.scss',
})
export class CategoryOnboardingPage {
  private readonly store = inject(ProfileStore);
  private readonly router = inject(Router);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  /** ?volver=/partidos: where to continue afterwards. */
  readonly volver = input<string>();

  protected readonly categories = PADEL_CATEGORIES;
  protected readonly selected = signal<PadelCategory | null>(null);
  protected readonly alias = signal('');
  protected readonly aliasTouched = signal(false);
  protected readonly categoryError = signal<string | null>(null);
  protected readonly aliasServerError = signal<string | null>(null);
  protected readonly formError = signal<string | null>(null);
  protected readonly saving = signal(false);
  protected readonly saved = signal(false);

  protected readonly aliasError = computed(() => {
    if (this.aliasServerError()) return this.aliasServerError();
    const alias = this.alias().trim();
    if (!alias || !this.aliasTouched() || isValidPaymentAlias(alias)) return null;
    return 'Revisá el alias: entre 6 y 20 letras, números, puntos o guiones (por ejemplo ana.perez.mp), o un CBU/CVU de 22 números.';
  });

  constructor() {
    // Coming back to change it: start from what's saved.
    this.store.load().then(
      (profile) => {
        if (profile.padelCategory && !this.selected()) this.selected.set(profile.padelCategory);
        if (profile.paymentAlias && !this.alias()) this.alias.set(profile.paymentAlias);
      },
      () => undefined, // Not blocking: they can still choose and save.
    );
  }

  protected select(category: PadelCategory): void {
    this.selected.set(category);
    this.categoryError.set(null);
    this.formError.set(null);
  }

  protected onAliasInput(value: string): void {
    this.alias.set(value);
    this.aliasServerError.set(null);
    this.formError.set(null);
  }

  protected async save(): Promise<void> {
    if (this.saving() || this.saved()) return;
    this.formError.set(null);
    this.aliasTouched.set(true);

    const category = this.selected();
    if (!category) {
      this.categoryError.set('Elegí tu categoría para seguir, o tocá «Ahora no».');
      this.focus('input[name="category"]');
      return;
    }
    if (this.aliasError()) {
      this.focus('#alias');
      return;
    }

    const alias = this.alias().trim() || null;
    this.saving.set(true);
    try {
      const current = this.store.profile();
      if (current?.padelCategory !== category) await this.store.setPadelCategory(category);
      if ((current?.paymentAlias ?? null) !== alias) await this.store.setPaymentAlias(alias);

      this.saved.set(true);
      await new Promise((resolve) => setTimeout(resolve, SUCCESS_PAUSE_MS));
      await this.continue();
    } catch (error) {
      const apiError = ApiError.from(error);
      if (apiError.code === 'invalid_payment_alias') {
        this.aliasServerError.set(apiError.message);
        this.focus('#alias');
      } else {
        this.formError.set(apiError.message);
      }
    } finally {
      this.saving.set(false);
    }
  }

  protected async continue(): Promise<void> {
    const back = this.volver();
    const target = back?.startsWith('/') && !back.startsWith('//') ? back : '/';
    await this.router.navigateByUrl(target, { replaceUrl: true });
  }

  protected levels(level: number): boolean[] {
    return Array.from({ length: 6 }, (_, i) => i < level);
  }

  private focus(selector: string): void {
    setTimeout(() => this.host.nativeElement.querySelector<HTMLElement>(selector)?.focus());
  }
}
