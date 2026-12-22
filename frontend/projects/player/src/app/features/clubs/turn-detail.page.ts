import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom, of } from 'rxjs';
import {
  ApiError,
  AuthService,
  BookingsApi,
  Icon,
  cordobaDateOf,
  formatArs,
  formatDuration,
  playersPerTurn,
  todayInCordoba,
} from '@fillin/shared';
import { CourtGallery } from './court-gallery';
import { TurnSummary } from './turn-summary';

/** API errors that mean "this turn can't be booked anymore": offer other times. */
const GONE = new Set(['slot_taken', 'slot_blocked', 'in_the_past', 'not_a_turn', 'court_not_found']);

/** One free turn with its price and the button to book it (holds it 10 minutes, then payment). */
@Component({
  selector: 'fi-turn-detail-page',
  imports: [CourtGallery, Icon, RouterLink, TurnSummary],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './turn-detail.page.html',
  styleUrl: './turn-detail.page.scss',
})
export class TurnDetailPage {
  private readonly bookings = inject(BookingsApi);
  private readonly router = inject(Router);
  protected readonly auth = inject(AuthService);

  // ?club=…&cancha=…&inicio=2026-12-10T18:00:00-03:00
  readonly club = input<string>();
  readonly cancha = input<string>();
  readonly inicio = input<string>();

  /** Re-reads availability so the price and the "still free" state are current. */
  protected readonly turn = rxResource({
    params: () => {
      const startsAt = this.inicio();
      const valid = !!this.club() && !!this.cancha() && !!startsAt && !Number.isNaN(Date.parse(startsAt));
      return valid ? { clubId: this.club()!, courtId: this.cancha()!, startsAt: startsAt! } : null;
    },
    stream: ({ params }) =>
      params ? this.bookings.search({ clubId: params.clubId, date: cordobaDateOf(params.startsAt) }) : of(null),
  });

  protected readonly found = computed(() => {
    const response = this.turn.value();
    const startsAt = this.inicio();
    if (!response || !startsAt) return null;
    const result = response.results.find((r) => r.court.id === this.cancha());
    const slot = result?.slots.find((s) => Date.parse(s.startsAt) === Date.parse(startsAt));
    return result && slot ? { result, slot } : null;
  });

  protected readonly booking = signal(false);
  protected readonly bookError = signal<string | null>(null);
  protected readonly gone = signal(false);

  protected readonly perPlayer = computed(() => {
    const f = this.found();
    if (!f) return null;
    const players = playersPerTurn(f.result.court.sport, f.result.court.format);
    return { players, amount: Math.ceil(f.slot.price / players) };
  });

  /** Back to the search with the same day, sport and club. */
  protected readonly searchParams = computed(() => {
    const startsAt = this.inicio();
    const date = startsAt && !Number.isNaN(Date.parse(startsAt)) ? cordobaDateOf(startsAt) : null;
    const sport = this.found()?.result.court.sport;
    return {
      dia: date && date !== todayInCordoba() ? date : null,
      deporte: sport === 'football' ? 'futbol' : null,
    };
  });

  protected readonly loginParams = computed(() => ({ volver: this.router.url }));

  protected async book(): Promise<void> {
    const f = this.found();
    if (!f || this.booking()) return;
    this.booking.set(true);
    this.bookError.set(null);
    try {
      const booking = await firstValueFrom(
        this.bookings.create({ courtId: f.result.court.id, startsAt: f.slot.startsAt, paymentMode: 'full' }),
      );
      await this.router.navigate(['/pago'], { queryParams: { bookingId: booking.id }, replaceUrl: true });
    } catch (error) {
      const apiError = ApiError.from(error);
      this.bookError.set(apiError.message);
      this.gone.set(GONE.has(apiError.code ?? ''));
      this.booking.set(false);
    }
  }

  protected back(): void {
    // Came from the search: go back keeping its scroll; deep link: open the search.
    // Angular numbers in-app navigations in history.state; 1 means this page was opened directly.
    if ((window.history.state?.navigationId ?? 1) > 1) {
      window.history.back();
    } else {
      void this.router.navigate(['/reservar'], { queryParams: this.searchParams() });
    }
  }

  protected readonly formatArs = formatArs;
  protected readonly formatDuration = formatDuration;
}
