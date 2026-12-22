import { inject } from '@angular/core';
import { AuthService, PushService } from '@fillin/shared';

/**
 * The player app's "Cerrar sesión": turns off push on this device (a shared phone must stop getting this player's
 * notifications), then AuthService.logout(), which clears the tokens, revokes the refresh token (and its cookie)
 * on the API and goes to the sign-in screen. Call it in an injection context.
 */
export function injectSignOut(): () => Promise<void> {
  const auth = inject(AuthService);
  const push = inject(PushService);
  return async () => {
    if (push.state() === 'on') await push.disable().catch(() => undefined);
    await auth.logout();
  };
}
