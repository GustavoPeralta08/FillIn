import type { Ars, Id, IsoDateTime } from './common';

export interface CheckoutRequest {
  readonly bookingId: Id;
}

/** GET /api/payments/availability */
export interface PaymentAvailabilityResponse {
  /** Whether players can pay through Mercado Pago right now (the collector's credentials are loaded). */
  readonly online: boolean;
  /** True while payments are tests (Mercado Pago sandbox): no real money moves. */
  readonly sandbox: boolean;
}

export interface CheckoutResponse {
  readonly paymentId: Id;
  /** Mercado Pago's checkout page (sandbox while testing): open it in the browser. */
  readonly checkoutUrl: string;
  readonly amount: Ars;
  readonly payBefore: IsoDateTime;
}

export interface MercadoPagoConnectUrlResponse {
  readonly authorizationUrl: string;
}

export interface MercadoPagoConnectionResponse {
  readonly connected: boolean;
  readonly connectedAt: IsoDateTime | null;
  /** False for Mercado Pago test accounts: they can't receive real money. */
  readonly liveMode: boolean | null;
  readonly mpUserId: number | null;
  /** What FillIn keeps of each online payment, in percent. */
  readonly platformFeePercent: number;
}
