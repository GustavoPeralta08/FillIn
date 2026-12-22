import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { Icon } from '../icon/icon';
import type { IconName } from '../icon/icons';

/** Stand-in for a screen that isn't built yet: the page heading plus an empty state. */
@Component({
  selector: 'fi-page-placeholder',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <header class="header">
      <h1>{{ heading() }}</h1>
      @if (description()) {
        <p class="description">{{ description() }}</p>
      }
    </header>
    <section class="empty" aria-label="Contenido de la pantalla">
      <span class="badge"><fi-icon [name]="icon()" size="lg" /></span>
      <p class="empty-title">Esta pantalla está en construcción</p>
      <p class="empty-text">Muy pronto vas a poder usarla desde acá.</p>
    </section>
  `,
  styles: `
    :host {
      display: grid;
      gap: var(--space-6);
    }
    .header {
      display: grid;
      gap: var(--space-2);
    }
    h1 {
      font-size: var(--text-2xl);
      font-weight: var(--weight-bold);
    }
    .description {
      color: var(--color-text-muted);
      max-width: 60ch;
    }
    .empty {
      display: grid;
      justify-items: center;
      gap: var(--space-2);
      padding: var(--space-12) var(--space-6);
      border: 1px dashed var(--color-border-strong);
      border-radius: var(--radius-lg);
      background: var(--color-surface);
      text-align: center;
    }
    .badge {
      display: grid;
      place-items: center;
      width: 64px;
      height: 64px;
      margin-bottom: var(--space-2);
      border-radius: var(--radius-pill);
      background: var(--color-primary-soft);
      color: var(--color-on-primary-soft);
    }
    .empty-title {
      font-weight: var(--weight-semibold);
    }
    .empty-text {
      color: var(--color-text-muted);
      font-size: var(--text-sm);
    }
  `,
})
export class PagePlaceholder {
  readonly heading = input.required<string>();
  readonly description = input<string>();
  readonly icon = input<IconName>('calendar');
}
