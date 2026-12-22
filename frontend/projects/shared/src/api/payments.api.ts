import { Injectable } from '@angular/core';
import { ApiBase } from './api-base';
import type { Id } from './models/common';
import type {
  CheckoutRequest,
  CheckoutResponse,
  MercadoPagoConnectUrlResponse,
  MercadoPagoConnectionResponse,
  PaymentAvailabilityResponse,
} from './models/payments';

/** /api/payments (Mercado Pago). Card data never goes through FillIn. */
@Injectable({ providedIn: 'root' })
export class PaymentsApi extends ApiBase {
  /** Whether "pay online" can be offered (Mercado Pago credentials loaded). Public. */
  availability() {
    return this.http.get<PaymentAvailabilityResponse>(this.url('/api/payments/availability'));
  }

  /** The player pays the court (full/alias) or their share (split) on Mercado Pago's page. */
  checkout(request: CheckoutRequest) {
    return this.http.post<CheckoutResponse>(this.url('/api/payments/checkout'), request);
  }

  /** Club panel: whether the club's Mercado Pago account is connected. */
  mercadoPagoConnection(clubId: Id) {
    return this.http.get<MercadoPagoConnectionResponse>(this.url('/api/payments/mercadopago/connection'), {
      params: this.params({ clubId }),
    });
  }

  /** Club panel: where to send the club admin to connect their Mercado Pago account. */
  mercadoPagoConnectUrl(clubId: Id) {
    return this.http.get<MercadoPagoConnectUrlResponse>(this.url('/api/payments/mercadopago/connect-url'), {
      params: this.params({ clubId }),
    });
  }
}
