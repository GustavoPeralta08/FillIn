import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { of } from 'rxjs';
import { ClubsApi, Icon } from '@fillin/shared';
import { ClubStore } from '../../core/club.store';
import { ClubStatus } from './club-status';

/** Summary. For now: where the club stands (pending / verified) and what to do next. */
@Component({
  selector: 'fi-club-dashboard-page',
  imports: [ClubStatus, Icon, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (store.club(); as club) {
      <div class="page">
        <header class="head">
          <h1>{{ club.name }}</h1>
          <p>{{ club.address }} · {{ club.area }}</p>
        </header>

        <fi-club-status [club]="club" [courtCount]="courts.hasValue() ? courts.value().length : null" (changed)="store.set($event)" />

        <section class="next" aria-labelledby="next-title">
          <h2 id="next-title">Próximos pasos</h2>
          <ul role="list">
            <li>
              <a routerLink="/canchas" class="next-item">
                <span class="next-icon" aria-hidden="true"><fi-icon name="clock" /></span>
                <span class="next-text"><strong>Horarios y precios</strong><span>Definí qué turnos ofrece cada cancha y cuánto salen.</span></span>
                <fi-icon name="chevron-right" size="sm" aria-hidden="true" />
              </a>
            </li>
            <li>
              <a routerLink="/cobros" class="next-item">
                <span class="next-icon" aria-hidden="true"><fi-icon name="wallet" /></span>
                <span class="next-text"><strong>Cobros con Mercado Pago</strong><span>Conectá tu cuenta para recibir los pagos de las reservas.</span></span>
                <fi-icon name="chevron-right" size="sm" aria-hidden="true" />
              </a>
            </li>
          </ul>
        </section>
      </div>
    }
  `,
  styleUrl: './club-dashboard.page.scss',
})
export class ClubDashboardPage {
  private readonly api = inject(ClubsApi);
  protected readonly store = inject(ClubStore);

  protected readonly courts = rxResource({
    params: () => this.store.club()?.id,
    stream: ({ params }) => (params ? this.api.courts(params) : of([])),
  });
}
