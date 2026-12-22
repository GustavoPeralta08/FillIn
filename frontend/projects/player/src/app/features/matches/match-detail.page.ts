import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  input,
  signal,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import {
  ApiError,
  AuthService,
  BookingsApi,
  cordobaDateOf,
  formatArs,
  formatDayLong,
  formatTime,
  Icon,
  initials,
  MatchesApi,
  MediaUrlPipe,
  padelCategoryInfo,
  PaymentsApi,
  ProfileStore,
} from '@fillin/shared';
import { TurnSummary } from '../clubs/turn-summary';
import { AliasCard } from '../payments/alias-card';

/** While Mercado Pago confirms a payment the player just made. */
const CONFIRMING_POLL_MS = 3_000;

/**
 * One open match: who plays, what's free and what each one pays. Joining takes a slot; then the
 * player pays their share with Mercado Pago (split) or transfers it to the organizer (alias).
 * Mercado Pago sends players back through /pago, which forwards here with ?pago=<paymentId>.
 */
@Component({
  selector: 'fi-match-detail-page',
  imports: [AliasCard, Icon, MediaUrlPipe, RouterLink, TurnSummary],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './match-detail.page.html',
  styleUrl: './match-detail.page.scss',
})
export class MatchDetailPage {
  private readonly api = inject(MatchesApi);
  private readonly bookings = inject(BookingsApi);
  private readonly payments = inject(PaymentsApi);
  private readonly router = inject(Router);
  protected readonly auth = inject(AuthService);
  private readonly profile = inject(ProfileStore);

  readonly id = input.required<string>();
  /** Present when coming back from Mercado Pago. */
  readonly pago = input<string>();

  protected readonly match = rxResource({
    // Signing in changes what the API says (can I join, my slot).
    params: () => ({ id: this.id(), signedIn: this.auth.isAuthenticated() }),
    stream: ({ params }) => this.api.get(params.id),
  });
  protected readonly m = computed(() => (this.match.hasValue() ? this.match.value() : null));

  protected readonly notFound = computed(() => {
    const error = this.match.error();
    return !!error && ApiError.from(error).status === 404;
  });

  protected readonly joining = signal(false);
  protected readonly paying = signal(false);
  protected readonly claiming = signal(false);
  protected readonly actionError = signal<string | null>(null);
  protected readonly announcement = signal('');

  protected readonly category = computed(() => padelCategoryInfo(this.m()?.category));
  protected readonly myCategory = computed(() => padelCategoryInfo(this.profile.padelCategory()));
  protected readonly organizer = computed(
    () => this.m()?.players.find((p) => p.isOrganizer) ?? null,
  );
  protected readonly joiners = computed(
    () => this.m()?.players.filter((p) => !p.isOrganizer) ?? [],
  );
  /** The organizer's own guests: they fill seats but aren't in the app. */
  protected readonly guests = computed(() =>
    Array.from({ length: Math.max(0, (this.m()?.organizerBrings ?? 1) - 1) }),
  );
  protected readonly freeSeats = computed(() => Array.from({ length: this.m()?.freeSlots ?? 0 }));
  protected readonly taken = computed(() => {
    const m = this.m();
    return m ? m.totalSlots - m.freeSlots : 0;
  });

  protected readonly isIn = computed(() => this.m()?.joinState === 'joined');
  protected readonly myStatus = computed(() => this.m()?.me?.paymentStatus ?? null);
  protected readonly confirmingPayment = computed(
    () =>
      !!this.pago() &&
      this.isIn() &&
      this.m()?.paymentMode === 'split' &&
      this.myStatus() !== 'paid',
  );

  protected readonly deadline = computed(() => {
    const m = this.m();
    if (!m) return '';
    const day = formatDayLong(cordobaDateOf(m.fillDeadline)).toLowerCase();
    return `${day} a las ${formatTime(m.fillDeadline)}`;
  });

  protected readonly loginParams = computed(() => ({ volver: this.router.url }));
  protected readonly categoryParams = computed(() => ({ volver: `/partidos/${this.id()}` }));

  constructor() {
    if (this.auth.isAuthenticated()) this.profile.load().catch(() => undefined);

    // Back from Mercado Pago: re-read until the payment shows up.
    const destroyRef = inject(DestroyRef);
    let timer: ReturnType<typeof setInterval> | undefined;
    destroyRef.onDestroy(() => clearInterval(timer));
    effect(() => {
      clearInterval(timer);
      if (this.confirmingPayment())
        timer = setInterval(() => this.match.reload(), CONFIRMING_POLL_MS);
    });

    let wasPaid = false;
    effect(() => {
      const paid = this.myStatus() === 'paid';
      if (paid && !wasPaid && this.pago())
        this.announcement.set('Tu pago quedó registrado. ¡Nos vemos en la cancha!');
      wasPaid = paid;
    });
  }

  /** Takes a slot; in split mode goes straight on to pay the share. */
  protected async join(): Promise<void> {
    const m = this.m();
    if (!m || this.joining()) return;
    this.joining.set(true);
    this.actionError.set(null);
    try {
      await firstValueFrom(this.api.join(m.id));
      this.announcement.set('¡Listo, tenés tu lugar!');
      if (m.paymentMode === 'split') {
        await this.pay();
        return;
      }
      this.match.reload();
    } catch (error) {
      this.actionError.set(ApiError.from(error).message);
      this.match.reload();
    } finally {
      this.joining.set(false);
    }
  }

  protected async pay(): Promise<void> {
    const m = this.m();
    if (!m || this.paying()) return;
    this.paying.set(true);
    this.actionError.set(null);
    try {
      const checkout = await firstValueFrom(this.payments.checkout({ bookingId: m.id }));
      // Mercado Pago's own page (sandbox while testing): card data never goes through FillIn.
      // TODO(native): open it with the Capacitor Browser plugin instead of leaving the app.
      window.location.assign(checkout.checkoutUrl);
    } catch (error) {
      this.actionError.set(ApiError.from(error).message);
      this.paying.set(false);
      this.match.reload();
    }
  }

  protected async claim(): Promise<void> {
    const m = this.m();
    if (!m || this.claiming()) return;
    this.claiming.set(true);
    this.actionError.set(null);
    try {
      await firstValueFrom(this.bookings.claimPaid(m.id));
      this.match.reload();
    } catch (error) {
      this.actionError.set(ApiError.from(error).message);
    } finally {
      this.claiming.set(false);
    }
  }

  /** Ends a sentence with a name: short names ("Ana P.") already carry the period. */
  protected sentence(name: string | undefined): string {
    const text = name ?? 'quien organiza';
    return text.endsWith('.') ? text : `${text}.`;
  }

  protected readonly formatArs = formatArs;
  protected readonly initials = initials;
}
