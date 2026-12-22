import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { ThemeService, type ThemePreference } from '../../core/theme/theme.service';
import { Icon } from '../icon/icon';
import type { IconName } from '../icon/icons';

interface ThemeOption {
  readonly value: ThemePreference;
  readonly label: string;
  readonly icon: IconName;
}

const OPTIONS: readonly ThemeOption[] = [
  { value: 'light', label: 'Claro', icon: 'sun' },
  { value: 'dark', label: 'Oscuro', icon: 'moon' },
  { value: 'system', label: 'Sistema', icon: 'monitor' },
];

/** Light / dark / system segmented control (an ARIA radio group with arrow-key navigation). */
@Component({
  selector: 'fi-theme-switcher',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    role: 'radiogroup',
    'aria-label': 'Tema',
    '[class.with-labels]': 'showLabels()',
    '[style.--selected]': 'selectedIndex()',
    '(keydown)': 'onKeydown($event)',
  },
  template: `
    <span class="thumb" aria-hidden="true"></span>
    @for (option of options; track option.value; let i = $index) {
      <button
        type="button"
        role="radio"
        class="option"
        [attr.aria-checked]="option.value === theme.preference()"
        [attr.aria-label]="showLabels() ? null : option.label"
        [attr.title]="showLabels() ? null : option.label"
        [tabIndex]="option.value === theme.preference() ? 0 : -1"
        (click)="select(option.value)"
      >
        <fi-icon [name]="option.icon" size="sm" />
        @if (showLabels()) {
          <span>{{ option.label }}</span>
        }
      </button>
    }
  `,
  styleUrl: './theme-switcher.scss',
})
export class ThemeSwitcher {
  protected readonly theme = inject(ThemeService);
  protected readonly options = OPTIONS;

  /** Text next to each icon (roomy places like the club sidebar). */
  readonly showLabels = input(false);

  protected readonly selectedIndex = computed(() => OPTIONS.findIndex((o) => o.value === this.theme.preference()));

  protected select(value: ThemePreference): void {
    this.theme.setPreference(value);
  }

  protected onKeydown(event: KeyboardEvent): void {
    const step = { ArrowRight: 1, ArrowDown: 1, ArrowLeft: -1, ArrowUp: -1 }[event.key];
    if (!step) return;
    event.preventDefault();
    const nextIndex = (this.selectedIndex() + step + OPTIONS.length) % OPTIONS.length;
    this.select(OPTIONS[nextIndex].value);
    (event.currentTarget as HTMLElement).querySelectorAll<HTMLButtonElement>('[role="radio"]')[nextIndex]?.focus();
  }
}
