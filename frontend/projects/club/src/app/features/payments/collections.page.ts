import { ChangeDetectionStrategy, Component, DestroyRef, afterNextRender, computed, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { of } from 'rxjs';
import { Icon, PaymentsApi, type MercadoPagoConnectionResponse } from '@fillin/shared';
import { ClubStore } from '../../core/club.store';
import { MpConnection } from './mp-connection';
import { PaymentPolicies } from './payment-policies';

/** Codes the OAuth callback can send back (?mercadoPago=error&code=…), in the admin's words. */
const RETURN_ERRORS: Record<string, string> = {
  invalid_oauth_state: 'La conexión no se completó: la cancelaste o el link venció. Probá de nuevo.',
  mercado_pago_unavailable: 'Mercado Pago no respondió. Probá de nuevo en unos minutos.',
  not_your_club: 'Esa conexión no corresponde a tu club. Ingresá con tu cuenta y probá de nuevo.',
  club_not_found: 'No encontramos tu club. Recargá la página y probá de nuevo.',
};

/**
 * "Cobros": whether the club can take online payments (verified + Mercado Pago connected), the
 * Mercado Pago connection, and the deposit and cancellation policies.
 */
@Component({
  selector: 'fi-collections-page',
  imports: [Icon, MpConnection, PaymentPolicies],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './collections.page.html',
  styleUrl: './collections.page.scss',
})
export class CollectionsPage {
  private readonly payments = inject(PaymentsApi);
  private readonly router = inject(Router);
  protected readonly store = inject(ClubStore);

  /** Mercado Pago sends the browser back with ?mercadoPago=connected or ?mercadoPago=error&code=… */
  readonly mercadoPago = input<string>();
  readonly code = input<string>();

  protected readonly notice = signal<{ kind: 'ok' | 'error'; text: string } | null>(null);
  private noticeTimer?: ReturnType<typeof setTimeout>;

  protected readonly connection = rxResource({
    params: () => this.store.club()?.id,
    stream: ({ params }) => (params ? this.payments.mercadoPagoConnection(params) : of<MercadoPagoConnectionResponse | null>(null)),
  });
  protected readonly connectionValue = computed(() => (this.connection.hasValue() ? this.connection.value() : null));

  protected readonly verified = computed(() => this.store.club()?.status === 'verified');
  protected readonly connected = computed(() => this.connectionValue()?.connected ?? this.store.club()?.mpAccountConnected ?? false);
  protected readonly ready = computed(() => this.verified() && this.connected());

  constructor() {
    inject(DestroyRef).onDestroy(() => clearTimeout(this.noticeTimer));
    // Read the return from Mercado Pago once, then clean the URL.
    afterNextRender(() => void this.handleReturn());
  }

  private async handleReturn(): Promise<void> {
    const result = this.mercadoPago();
    if (!result) return;
    if (result === 'connected') {
      this.notice.set({ kind: 'ok', text: '¡Listo! Conectaste tu cuenta de Mercado Pago.' });
      this.noticeTimer = setTimeout(() => this.notice.set(null), 6000);
      await this.store.load(true);
      this.connection.reload();
    } else {
      this.notice.set({ kind: 'error', text: RETURN_ERRORS[this.code() ?? ''] ?? RETURN_ERRORS['invalid_oauth_state'] });
    }
    void this.router.navigate([], { queryParams: { mercadoPago: null, code: null, clubId: null }, queryParamsHandling: 'merge', replaceUrl: true });
  }

  protected dismissNotice(): void {
    this.notice.set(null);
  }

  protected scrollToConnect(): void {
    document.getElementById('mp-title')?.scrollIntoView({ behavior: 'smooth', block: 'center' });
  }
}
