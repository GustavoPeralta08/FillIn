import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/** Placeholder logo + wordmark. Replace the mark when the real branding arrives. */
@Component({
  selector: 'fi-brand',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <span class="mark" aria-hidden="true"><span class="ball"></span></span>
    <span class="word">FillIn</span>
    @if (suffix()) {
      <span class="suffix">{{ suffix() }}</span>
    }
  `,
  styles: `
    :host {
      display: inline-flex;
      align-items: center;
      gap: var(--space-2);
      font-family: var(--font-display);
      font-weight: var(--weight-bold);
      font-size: var(--text-lg);
      letter-spacing: var(--tracking-tight);
      color: var(--color-text);
    }
    .mark {
      position: relative;
      width: 28px;
      height: 28px;
      border-radius: var(--radius-sm);
      background: var(--color-primary);
    }
    .ball {
      position: absolute;
      right: 5px;
      bottom: 5px;
      width: 10px;
      height: 10px;
      border-radius: var(--radius-pill);
      background: var(--color-accent);
    }
    .suffix {
      padding: 2px var(--space-2);
      border-radius: var(--radius-pill);
      background: var(--color-primary-soft);
      color: var(--color-on-primary-soft);
      font-size: var(--text-xs);
      font-weight: var(--weight-semibold);
      letter-spacing: 0;
    }
  `,
})
export class Brand {
  /** E.g. "Club" for the club panel. */
  readonly suffix = input<string>();
}
