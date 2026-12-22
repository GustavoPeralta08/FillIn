import { ChangeDetectionStrategy, Component, computed, inject, input, isDevMode, output, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiError, ClubsApi, Icon, type ClubResponse } from '@fillin/shared';

interface Milestone {
  readonly label: string;
  readonly detail?: string;
  readonly state: 'done' | 'current' | 'next';
}

/**
 * Where the club stands: "pending" until FillIn's team verifies it (platform_admin), then "verified" and visible
 * to players; or "rejected" with what to fix. Shown at the end of the sign-up and on the dashboard. In a dev build
 * it offers a shortcut to approve the club (the API only maps it in Development).
 */
@Component({
  selector: 'fi-club-status',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let c = club();
    <section
      class="status"
      [class.verified]="c.status === 'verified'"
      [class.rejected]="c.status === 'rejected'"
      aria-labelledby="club-status-title"
    >
      <div class="head">
        <span class="seal" aria-hidden="true">
          <fi-icon [name]="c.status === 'verified' ? 'shield-check' : c.status === 'rejected' ? 'alert' : 'hourglass'" />
        </span>
        <div class="head-text">
          <p class="chip">{{ chip() }}</p>
          <h2 id="club-status-title">{{ title() }}</h2>
          <p class="body">
            @switch (c.status) {
              @case ('verified') {
                Los jugadores ya pueden encontrar <strong>{{ c.name }}</strong> y reservar tus canchas.
              }
              @case ('rejected') {
                El equipo de FillIn necesita que corrijas algo antes de publicar <strong>{{ c.name }}</strong>.
                Cuando guardes los cambios, vuelve solo a revisión.
              }
              @default {
                El equipo de FillIn está revisando los datos de <strong>{{ c.name }}</strong>. Mientras tanto podés
                cargar horarios y precios; los jugadores lo van a ver cuando esté verificado.
              }
            }
          </p>
          @if (c.status === 'rejected' && c.rejectionReason) {
            <blockquote class="reason">
              <span class="reason-label">Qué hay que corregir</span>
              {{ c.rejectionReason }}
            </blockquote>
          }
        </div>
      </div>

      <ol class="steps">
        @for (m of milestones(); track m.label) {
          <li [class]="m.state" [attr.aria-current]="m.state === 'current' ? 'step' : null">
            <span class="dot" aria-hidden="true">
              @if (m.state === 'done') {
                <fi-icon name="check" size="sm" />
              }
            </span>
            <span class="label">
              <span class="visually-hidden">{{ m.state === 'done' ? 'Listo: ' : m.state === 'current' ? 'En curso: ' : 'Pendiente: ' }}</span>
              {{ m.label }}
              @if (m.detail) {
                <span class="detail">{{ m.detail }}</span>
              }
            </span>
          </li>
        }
      </ol>

      @if (devMode && c.status !== 'verified') {
        <div class="dev">
          <button type="button" class="btn btn-secondary btn-sm" [class.is-loading]="approving()" [attr.aria-busy]="approving()" (click)="devApprove()">
            <fi-icon name="shield-check" size="sm" /><span>Aprobar mi club (solo desarrollo)</span>
          </button>
          @if (devError(); as message) {
            <p class="field-error" role="alert"><fi-icon name="alert" size="sm" />{{ message }}</p>
          }
        </div>
      }
    </section>
  `,
  styleUrl: './club-status.scss',
})
export class ClubStatus {
  readonly club = input.required<ClubResponse>();
  /** Active courts, when known. */
  readonly courtCount = input<number | null>(null);
  /** The club after the dev shortcut approved it. */
  readonly changed = output<ClubResponse>();

  private readonly clubs = inject(ClubsApi);
  protected readonly devMode = isDevMode();
  protected readonly approving = signal(false);
  protected readonly devError = signal<string | null>(null);

  protected readonly chip = computed(() =>
    ({ verified: 'Verificado', rejected: 'Necesita cambios', pending: 'Pendiente de verificación' })[this.club().status],
  );
  protected readonly title = computed(() =>
    ({ verified: 'Tu club está verificado', rejected: 'Tu club necesita cambios', pending: 'Tu club está en revisión' })[
      this.club().status
    ],
  );

  protected async devApprove(): Promise<void> {
    if (this.approving()) return;
    this.approving.set(true);
    this.devError.set(null);
    try {
      this.changed.emit(await firstValueFrom(this.clubs.devApprove(this.club().id)));
    } catch (error) {
      const apiError = ApiError.from(error);
      this.devError.set(apiError.status === 404 ? 'Este atajo solo existe con la API en Development.' : apiError.message);
    } finally {
      this.approving.set(false);
    }
  }

  protected readonly milestones = computed<Milestone[]>(() => {
    const verified = this.club().status === 'verified';
    const courts = this.courtCount();
    return [
      { label: 'Cuenta creada y verificada', state: 'done' },
      { label: 'Datos del club', detail: `${this.club().address} · ${this.club().area}`, state: 'done' },
      {
        label: 'Canchas',
        detail: courts === null ? undefined : courts === 1 ? '1 cancha cargada' : `${courts} canchas cargadas`,
        state: courts === 0 ? 'current' : 'done',
      },
      {
        label: 'Verificación de FillIn',
        detail: verified ? undefined : this.club().status === 'rejected' ? 'Necesita cambios' : 'En revisión',
        state: verified ? 'done' : courts === 0 ? 'next' : 'current',
      },
      { label: 'Visible para los jugadores', state: verified ? 'done' : 'next' },
    ];
  });
}
