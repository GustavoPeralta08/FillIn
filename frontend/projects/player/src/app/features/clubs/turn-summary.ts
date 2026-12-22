import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import {
  Icon,
  cordobaDateOf,
  formatDayLong,
  formatDuration,
  formatTimeRange,
  sportLabel,
  type IsoDateTime,
  type SearchClub,
  type SearchCourt,
} from '@fillin/shared';

/** Club, court, day and time of a turn. Used on the turn detail and the payment screen. */
@Component({
  selector: 'fi-turn-summary',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="head">
      <span class="sport">{{ sport() }}</span>
      <p class="club">{{ club().name }}</p>
      <p class="court">{{ court().name }} · {{ court().indoor ? 'Techada' : 'Al aire libre' }}</p>
    </div>
    <dl class="rows">
      <div class="row">
        <dt><fi-icon name="calendar" size="sm" /><span class="visually-hidden">Día</span></dt>
        <dd class="capitalize">{{ day() }}</dd>
      </div>
      <div class="row">
        <dt><fi-icon name="clock" size="sm" /><span class="visually-hidden">Horario</span></dt>
        <dd>
          {{ time() }} <span class="muted">({{ duration() }})</span>
        </dd>
      </div>
      <div class="row">
        <dt><fi-icon name="map-pin" size="sm" /><span class="visually-hidden">Dirección</span></dt>
        <dd>
          {{ club().address }} <span class="muted">· {{ club().area }}</span>
        </dd>
      </div>
    </dl>
  `,
  styles: `
    :host { display: grid; gap: var(--space-4); }
    .head { display: grid; gap: 2px; }
    .sport {
      justify-self: start;
      margin-bottom: var(--space-2);
      padding: 2px var(--space-3);
      border-radius: var(--radius-pill);
      background: var(--color-primary-soft);
      color: var(--color-on-primary-soft);
      font-size: var(--text-xs);
      font-weight: var(--weight-bold);
      text-transform: uppercase;
      letter-spacing: 0.04em;
    }
    .club { font-size: var(--text-xl); font-weight: var(--weight-bold); line-height: var(--leading-tight); }
    .court { color: var(--color-text-muted); }
    .rows { display: grid; gap: var(--space-3); margin: 0; }
    .row { display: grid; grid-template-columns: auto 1fr; gap: var(--space-3); align-items: start; }
    dt { display: grid; place-items: center; width: 32px; height: 32px; border-radius: var(--radius-sm);
      background: var(--color-surface-sunken); color: var(--color-text-muted); }
    dd { margin: 0; align-self: center; font-weight: var(--weight-medium); }
    .capitalize::first-letter { text-transform: uppercase; }
    .muted { color: var(--color-text-muted); font-weight: var(--weight-regular); }
  `,
})
export class TurnSummary {
  readonly club = input.required<SearchClub>();
  readonly court = input.required<SearchCourt>();
  readonly startsAt = input.required<IsoDateTime>();
  readonly endsAt = input.required<IsoDateTime>();

  protected readonly sport = computed(() => sportLabel(this.court().sport, this.court().format));
  protected readonly day = computed(() => formatDayLong(cordobaDateOf(this.startsAt())));
  protected readonly time = computed(() => formatTimeRange(this.startsAt(), this.endsAt()));
  protected readonly duration = computed(() => formatDuration(this.startsAt(), this.endsAt()));
}
