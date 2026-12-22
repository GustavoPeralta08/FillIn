import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, input, linkedSignal, output } from '@angular/core';
import { Icon, formatArs, shareOf, type Ars, type IconName, type PaymentMode } from '@fillin/shared';

export type PlanMode = Exclude<PaymentMode, 'offline'>;
export interface PlanChange {
  readonly mode: PlanMode;
  readonly players: number;
}

const OPTIONS: readonly { mode: PlanMode; icon: IconName; title: string; body: string }[] = [
  { mode: 'full', icon: 'credit-card', title: 'Pago completo', body: 'Pagás vos todo con Mercado Pago.' },
  { mode: 'split', icon: 'users', title: 'Dividido', body: 'Cada uno paga su parte con Mercado Pago.' },
  { mode: 'alias', icon: 'wallet', title: 'Por alias', body: 'Pagás vos la cancha y los demás te transfieren su parte.' },
];

/** The organizer picks how the court is paid and between how many players. Emits each change. */
@Component({
  selector: 'fi-plan-picker',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <fieldset class="options" [disabled]="disabled()">
      <legend class="title">¿Cómo pagan la cancha?</legend>
      @for (option of options; track option.mode) {
        <label class="option" [class.is-selected]="mode() === option.mode">
          <input
            class="visually-hidden"
            type="radio"
            name="plan"
            [value]="option.mode"
            [checked]="mode() === option.mode"
            (change)="pick(option.mode)"
          />
          <span class="icon" aria-hidden="true"><fi-icon [name]="option.icon" /></span>
          <span class="text">
            <span class="name">{{ option.title }}</span>
            <span class="body">{{ option.body }}</span>
          </span>
          <span class="amount">
            @if (option.mode === 'full') {
              <strong>{{ formatArs(price()) }}</strong><small>en total</small>
            } @else {
              <strong>{{ formatArs(share()) }}</strong><small>c/u</small>
            }
          </span>
        </label>
      }
    </fieldset>

    @if (mode() !== 'full') {
      <div class="players">
        <div class="players-text">
          <span class="players-label" id="players-label">¿Entre cuántos jugadores?</span>
          <span class="players-hint">Hasta {{ maxPlayers() }} en esta cancha.</span>
        </div>
        <div class="stepper" role="group" aria-labelledby="players-label">
          <button
            type="button"
            class="step"
            aria-label="Un jugador menos"
            [disabled]="disabled() || players() <= minPlayers()"
            (click)="step(-1)"
          >
            −
          </button>
          <output class="count" aria-live="polite" [attr.aria-label]="players() + ' jugadores'">{{ players() }}</output>
          <button
            type="button"
            class="step"
            aria-label="Un jugador más"
            [disabled]="disabled() || players() >= maxPlayers()"
            (click)="step(1)"
          >
            +
          </button>
        </div>
      </div>
      <p class="per-person" aria-live="polite">
        <span>{{ formatArs(price()) }} entre {{ players() }}</span>
        <strong>{{ formatArs(share()) }} por persona</strong>
      </p>
    }
  `,
  styleUrl: './plan-picker.scss',
})
export class PlanPicker {
  readonly price = input.required<Ars>();
  readonly current = input.required<PlanMode>();
  readonly currentPlayers = input.required<number>();
  readonly minPlayers = input.required<number>();
  readonly maxPlayers = input.required<number>();
  readonly disabled = input(false);
  readonly changed = output<PlanChange>();

  protected readonly options = OPTIONS;
  /** Follows the server, but moves at once when the user picks (the save comes after). */
  protected readonly mode = linkedSignal(() => this.current());
  protected readonly players = linkedSignal(() => this.currentPlayers());
  protected readonly share = computed(() => shareOf(this.price(), this.players()));

  private stepTimer: ReturnType<typeof setTimeout> | undefined;

  constructor() {
    inject(DestroyRef).onDestroy(() => clearTimeout(this.stepTimer));
  }

  protected pick(mode: PlanMode): void {
    this.mode.set(mode);
    this.changed.emit({ mode, players: this.players() });
  }

  /** Tapping +/− several times sends one change. */
  protected step(delta: number): void {
    const next = Math.min(this.maxPlayers(), Math.max(this.minPlayers(), this.players() + delta));
    this.players.set(next);
    clearTimeout(this.stepTimer);
    this.stepTimer = setTimeout(() => this.changed.emit({ mode: this.mode(), players: this.players() }), 450);
  }

  protected readonly formatArs = formatArs;
}
