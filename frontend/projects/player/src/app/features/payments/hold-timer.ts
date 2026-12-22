import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { formatCountdown } from '@fillin/shared';

const HOLD_MS = 10 * 60_000; // Bookings:HoldDuration, only to draw the ring.
const URGENT_MS = 2 * 60_000;
const RING_LENGTH = 2 * Math.PI * 52;

/** Ring countdown of the 10-minute hold. */
@Component({
  selector: 'fi-hold-timer',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[class.urgent]': 'urgent()' },
  template: `
    <div class="ring" role="timer" [attr.aria-label]="'Quedan ' + countdown() + ' para pagar'">
      <svg viewBox="0 0 120 120" aria-hidden="true">
        <circle class="track" cx="60" cy="60" r="52" />
        <circle class="progress" cx="60" cy="60" r="52" [attr.stroke-dasharray]="ringLength" [attr.stroke-dashoffset]="offset()" />
      </svg>
      <span class="time" aria-hidden="true">{{ countdown() }}</span>
    </div>
    <div class="text">
      <h2>Te guardamos el turno</h2>
      <p>
        @if (urgent()) {
          <strong>¡Quedan menos de 2 minutos!</strong>
        }
        {{ message() }}
      </p>
    </div>
  `,
  styleUrl: './hold-timer.scss',
})
export class HoldTimer {
  readonly remainingMs = input.required<number>();
  readonly message = input.required<string>();

  protected readonly ringLength = RING_LENGTH;
  protected readonly countdown = computed(() => formatCountdown(this.remainingMs()));
  protected readonly urgent = computed(() => this.remainingMs() <= URGENT_MS);
  protected readonly offset = computed(() => RING_LENGTH * (1 - Math.min(1, Math.max(0, this.remainingMs() / HOLD_MS))));
}
