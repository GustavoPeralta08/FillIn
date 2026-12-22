import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiError, AuthService, BookingsApi, Icon, formatArs } from '@fillin/shared';
import { TurnSummary } from '../clubs/turn-summary';

/** Opened from the link the organizer shared: see the turn and your part, then join. */
@Component({
  selector: 'fi-join-page',
  imports: [Icon, RouterLink, TurnSummary],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="flow">
      <header class="flow-bar">
        <a class="icon-button" routerLink="/reservar" aria-label="Ir al inicio"><fi-icon name="arrow-left" /></a>
        <span>Invitación</span>
      </header>
      <main id="contenido" class="flow-content" tabindex="-1">
        @if (invite.isLoading()) {
          <div class="card" aria-busy="true" aria-label="Cargando la invitación">
            <span class="bone" style="width: 60%"></span><span class="bone" style="width: 80%"></span>
          </div>
        } @else if (invite.error()) {
          <div class="state">
            <span class="state-icon" aria-hidden="true"><fi-icon name="calendar-x" /></span>
            <h1 class="state-title">{{ notFound() ? 'Este link no es válido' : 'No pudimos abrir la invitación' }}</h1>
            <p class="state-body">
              {{ notFound() ? 'Puede que esté incompleto o que la reserva ya no exista. Pedile el link de nuevo a quien te invitó.' : 'Revisá tu conexión e intentá de nuevo.' }}
            </p>
            @if (!notFound()) {
              <button type="button" class="btn btn-secondary" (click)="invite.reload()"><span>Reintentar</span></button>
            }
          </div>
        } @else if (invite.value(); as i) {
          <div class="blocks stagger">
            <div class="intro">
              <p class="eyebrow">{{ i.organizerName }} te invitó</p>
              <h1>Sumate al turno</h1>
            </div>
            <section class="card">
              <fi-turn-summary [club]="i.club" [court]="i.court" [startsAt]="i.startsAt" [endsAt]="i.endsAt" />
            </section>
            <section class="card share">
              <div>
                <p class="label">Tu parte</p>
                <p class="amount">{{ formatArs(i.sharePerPerson) }}</p>
              </div>
              <p class="how">
                @if (i.paymentMode === 'alias') {
                  Se la transferís a {{ i.organizerName }} por alias.
                } @else {
                  La pagás con Mercado Pago.
                }
                Son {{ i.players }} jugadores · quedan {{ i.placesLeft }} {{ i.placesLeft === 1 ? 'lugar' : 'lugares' }}.
              </p>
            </section>
          </div>
        }
      </main>

      @if (invite.value(); as i) {
        <footer class="flow-actions">
          <div aria-live="polite">
            @if (joinError(); as message) {
              <p class="alert alert-danger"><fi-icon name="alert" size="sm" />{{ message }}</p>
            }
          </div>
          @if (i.alreadyIn) {
            <a class="btn btn-primary btn-block" routerLink="/pago" [queryParams]="{ bookingId: i.bookingId }">
              <span>Ya estás adentro · Ver la reserva</span>
            </a>
          } @else if (!i.joinable) {
            <p class="closed">{{ i.placesLeft === 0 ? 'Ya están todos los lugares ocupados.' : 'Esta reserva ya no suma jugadores.' }}</p>
          } @else if (!auth.isAuthenticated()) {
            <a class="btn btn-primary btn-block" routerLink="/ingresar" [queryParams]="{ volver: router.url }">
              <fi-icon name="log-in" size="sm" /><span>Ingresá para sumarte</span>
            </a>
            <p class="closed">¿No tenés cuenta? <a class="link" routerLink="/registro">Creala en un minuto</a></p>
          } @else {
            <button type="button" class="btn btn-primary btn-block" [class.is-loading]="joining()" [attr.aria-busy]="joining()" (click)="join()">
              <span>Sumarme · {{ formatArs(i.sharePerPerson) }}</span>
            </button>
          }
        </footer>
      }
    </div>
  `,
  styles: `
    :host { display: block; }
    .blocks { display: grid; gap: var(--space-4); }
    .intro { display: grid; gap: var(--space-1); }
    .intro h1 { font-size: var(--text-2xl); font-weight: var(--weight-bold); }
    .eyebrow { font-size: var(--text-sm); font-weight: var(--weight-semibold); color: var(--color-primary); }
    .card { display: grid; gap: var(--space-3); padding: var(--space-5); border: 1px solid var(--color-border);
      border-radius: var(--radius-lg); background: var(--color-surface); }
    .label { font-size: var(--text-sm); font-weight: var(--weight-semibold); color: var(--color-text-muted); }
    .amount { font-size: var(--text-3xl); font-weight: var(--weight-bold); font-variant-numeric: tabular-nums; }
    .how { font-size: var(--text-sm); color: var(--color-text-muted); }
    .closed { text-align: center; font-size: var(--text-sm); color: var(--color-text-muted); }
  `,
})
export class JoinPage {
  private readonly bookings = inject(BookingsApi);
  protected readonly router = inject(Router);
  protected readonly auth = inject(AuthService);

  readonly code = input.required<string>();

  protected readonly invite = rxResource({
    params: () => ({ code: this.code(), signedIn: this.auth.isAuthenticated() }),
    stream: ({ params }) => this.bookings.invite(params.code),
  });
  protected readonly notFound = computed(() => {
    const error = this.invite.error();
    return !!error && ApiError.from(error).status === 404;
  });

  protected readonly joining = signal(false);
  protected readonly joinError = signal<string | null>(null);

  protected async join(): Promise<void> {
    if (this.joining()) return;
    this.joining.set(true);
    this.joinError.set(null);
    try {
      const view = await firstValueFrom(this.bookings.joinInvite(this.code()));
      await this.router.navigate(['/pago'], { queryParams: { bookingId: view.booking.id }, replaceUrl: true });
    } catch (error) {
      this.joinError.set(ApiError.from(error).message);
      this.invite.reload();
      this.joining.set(false);
    }
  }

  protected readonly formatArs = formatArs;
}
