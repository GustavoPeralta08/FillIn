import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, input, linkedSignal, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiError, ClubsApi, Icon, formatArs, type ClubResponse } from '@fillin/shared';
import { ClubStore } from '../../core/club.store';

const DEPOSIT_PRESETS = [0, 20, 30, 50, 100] as const;
const NOTICE_PRESETS = [0, 6, 12, 24, 48] as const;
const EXAMPLE_PRICE = 30_000;

/** "Sábado 20:00" → "viernes 20:00" style example of how far ahead players can cancel. */
function noticeExample(hours: number): string {
  if (hours === 0) return 'hasta que empiece el turno';
  if (hours % 24 === 0) {
    const days = hours / 24;
    return days === 1 ? 'hasta el día anterior a la misma hora' : `hasta ${days} días antes, a la misma hora`;
  }
  return `hasta ${hours} h antes de que empiece`;
}

/** Deposit to confirm a booking (% of the price) and minimum notice to cancel with a refund (hours). */
@Component({
  selector: 'fi-payment-policies',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './payment-policies.html',
  styleUrl: './payment-policies.scss',
})
export class PaymentPolicies {
  private readonly api = inject(ClubsApi);
  private readonly store = inject(ClubStore);

  readonly club = input.required<ClubResponse>();

  protected readonly deposit = linkedSignal(() => String(this.club().depositPercentage));
  protected readonly notice = linkedSignal(() => String(this.club().cancellationNoticeHours));
  protected readonly saving = signal(false);
  protected readonly saved = signal(false);
  protected readonly serverError = signal<string | null>(null);
  private savedTimer?: ReturnType<typeof setTimeout>;

  constructor() {
    inject(DestroyRef).onDestroy(() => clearTimeout(this.savedTimer));
  }

  protected readonly depositPresets = DEPOSIT_PRESETS;
  protected readonly noticePresets = NOTICE_PRESETS;

  private readonly depositValue = computed(() => Number(this.deposit()));
  private readonly noticeValue = computed(() => Number(this.notice()));

  /** The "Otro" field shows when the value isn't one of the chips (or the admin chose it). */
  protected readonly customDeposit = linkedSignal(() => !DEPOSIT_PRESETS.includes(this.club().depositPercentage as never));
  protected readonly customNotice = linkedSignal(() => !NOTICE_PRESETS.includes(this.club().cancellationNoticeHours as never));

  protected readonly errors = computed(() => {
    const errors: Record<string, string> = {};
    const d = this.depositValue();
    if (this.deposit().trim() === '' || !Number.isFinite(d) || d < 0 || d > 100 || Math.round(d * 100) !== d * 100) {
      errors['deposit'] = 'Poné un porcentaje entre 0 y 100.';
    }
    const n = this.noticeValue();
    if (this.notice().trim() === '' || !Number.isInteger(n) || n < 0 || n > 720) {
      errors['notice'] = 'Poné una cantidad de horas entera, entre 0 y 720 (30 días).';
    }
    return errors;
  });

  protected readonly invalid = computed(() => Object.keys(this.errors()).length > 0);

  protected readonly dirty = computed(
    () =>
      this.depositValue() !== this.club().depositPercentage || this.noticeValue() !== this.club().cancellationNoticeHours,
  );

  protected readonly depositText = computed(() => {
    if (this.errors()['deposit']) return null;
    const d = this.depositValue();
    if (d === 0) return 'Sin seña: no pedís un adelanto para confirmar la reserva.';
    if (d === 100) return 'Para confirmar la reserva, el jugador paga el turno completo por adelantado.';
    const amount = Math.round((EXAMPLE_PRICE * d) / 100);
    return `Para confirmar la reserva, el jugador paga por adelantado el ${d.toLocaleString('es-AR')}% del turno: en uno de ${formatArs(EXAMPLE_PRICE)} son ${formatArs(amount)}.`;
  });

  protected readonly noticeText = computed(() =>
    this.errors()['notice'] ? null : `Puede cancelar con devolución de lo que pagó ${noticeExample(this.noticeValue())}. Después, lo pagado no se devuelve.`,
  );

  protected pickDeposit(value: number | 'other'): void {
    this.customDeposit.set(value === 'other');
    if (value !== 'other') this.deposit.set(String(value));
  }

  protected pickNotice(value: number | 'other'): void {
    this.customNotice.set(value === 'other');
    if (value !== 'other') this.notice.set(String(value));
  }

  protected reset(): void {
    this.deposit.set(String(this.club().depositPercentage));
    this.notice.set(String(this.club().cancellationNoticeHours));
    this.serverError.set(null);
  }

  protected async save(): Promise<void> {
    if (Object.keys(this.errors()).length > 0 || !this.dirty() || this.saving()) return;
    const club = this.club();
    this.saving.set(true);
    this.serverError.set(null);
    try {
      const updated = await firstValueFrom(
        this.api.update(club.id, {
          name: club.name,
          address: club.address,
          area: club.area,
          depositPercentage: this.depositValue(),
          cancellationNoticeHours: this.noticeValue(),
        }),
      );
      this.store.set(updated);
      this.saved.set(true);
      clearTimeout(this.savedTimer);
      this.savedTimer = setTimeout(() => this.saved.set(false), 2500);
    } catch (error) {
      this.serverError.set(ApiError.from(error).message);
    } finally {
      this.saving.set(false);
    }
  }

  protected value(event: Event): string {
    return (event.target as HTMLInputElement).value;
  }
}
