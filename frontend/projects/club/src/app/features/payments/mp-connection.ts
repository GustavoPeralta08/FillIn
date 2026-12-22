import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiError, Icon, PaymentsApi, type ClubResponse, type MercadoPagoConnectionResponse } from '@fillin/shared';

const LONG_DATE = new Intl.DateTimeFormat('es-AR', {
  timeZone: 'America/Argentina/Cordoba',
  day: 'numeric',
  month: 'long',
  year: 'numeric',
});

/**
 * The club's Mercado Pago account (OAuth, marketplace): connect it, or see how it is connected.
 * Connecting leaves the panel: Mercado Pago asks the admin to sign in and authorize FillIn, then
 * sends the browser back to /cobros.
 */
@Component({
  selector: 'fi-mp-connection',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './mp-connection.html',
  styleUrl: './mp-connection.scss',
})
export class MpConnection {
  private readonly api = inject(PaymentsApi);

  readonly club = input.required<ClubResponse>();
  /** Null while loading or when it couldn't be loaded. */
  readonly connection = input<MercadoPagoConnectionResponse | null>(null);

  protected readonly redirecting = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly connected = computed(() => this.connection()?.connected ?? this.club().mpAccountConnected);
  protected readonly since = computed(() => {
    const at = this.connection()?.connectedAt;
    return at ? LONG_DATE.format(new Date(at)) : null;
  });
  protected readonly fee = computed(() => {
    const fee = this.connection()?.platformFeePercent;
    return fee == null ? null : `${fee.toLocaleString('es-AR')}%`;
  });

  protected async connect(): Promise<void> {
    if (this.redirecting()) return;
    this.redirecting.set(true);
    this.error.set(null);
    try {
      const { authorizationUrl } = await firstValueFrom(this.api.mercadoPagoConnectUrl(this.club().id));
      window.location.assign(authorizationUrl);
    } catch (error) {
      this.error.set(ApiError.from(error).message);
      this.redirecting.set(false);
    }
  }
}
