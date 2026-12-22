import { DOCUMENT, Injectable, computed, effect, inject, signal } from '@angular/core';

export type ThemePreference = 'light' | 'dark' | 'system';
export type ResolvedTheme = 'light' | 'dark';

const STORAGE_KEY = 'fillin.theme';
const PREFERENCES: readonly ThemePreference[] = ['light', 'dark', 'system'];

/**
 * Light / dark mode. Follows the system by default; the user's choice is persisted.
 * Applies it as <html data-theme>, color-scheme, and <meta name="theme-color"> (taken from the
 * --color-bar token, so no color is hardcoded here).
 */
@Injectable({ providedIn: 'root' })
export class ThemeService {
  private readonly document = inject(DOCUMENT);
  private readonly window = this.document.defaultView;
  private readonly systemQuery = this.window?.matchMedia?.('(prefers-color-scheme: dark)');

  private readonly systemTheme = signal<ResolvedTheme>(this.systemQuery?.matches ? 'dark' : 'light');

  /** What the user picked. */
  readonly preference = signal<ThemePreference>(this.readStored());

  /** What is actually shown. */
  readonly theme = computed<ResolvedTheme>(() =>
    this.preference() === 'system' ? this.systemTheme() : (this.preference() as ResolvedTheme),
  );

  constructor() {
    this.systemQuery?.addEventListener('change', (event) => this.systemTheme.set(event.matches ? 'dark' : 'light'));

    effect(() => this.apply(this.theme()));
    effect(() => this.store(this.preference()));
  }

  setPreference(preference: ThemePreference): void {
    this.preference.set(preference);
  }

  private apply(theme: ResolvedTheme): void {
    const root = this.document.documentElement;
    root.dataset['theme'] = theme;

    const barColor = this.window?.getComputedStyle(root).getPropertyValue('--color-bar').trim();
    if (!barColor) return;

    let meta = this.document.querySelector<HTMLMetaElement>('meta[name="theme-color"]');
    if (!meta) {
      meta = this.document.createElement('meta');
      meta.name = 'theme-color';
      this.document.head.appendChild(meta);
    }
    meta.content = barColor;
    // TODO (Capacitor step): also set the native status bar style/color with @capacitor/status-bar.
  }

  private readStored(): ThemePreference {
    try {
      const stored = this.window?.localStorage.getItem(STORAGE_KEY) as ThemePreference | null;
      return stored && PREFERENCES.includes(stored) ? stored : 'system';
    } catch {
      return 'system'; // Storage blocked (private mode, strict settings).
    }
  }

  private store(preference: ThemePreference): void {
    try {
      if (preference === 'system') this.window?.localStorage.removeItem(STORAGE_KEY);
      else this.window?.localStorage.setItem(STORAGE_KEY, preference);
    } catch {
      // Not persisted; the choice still applies for this visit.
    }
  }
}
