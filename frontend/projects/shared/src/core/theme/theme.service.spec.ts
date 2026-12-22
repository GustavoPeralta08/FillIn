import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ThemeService } from './theme.service';

/** A controllable prefers-color-scheme media query. */
function stubSystemTheme(dark: boolean) {
  const listeners: ((event: { matches: boolean }) => void)[] = [];
  const query = {
    matches: dark,
    addEventListener: (_: string, listener: (event: { matches: boolean }) => void) => listeners.push(listener),
  };
  vi.stubGlobal('matchMedia', () => query);
  return (nowDark: boolean) => listeners.forEach((listener) => listener({ matches: nowDark }));
}

describe('ThemeService', () => {
  beforeEach(() => {
    localStorage.clear();
    document.documentElement.removeAttribute('data-theme');
    document.documentElement.style.setProperty('--color-bar', '#123456');
  });

  afterEach(() => vi.unstubAllGlobals());

  it('follows the system by default, including later changes', () => {
    const changeSystem = stubSystemTheme(true);
    const theme = TestBed.inject(ThemeService);
    TestBed.tick();

    expect(theme.preference()).toBe('system');
    expect(document.documentElement.dataset['theme']).toBe('dark');

    changeSystem(false);
    TestBed.tick();
    expect(document.documentElement.dataset['theme']).toBe('light');
  });

  it('applies and persists the user choice, and sets the meta theme-color from the token', () => {
    stubSystemTheme(false);
    const theme = TestBed.inject(ThemeService);

    theme.setPreference('dark');
    TestBed.tick();

    expect(document.documentElement.dataset['theme']).toBe('dark');
    expect(localStorage.getItem('fillin.theme')).toBe('dark');
    expect(document.querySelector<HTMLMetaElement>('meta[name="theme-color"]')?.content).toBe('#123456');
  });

  it('restores the saved choice and forgets it when going back to system', () => {
    stubSystemTheme(true);
    localStorage.setItem('fillin.theme', 'light');
    const theme = TestBed.inject(ThemeService);
    TestBed.tick();
    expect(document.documentElement.dataset['theme']).toBe('light');

    theme.setPreference('system');
    TestBed.tick();
    expect(localStorage.getItem('fillin.theme')).toBeNull();
    expect(document.documentElement.dataset['theme']).toBe('dark');
  });
});
