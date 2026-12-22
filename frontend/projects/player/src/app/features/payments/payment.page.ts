import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import {
  ApiError,
  BookingsApi,
  ExternalBrowser,
  Icon,
  PaymentsApi,
  cordobaDateOf,
  formatArs,
  formatDayLong,
  formatTime,
  sportLabel,
  todayInCordoba,
  type BookingPaymentResponse,
  type PaymentAvailabilityResponse,
  type PaymentPlayer,
} from '@fillin/shared';
import { TurnSummary } from '../clubs/turn-summary';
import { AliasCard } from './alias-card';
import { HoldTimer } from './hold-timer';
import { InviteCard } from './invite-card';
import { PlanPicker, type PlanChange } from './plan-picker';
import { PlayersList } from './players-list';

/** How often statuses are re-read while the screen is visible ("live" without sockets). */
const POLL_MS = 5_000;
/** Faster while Mercado Pago confirms a payment the player just made. */
const CONFIRMING_POLL_MS = 3_000;

type View = 'loading' | 'error' | 'not_found' | 'expired' | 'active';

/**
 * Pay a booking: the organizer picks full, split or alias and between how many players; each one
 * sees what they owe and pays with Mercado Pago (full/split) or transfers to the organizer's alias.
 * Mercado Pago also sends players back here (?bookingId=…&paymentId=…).
 */
@Component({
  selector: 'fi-payment-page',
  imports: [AliasCard, HoldTimer, Icon, InviteCard, PlanPicker, PlayersList, RouterLink, TurnSummary],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './payment.page.html',
  styleUrl: './payment.page.scss',
})
export class PaymentPage {
  private readonly bookings = inject(BookingsApi);
  private readonly payments = inject(PaymentsApi);
  private readonly router = inject(Router);
  private readonly browser = inject(ExternalBrowser);

  readonly bookingId = input<string>();
  /** Present when coming back from Mercado Pago. */
  readonly paymentId = input<string>();
  /** How the checkout ended, from the back_url used: ok, error or pendiente. */
  readonly resultado = input<string>();

  protected readonly data = signal<BookingPaymentResponse | null>(null);
  /** Null until known: then the button stays on and the API answers if payments are off. */
  protected readonly availability = signal<PaymentAvailabilityResponse | null>(null);
  protected readonly onlineOff = computed(() => this.availability()?.online === false);
  private readonly loadState = signal<'loading' | 'ready' | 'error' | 'not_found'>('loading');
  private readonly now = signal(Date.now());

  protected readonly paying = signal(false);
  protected readonly payError = signal<string | null>(null);
  protected readonly savingPlan = signal(false);
  protected readonly planError = signal<ApiError | null>(null);
  protected readonly claiming = signal(false);
  protected readonly confirmingId = signal<string | null>(null);
  protected readonly actionError = signal<string | null>(null);
  protected readonly announcement = signal('');

  protected readonly booking = computed(() => this.data()?.booking ?? null);
  protected readonly me = computed(() => this.data()?.participants.find((p) => p.isMe) ?? null);
  protected readonly organizer = computed(() => this.data()?.participants.find((p) => p.isOrganizer) ?? null);
  protected readonly mode = computed(() => this.booking()?.paymentMode ?? 'full');

  protected readonly remainingMs = computed(() => {
    const expiresAt = this.booking()?.holdExpiresAt;
    return expiresAt ? Date.parse(expiresAt) - this.now() : 0;
  });

  protected readonly view = computed<View>(() => {
    const state = this.loadState();
    if (state !== 'ready') return state;
    const booking = this.booking()!;
    if (booking.status === 'cancelled' || (booking.status === 'held' && this.remainingMs() <= 0)) return 'expired';
    return 'active';
  });

  /** Mercado Pago sent the player back after a rejected or cancelled payment. */
  protected readonly paymentFailed = computed(
    () => this.resultado() === 'error' && this.view() === 'active' && this.me()?.paymentStatus !== 'paid',
  );

  protected readonly held = computed(() => this.booking()?.status === 'held');
  protected readonly confirmed = computed(() => this.booking()?.status === 'confirmed');
  /** Back from Mercado Pago and my payment isn't reflected yet. */
  protected readonly confirmingPayment = computed(
    () => !!this.paymentId() && this.view() === 'active' && !!this.data()?.myCharge && this.me()?.paymentStatus !== 'paid',
  );

  protected readonly holdMessage = computed(() => {
    const expiresAt = this.booking()?.holdExpiresAt;
    if (!expiresAt) return '';
    const what = this.mode() === 'split' ? 'tu parte' : 'la cancha';
    return `Pagá ${what} antes de las ${formatTime(expiresAt)} o el turno se libera.`;
  });

  protected readonly payLabel = computed(() => {
    const charge = this.data()?.myCharge;
    if (!charge) return '';
    const amount = formatArs(charge.amount);
    switch (charge.kind) {
      case 'share':
        return `Pagar mi parte · ${amount}`;
      case 'remainder':
        return `Pagar lo que falta · ${amount}`;
      default:
        return `Pagar ${amount} con Mercado Pago`;
    }
  });

  protected readonly splitNote = computed(() => {
    const d = this.data();
    if (!d?.splitDeadline || d.remainder === null) return null;
    const deadline = `${formatDayLong(cordobaDateOf(d.splitDeadline)).toLowerCase()} a las ${formatTime(d.splitDeadline)}`;
    if (d.remainder <= 0) return { tone: 'done', text: 'Ya está cubierto el total de la cancha.' };
    if (!d.isOrganizer) return { tone: 'info', text: `Podés pagar tu parte hasta ${deadline}.` };
    return {
      tone: 'info',
      text: `Faltan ${formatArs(d.remainder)}. Los demás pueden pagar hasta ${deadline}; después, lo que falte lo pagás vos.`,
    };
  });

  protected readonly searchParams = computed(() => {
    const d = this.data();
    if (!d) return {};
    const date = cordobaDateOf(d.booking.startsAt);
    return { dia: date !== todayInCordoba() ? date : null, deporte: d.court.sport === 'football' ? 'futbol' : null };
  });

  protected readonly aliasLink = computed(() => ({
    volver: `/pago?bookingId=${this.bookingId() ?? ''}`,
  }));

  constructor() {
    firstValueFrom(this.payments.availability())
      .then((a) => this.availability.set(a))
      .catch(() => undefined);
    const destroyRef = inject(DestroyRef);
    const tick = setInterval(() => this.now.set(Date.now()), 1000);
    destroyRef.onDestroy(() => clearInterval(tick));

    effect(() => {
      const id = this.bookingId();
      untracked(() => void this.load(id));
    });

    // "Real time": re-read while visible; pause in the background and catch up when back.
    effect((onCleanup) => {
      if (this.view() !== 'active') return;
      const every = this.confirmingPayment() ? CONFIRMING_POLL_MS : POLL_MS;
      const timer = setInterval(() => {
        if (document.visibilityState === 'visible') void this.load(this.bookingId(), true);
      }, every);
      const onVisible = () => document.visibilityState === 'visible' && void this.load(this.bookingId(), true);
      document.addEventListener('visibilitychange', onVisible);
      onCleanup(() => {
        clearInterval(timer);
        document.removeEventListener('visibilitychange', onVisible);
      });
    });

    // When the hold runs out, read once more: a payment approved at the last second confirms it.
    let rechecked = false;
    effect(() => {
      if (this.held() && this.loadState() === 'ready' && this.remainingMs() <= 0 && !rechecked) {
        rechecked = true;
        untracked(() => void this.load(this.bookingId(), true));
      }
    });

    effect(() => {
      if (this.view() === 'expired') this.announcement.set('Se terminó el tiempo para pagar y se liberó el turno.');
    });
  }

  protected async changePlan(change: PlanChange): Promise<void> {
    const id = this.bookingId();
    if (!id) return;
    this.savingPlan.set(true);
    this.planError.set(null);
    try {
      this.apply(await firstValueFrom(this.bookings.setPaymentPlan(id, { paymentMode: change.mode, players: change.players })));
    } catch (error) {
      this.planError.set(ApiError.from(error));
      await this.load(id, true); // back to what the server has
    } finally {
      this.savingPlan.set(false);
    }
  }

  protected async pay(): Promise<void> {
    const id = this.bookingId();
    if (!id || this.paying()) return;
    this.paying.set(true);
    this.payError.set(null);
    try {
      const checkout = await firstValueFrom(this.payments.checkout({ bookingId: id }));
      // Mercado Pago's own page (sandbox while testing): card data never goes through FillIn.
      // Web: redirect. Native: the Capacitor Browser (see ExternalBrowser).
      await this.browser.open(checkout.checkoutUrl);
    } catch (error) {
      this.payError.set(ApiError.from(error).message);
      this.paying.set(false);
      await this.load(id, true);
    }
  }

  protected async claim(): Promise<void> {
    const id = this.bookingId();
    if (!id || this.claiming()) return;
    this.claiming.set(true);
    this.actionError.set(null);
    try {
      await firstValueFrom(this.bookings.claimPaid(id));
      await this.load(id, true);
    } catch (error) {
      this.actionError.set(ApiError.from(error).message);
    } finally {
      this.claiming.set(false);
    }
  }

  protected async confirm(userId: string): Promise<void> {
    const id = this.bookingId();
    if (!id || this.confirmingId()) return;
    this.confirmingId.set(userId);
    this.actionError.set(null);
    try {
      await firstValueFrom(this.bookings.confirmPaid(id, userId));
      await this.load(id, true);
    } catch (error) {
      this.actionError.set(ApiError.from(error).message);
    } finally {
      this.confirmingId.set(null);
    }
  }

  protected retry(): void {
    void this.load(this.bookingId());
  }

  private async load(id: string | undefined, quiet = false): Promise<void> {
    if (!id) {
      this.loadState.set('not_found');
      return;
    }
    if (!quiet) this.loadState.set('loading');
    try {
      this.apply(await firstValueFrom(this.bookings.payment(id)));
    } catch (error) {
      if (quiet && this.data()) return; // keep what we show; the next poll retries
      this.loadState.set(ApiError.from(error).status === 404 ? 'not_found' : 'error');
    }
  }

  /** Takes a fresh response and announces what changed for screen readers. */
  private apply(next: BookingPaymentResponse): void {
    if (next.booking.isOpenMatch) {
      // Open matches have their own screen (Mercado Pago always returns to /pago).
      void this.router.navigate(['/partidos', next.booking.id], {
        queryParams: { pago: this.paymentId() ?? null, resultado: this.resultado() ?? null },
        replaceUrl: true,
      });
      return;
    }
    const previous = this.data();
    this.data.set(next);
    this.loadState.set('ready');
    if (!previous) return;

    const changes: string[] = [];
    if (previous.booking.status !== 'confirmed' && next.booking.status === 'confirmed') changes.push('¡La reserva está confirmada!');
    for (const player of next.participants) {
      const before = previous.participants.find((p) => p.userId === player.userId);
      if (!before) changes.push(`${player.name} se sumó.`);
      else if (before.paymentStatus !== player.paymentStatus) changes.push(statusChange(player));
    }
    if (changes.length) this.announcement.set(changes.join(' '));
  }

  protected readonly formatArs = formatArs;
  protected readonly sportLabel = sportLabel;
}

function statusChange(player: PaymentPlayer): string {
  const who = player.isMe ? 'Vos' : player.name;
  switch (player.paymentStatus) {
    case 'paid':
      return player.isMe ? 'Tu pago quedó registrado.' : `${who} pagó.`;
    case 'claims_paid':
      return player.isMe ? 'Avisaste que transferiste.' : `${who} avisó que transfirió.`;
    default:
      return `${who} quedó pendiente.`;
  }
}
