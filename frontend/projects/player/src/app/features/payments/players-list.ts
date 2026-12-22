import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import {
  formatArs,
  Icon,
  initials,
  MediaUrlPipe,
  type PaymentMode,
  type PaymentPlayer,
} from '@fillin/shared';

/** Who is in the booking and how each one is doing with their payment. Updates live (the page polls). */
@Component({
  selector: 'fi-players-list',
  imports: [Icon, MediaUrlPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="head">
      <h2 class="title">Jugadores</h2>
      <span class="progress" aria-hidden="true">{{ paidCount() }}/{{ total() }} pagaron</span>
    </div>
    <ul class="list" role="list">
      @for (player of participants(); track player.userId) {
        <li class="row">
          <span class="avatar" [class.me]="player.isMe" aria-hidden="true">
            @if (player.avatarUrl) {
              <img [src]="player.avatarUrl | fiMedia" alt="" />
            } @else {
              {{ initials(player.name) }}
            }
          </span>
          <span class="who">
            <span class="name">
              {{ player.name }}
              @if (player.isMe) {
                <span class="tag">Vos</span>
              }
              @if (player.isOrganizer) {
                <span class="tag">Organiza</span>
              }
            </span>
            <span class="amount">
              @if (player.isOrganizer && mode() === 'alias') {
                Paga la cancha · {{ formatArs(player.amount) }}
              } @else {
                {{ formatArs(player.amount) }}
              }
            </span>
          </span>
          <span class="status">
            @switch (player.paymentStatus) {
              @case ('paid') {
                <span class="badge paid"><fi-icon name="check" size="sm" />Pagó</span>
              }
              @case ('claims_paid') {
                @if (canConfirm()) {
                  <button
                    type="button"
                    class="btn btn-secondary confirm"
                    [class.is-loading]="confirming() === player.userId"
                    [attr.aria-busy]="confirming() === player.userId"
                    [attr.aria-label]="'Confirmar que ' + player.name + ' te transfirió'"
                    (click)="confirm.emit(player.userId)"
                  >
                    <span>Confirmar</span>
                  </button>
                } @else {
                  <span class="badge claimed"
                    ><fi-icon name="clock" size="sm" />{{
                      player.isMe ? 'Avisaste' : 'Avisó que transfirió'
                    }}</span
                  >
                }
              }
              @default {
                <span class="badge pending">Pendiente</span>
              }
            }
          </span>
        </li>
      }
      @for (place of emptyPlaces(); track $index) {
        <li class="row empty">
          <span class="avatar" aria-hidden="true"><fi-icon name="user-plus" size="sm" /></span>
          <span class="who"><span class="name">Lugar libre</span></span>
        </li>
      }
    </ul>
    @if (canConfirm() && hasClaims()) {
      <p class="hint">Confirmá cuando veas la transferencia en tu cuenta.</p>
    }
  `,
  styleUrl: './players-list.scss',
})
export class PlayersList {
  readonly participants = input.required<readonly PaymentPlayer[]>();
  readonly placesLeft = input.required<number>();
  readonly mode = input.required<PaymentMode>();
  /** Alias mode, organizer: can confirm the transfers. */
  readonly canConfirm = input(false);
  /** User id whose confirmation is being sent. */
  readonly confirming = input<string | null>(null);
  readonly confirm = output<string>();

  protected readonly emptyPlaces = computed(() => Array.from({ length: this.placesLeft() }));
  protected readonly total = computed(() => this.participants().length + this.placesLeft());
  protected readonly paidCount = computed(
    () => this.participants().filter((p) => p.paymentStatus === 'paid').length,
  );
  protected readonly hasClaims = computed(() =>
    this.participants().some((p) => p.paymentStatus === 'claims_paid'),
  );

  protected readonly formatArs = formatArs;
  protected readonly initials = initials;
}
