import { ChangeDetectionStrategy, Component, computed, input, linkedSignal } from '@angular/core';
import { MediaUrlPipe } from '../../core/media/media-url.pipe';

/**
 * A person's round photo. Without one (or if it fails to load) it shows the placeholder: their initial on the brand
 * color, or a neutral silhouette when there's no name either. Decorative: the name next to it, or the control around
 * it, carries the accessible label.
 */
@Component({
  selector: 'fi-avatar',
  imports: [MediaUrlPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { 'aria-hidden': 'true', '[class]': "'size-' + size()" },
  template: `
    @if (src() && !failed()) {
      <img [src]="src() | fiMedia" alt="" (error)="failed.set(true)" draggable="false" />
    } @else if (initial()) {
      <span class="initial">{{ initial() }}</span>
    } @else {
      <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
        <path d="M19 21v-2a4 4 0 0 0-4-4H9a4 4 0 0 0-4 4v2" /><circle cx="12" cy="7" r="4" />
      </svg>
    }
  `,
  styles: `
    :host {
      --avatar-size: 34px;
      display: inline-grid;
      flex: none;
      place-items: center;
      width: var(--avatar-size);
      height: var(--avatar-size);
      overflow: hidden;
      border-radius: var(--radius-pill);
      background: var(--color-primary);
      color: var(--color-on-primary);
      font-size: calc(var(--avatar-size) * 0.42);
      font-weight: var(--weight-bold);
      line-height: 1;
      user-select: none;
    }
    :host(.size-sm) { --avatar-size: 28px; }
    :host(.size-lg) { --avatar-size: 96px; }
    img { width: 100%; height: 100%; object-fit: cover; }
    svg { width: 55%; height: 55%; }
  `,
})
export class Avatar {
  /** Photo URL ("/media/…" or absolute). */
  readonly src = input<string | null | undefined>(null);
  readonly name = input<string | null | undefined>(null);
  readonly size = input<'sm' | 'md' | 'lg'>('md');

  /** A broken image falls back to the placeholder; a new src gets another chance. */
  protected readonly failed = linkedSignal({ source: this.src, computation: () => false });
  protected readonly initial = computed(() => (this.name()?.trim() ?? '').charAt(0).toUpperCase());
}
