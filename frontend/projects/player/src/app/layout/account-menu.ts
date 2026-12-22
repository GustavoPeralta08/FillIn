import { ChangeDetectionStrategy, Component, ElementRef, inject, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, NavigationStart, Router, RouterLink } from '@angular/router';
import { AuthService, Avatar, Icon } from '@fillin/shared';
import { filter } from 'rxjs';
import { injectSignOut } from '../core/sign-out';

/**
 * The last item of the player's navigation (end of the bottom bar on phones, the very bottom of the side rail on
 * desktop): the player's photo and "Perfil". It opens a small menu with the profile and "Cerrar sesión". Closes on
 * Escape, an outside click or navigation; arrow keys move between the items.
 */
@Component({
  selector: 'fi-account-menu',
  imports: [Avatar, Icon, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <button
      #accountButton
      type="button"
      class="account-button"
      [class.is-active]="onProfile() || menuOpen()"
      aria-haspopup="menu"
      [attr.aria-expanded]="menuOpen()"
      aria-controls="menu-cuenta"
      [attr.aria-current]="onProfile() ? 'page' : null"
      [attr.aria-label]="'Perfil y cuenta de ' + (auth.user()?.name || 'tu usuario')"
      (click)="toggleMenu()"
    >
      <span class="indicator" aria-hidden="true"></span>
      <fi-avatar class="account-avatar" size="sm" [src]="auth.user()?.picture" [name]="auth.user()?.name" />
      <span class="account-label">Perfil</span>
    </button>
    @if (menuOpen()) {
      <div id="menu-cuenta" class="menu" role="menu" aria-label="Tu cuenta" (keydown)="menuKeydown($event)">
        <div class="menu-head" role="presentation">
          <fi-avatar [src]="auth.user()?.picture" [name]="auth.user()?.name" />
          <p class="menu-name">{{ auth.user()?.name || 'Tu cuenta' }}</p>
        </div>
        <a class="menu-item" role="menuitem" routerLink="/perfil" (click)="closeMenu()">
          <fi-icon name="user" size="sm" /><span>Mi perfil</span>
        </a>
        <button type="button" class="menu-item danger" role="menuitem" [attr.aria-busy]="signingOut()" (click)="signOut()">
          <fi-icon name="log-out" size="sm" /><span>{{ signingOut() ? 'Cerrando sesión…' : 'Cerrar sesión' }}</span>
        </button>
      </div>
    }
  `,
  styleUrl: './account-menu.scss',
  host: {
    '(document:keydown.escape)': 'closeMenu(true)',
    '(document:click)': 'outsideClick($event)',
  },
})
export class AccountMenu {
  protected readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  protected readonly menuOpen = signal(false);
  protected readonly signingOut = signal(false);
  /** Highlights the item like the other tabs while on the profile. */
  protected readonly onProfile = signal(this.isProfile(this.router.url));
  private readonly signOutNow = injectSignOut();
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly accountButton = viewChild<ElementRef<HTMLButtonElement>>('accountButton');

  constructor() {
    this.router.events.pipe(takeUntilDestroyed()).subscribe((e) => {
      if (e instanceof NavigationStart) this.menuOpen.set(false);
      if (e instanceof NavigationEnd) this.onProfile.set(this.isProfile(e.urlAfterRedirects));
    });
  }

  protected toggleMenu(): void {
    this.menuOpen.update((open) => !open);
    if (this.menuOpen()) {
      setTimeout(() => this.host.nativeElement.querySelector<HTMLElement>('#menu-cuenta [role=menuitem]')?.focus());
    }
  }

  protected closeMenu(returnFocus = false): void {
    if (!this.menuOpen()) return;
    this.menuOpen.set(false);
    if (returnFocus) this.accountButton()?.nativeElement.focus();
  }

  protected outsideClick(event: MouseEvent): void {
    if (this.menuOpen() && !this.host.nativeElement.contains(event.target as Node)) {
      this.menuOpen.set(false);
    }
  }

  /** Arrow keys move between the menu items (WAI-ARIA menu pattern). */
  protected menuKeydown(event: KeyboardEvent): void {
    if (event.key !== 'ArrowDown' && event.key !== 'ArrowUp') return;
    event.preventDefault();
    const items = [...this.host.nativeElement.querySelectorAll<HTMLElement>('#menu-cuenta [role=menuitem]')];
    const current = items.indexOf(document.activeElement as HTMLElement);
    const next = (current + (event.key === 'ArrowDown' ? 1 : -1) + items.length) % items.length;
    items[next]?.focus();
  }

  protected async signOut(): Promise<void> {
    if (this.signingOut()) return;
    this.signingOut.set(true);
    try {
      await this.signOutNow();
    } finally {
      this.signingOut.set(false);
      this.menuOpen.set(false);
    }
  }

  private isProfile(url: string): boolean {
    return url === '/perfil' || url.startsWith('/perfil/') || url.startsWith('/perfil?');
  }
}
