import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { DomSanitizer } from '@angular/platform-browser';
import { ICONS, type IconName } from './icons';

/**
 * An SVG icon from the shared set. Decorative by default (hidden from screen readers);
 * pass `label` when the icon carries meaning on its own.
 */
@Component({
  selector: 'fi-icon',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<svg
    viewBox="0 0 24 24"
    fill="none"
    stroke="currentColor"
    stroke-width="2"
    stroke-linecap="round"
    stroke-linejoin="round"
    [innerHTML]="markup()"
  ></svg>`,
  host: {
    '[class]': '"fi-icon fi-icon--" + size()',
    '[attr.role]': 'label() ? "img" : null',
    '[attr.aria-label]': 'label()',
    '[attr.aria-hidden]': 'label() ? null : "true"',
  },
  styles: `
    :host {
      display: inline-flex;
      flex-shrink: 0;
      width: var(--icon-md);
      height: var(--icon-md);
    }
    :host(.fi-icon--sm) { width: var(--icon-sm); height: var(--icon-sm); }
    :host(.fi-icon--lg) { width: var(--icon-lg); height: var(--icon-lg); }
    svg { width: 100%; height: 100%; }
  `,
})
export class Icon {
  private readonly sanitizer = inject(DomSanitizer);

  readonly name = input.required<IconName>();
  readonly size = input<'sm' | 'md' | 'lg'>('md');
  readonly label = input<string | null>(null);

  // Trusted: the markup only comes from the constant ICONS table, never from user data.
  protected readonly markup = computed(() => this.sanitizer.bypassSecurityTrustHtml(ICONS[this.name()]));
}
