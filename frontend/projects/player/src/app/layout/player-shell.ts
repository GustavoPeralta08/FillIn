import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AccountMenu } from './account-menu';
import {
  AuthService,
  Brand,
  Icon,
  NotificationsStore,
  ThemeSwitcher,
  focusMainOnNavigation,
  type IconName,
} from '@fillin/shared';

interface NavItem {
  readonly path: string;
  readonly label: string;
  readonly icon: IconName;
}

/** Top-level destinations (max 5 with Perfil, always icon + label). */
const NAV: readonly NavItem[] = [
  { path: '/reservar', label: 'Reservar', icon: 'search' },
  { path: '/partidos', label: 'Partidos', icon: 'users' },
  { path: '/mis-turnos', label: 'Mis turnos', icon: 'calendar-check' },
];
// Perfil is not in this list: it is always the last item (with the account menu), see the template.

/**
 * Player layout, mobile-first: top bar + content + bottom navigation (respecting the safe
 * areas of the native app). From 1024px the bottom bar becomes a side rail.
 */
@Component({
  selector: 'fi-player-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, Brand, Icon, ThemeSwitcher, AccountMenu],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './player-shell.html',
  styleUrl: './player-shell.scss',
})
export class PlayerShell {
  protected readonly auth = inject(AuthService);
  protected readonly nav = NAV;
  protected readonly unread = inject(NotificationsStore).unread;

  constructor() {
    focusMainOnNavigation();
  }
}
