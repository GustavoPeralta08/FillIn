import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import {
  ApiError,
  BookingsApi,
  Icon,
  cordobaDateOf,
  dayParts,
  formatArs,
  formatTime,
  formatTimeRange,
  sportLabel,
  type BookingsWhen,
  type MyBookingItem,
} from '@fillin/shared';

interface PaymentChip {
  readonly tone: 'paid' | 'pending' | 'claimed' | 'neutral' | 'urgent';
  readonly label: string;
}

/** The player's bookings and matches, upcoming or past, each with how its payment stands. */
@Component({
  selector: 'fi-my-bookings-page',
  imports: [Icon, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './my-bookings.page.html',
  styleUrl: './my-bookings.page.scss',
})
export class MyBookingsPage {
  private readonly api = inject(BookingsApi);
  private readonly router = inject(Router);

  /** ?ver=pasados */
  readonly ver = input<string>();
  protected readonly when = computed<BookingsWhen>(() => (this.ver() === 'pasados' ? 'past' : 'upcoming'));

  protected readonly list = rxResource({
    params: () => this.when(),
    stream: ({ params }) => this.api.mine(params),
  });
  protected readonly items = computed(() => (this.list.hasValue() ? this.list.value() : []));
  protected readonly errorMessage = computed(() => {
    const error = this.list.error();
    return error ? ApiError.from(error).message : null;
  });

  /** Upcoming: what I still owe, to say it up front. */
  protected readonly owed = computed(() =>
    this.when() === 'upcoming'
      ? this.items()
          .filter((i) => this.owes(i))
          .reduce((sum, i) => sum + i.myAmount, 0)
      : 0,
  );

  protected setWhen(when: BookingsWhen): void {
    void this.router.navigate([], { queryParams: { ver: when === 'past' ? 'pasados' : null }, replaceUrl: true });
  }

  protected link(item: MyBookingItem): string[] | string {
    return item.isOpenMatch ? ['/partidos', item.id] : '/pago';
  }

  protected linkParams(item: MyBookingItem) {
    return item.isOpenMatch ? null : { bookingId: item.id };
  }

  protected owes(item: MyBookingItem): boolean {
    return item.paymentMode !== 'offline' && item.myPaymentStatus === 'pending' && item.myAmount > 0;
  }

  protected chip(item: MyBookingItem): PaymentChip {
    if (item.paymentMode === 'offline') return { tone: 'neutral', label: 'Pagás en el club' };
    if (item.status === 'held' && item.holdExpiresAt && !item.isOpenMatch && item.myPaymentStatus === 'pending') {
      return { tone: 'urgent', label: `Pagá antes de las ${formatTime(item.holdExpiresAt)}` };
    }
    switch (item.myPaymentStatus) {
      case 'paid':
        return { tone: 'paid', label: item.paymentMode === 'alias' && !item.isOrganizer ? 'Transferencia confirmada' : 'Pagado' };
      case 'claims_paid':
        return { tone: 'claimed', label: 'Avisaste que transferiste' };
      default:
        if (item.paymentMode === 'alias' && item.isOrganizer) return { tone: 'pending', label: 'Pagás la cancha' };
        return { tone: 'pending', label: this.when() === 'past' ? 'Quedó sin pagar' : 'Pago pendiente' };
    }
  }

  protected statusLabel(item: MyBookingItem): string | null {
    if (item.isOpenMatch && item.status === 'held') return 'Buscando jugadores';
    if (item.status === 'held') return 'Sin confirmar';
    return this.when() === 'past' ? 'Jugado' : 'Confirmada';
  }

  protected amountLabel(item: MyBookingItem): string {
    if (item.paymentMode === 'offline') return formatArs(item.price);
    if (item.isOrganizer && (item.paymentMode === 'full' || item.paymentMode === 'alias')) return formatArs(item.myAmount);
    return `${formatArs(item.myAmount)} tu parte`;
  }

  protected day(item: MyBookingItem) {
    return dayParts(cordobaDateOf(item.startsAt));
  }

  protected readonly formatArs = formatArs;
  protected readonly formatTimeRange = formatTimeRange;
  protected readonly sportLabel = sportLabel;
  protected readonly skeletons = [0, 1, 2];
}
