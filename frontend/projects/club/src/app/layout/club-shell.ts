import { ChangeDetectionStrategy, Component, ElementRef, inject, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRouteSnapshot, NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService, Brand, Icon, ThemeSwitcher, focusMainOnNavigation, type IconName } from '@fillin/shared';
import { filter, map } from 'rxjs';
import { ClubStore } from '../core/club.store';

interface NavItem {
  readonly path: string;
  readonly label: string;
  readonly icon: IconName;
  readonly exact?: boolean;
}

const NAV: readonly NavItem[] = [
  { path: '/', label: 'Resumen', icon: 'dashboard', exact: true },
  { path: '/agenda', label: 'Agenda', icon: 'calendar' },
  { path: '/canchas', label: 'Canchas y horarios', icon: 'court' },
  { path: '/cobros', label: 'Cobros', icon: 'wallet' },
  { path: '/mi-club', label: 'Mi club', icon: 'building' },
];

/**
 * Club panel layout for large screens: fixed side menu + top bar with the page title.
 * Below 1024px the menu becomes a drawer opened from the top bar.
 */
@Component({
  selector: 'fi-club-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, Brand, Icon, ThemeSwitcher],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './club-shell.html',
  styleUrl: './club-shell.scss',
  host: { '(document:keydown.escape)': 'closeMenu(true)' },
})
export class ClubShell {
  private readonly router = inject(Router);
  protected readonly auth = inject(AuthService);
  protected readonly nav = NAV;
  protected readonly club = inject(ClubStore);
  protected readonly menuOpen = signal(false);

  private readonly menuButton = viewChild<ElementRef<HTMLButtonElement>>('menuButton');
  private readonly sidebar = viewChild<ElementRef<HTMLElement>>('sidebar');

  /** The current page's title (from the route), shown in the top bar. */
  protected readonly pageTitle = toSignal(
    this.router.events.pipe(
      filter((event) => event instanceof NavigationEnd),
      map(() => this.deepestTitle(this.router.routerState.snapshot.root)),
    ),
    { initialValue: this.deepestTitle(this.router.routerState.snapshot.root) },
  );

  constructor() {
    focusMainOnNavigation();
    void this.club.load().catch(() => undefined);
    this.router.events
      .pipe(
        filter((event) => event instanceof NavigationEnd),
        takeUntilDestroyed(),
      )
      .subscribe(() => this.menuOpen.set(false));
  }

  protected openMenu(): void {
    this.menuOpen.set(true);
    requestAnimationFrame(() => this.sidebar()?.nativeElement.querySelector<HTMLElement>('a, button')?.focus());
  }

  protected closeMenu(returnFocus = false): void {
    if (!this.menuOpen()) return;
    this.menuOpen.set(false);
    if (returnFocus) this.menuButton()?.nativeElement.focus();
  }

  private deepestTitle(route: ActivatedRouteSnapshot): string {
    let title = route.title ?? '';
    for (let child = route.firstChild; child; child = child.firstChild) {
      title = child.title ?? title;
    }
    return title;
  }
}
