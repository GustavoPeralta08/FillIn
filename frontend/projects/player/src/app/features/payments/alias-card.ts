import { ChangeDetectionStrategy, Component, DestroyRef, inject, input, output, signal } from '@angular/core';
import { Icon, formatArs, type Ars, type ParticipantPaymentStatus } from '@fillin/shared';

/** Alias mode, for the players who transfer: where to send their share and "I already transferred". */
@Component({
  selector: 'fi-alias-card',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h2 class="title">Transferile tu parte a {{ payeeName() }}</h2>
    <div class="transfer">
      <div class="row">
        <span class="label">Alias o CBU/CVU</span>
        @if (alias(); as value) {
          <span class="alias">{{ value }}</span>
        } @else {
          <span class="muted">{{ payeeName() }} todavía no cargó su alias. Pedíselo.</span>
        }
      </div>
      @if (alias()) {
        <button type="button" class="btn btn-ghost copy" (click)="copy()">
          @if (copied()) {
            <fi-icon name="check" size="sm" /><span>Copiado</span>
          } @else {
            <span>Copiar</span>
          }
        </button>
      }
      <div class="row amount">
        <span class="label">Monto</span>
        <strong>{{ formatArs(amount()) }}</strong>
      </div>
    </div>

    @switch (status()) {
      @case ('pending') {
        <button
          type="button"
          class="btn btn-primary btn-block"
          [class.is-loading]="claiming()"
          [attr.aria-busy]="claiming()"
          (click)="claim.emit()"
        >
          <span>Ya transferí</span>
        </button>
        <p class="muted small">Tocalo cuando hayas hecho la transferencia. {{ payeeName() }} lo confirma al verla.</p>
      }
      @case ('claims_paid') {
        <p class="note claimed" role="status">
          <fi-icon name="clock" size="sm" />
          <span>Le avisamos a {{ payeeName() }}. Cuando lo confirme vas a ver «Pagó».</span>
        </p>
      }
      @case ('paid') {
        <p class="note paid" role="status">
          <fi-icon name="check" size="sm" />
          <span>¡Listo! {{ payeeName() }} confirmó tu transferencia.</span>
        </p>
      }
    }
  `,
  styleUrl: './alias-card.scss',
})
export class AliasCard {
  readonly payeeName = input.required<string>();
  readonly alias = input<string | null>(null);
  readonly amount = input.required<Ars>();
  readonly status = input.required<ParticipantPaymentStatus>();
  readonly claiming = input(false);
  readonly claim = output<void>();

  protected readonly copied = signal(false);
  private copiedTimer: ReturnType<typeof setTimeout> | undefined;

  constructor() {
    inject(DestroyRef).onDestroy(() => clearTimeout(this.copiedTimer));
  }

  protected async copy(): Promise<void> {
    const alias = this.alias();
    if (!alias) return;
    try {
      await navigator.clipboard.writeText(alias);
      this.copied.set(true);
      clearTimeout(this.copiedTimer);
      this.copiedTimer = setTimeout(() => this.copied.set(false), 2000);
    } catch {
      // Clipboard blocked: the alias is on screen.
    }
  }

  protected readonly formatArs = formatArs;
}
