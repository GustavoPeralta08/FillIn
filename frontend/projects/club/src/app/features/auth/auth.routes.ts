import type { Routes } from '@angular/router';
import { authGuard, guestGuard } from '@fillin/shared';

export default [
  {
    path: 'ingresar',
    title: 'Ingresar',
    canActivate: [guestGuard('/')],
    loadComponent: () => import('./login.page').then((m) => m.LoginPage),
  },
  {
    // Second step of the sign-in (2FA code, or enrolling it the first time). Reached from /ingresar only.
    path: 'ingresar/dos-pasos',
    title: 'Verificación en dos pasos',
    canActivate: [guestGuard('/')],
    loadComponent: () => import('./two-factor.page').then((m) => m.TwoFactorPage),
  },
  {
    path: 'registro',
    title: 'Registrá tu club',
    canActivate: [guestGuard('/alta')],
    loadComponent: () => import('./register.page').then((m) => m.RegisterPage),
  },
  {
    // After sign-up (or a sign-in with unverified contacts): the OTP codes, then the club sign-up.
    path: 'verificar',
    title: 'Verificá tu cuenta',
    canActivate: [authGuard],
    data: { next: '/alta', brandSuffix: 'Club' },
    loadComponent: () => import('@fillin/shared').then((m) => m.VerifyPage),
  },
  {
    // "¿Olvidaste tu contraseña?" from the sign-in screen: sends the reset link.
    path: 'olvide-mi-contrasena',
    title: 'Recuperá tu contraseña',
    canActivate: [guestGuard('/')],
    data: { brandSuffix: 'Club', app: 'club' },
    loadComponent: () => import('@fillin/shared').then((m) => m.ForgotPasswordPage),
  },
  {
    // Opened from the emailed link: ?identifier=…&token=…
    path: 'restablecer',
    title: 'Elegí una contraseña nueva',
    data: { brandSuffix: 'Club' },
    loadComponent: () => import('@fillin/shared').then((m) => m.ResetPasswordPage),
  },
] satisfies Routes;
