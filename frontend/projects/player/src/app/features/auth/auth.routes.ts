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
    path: 'registro',
    title: 'Crear cuenta',
    canActivate: [guestGuard('/')],
    loadComponent: () => import('./register.page').then((m) => m.RegisterPage),
  },
  {
    // Right after sign-up (or a sign-in with unverified contacts): enter the OTP codes.
    path: 'verificar',
    title: 'Verificá tu cuenta',
    canActivate: [authGuard],
    data: { next: '/bienvenida' },
    loadComponent: () => import('@fillin/shared').then((m) => m.VerifyPage),
  },
  {
    // "¿Olvidaste tu contraseña?" from the sign-in screen: sends the reset link.
    path: 'olvide-mi-contrasena',
    title: 'Recuperá tu contraseña',
    canActivate: [guestGuard('/')],
    loadComponent: () => import('@fillin/shared').then((m) => m.ForgotPasswordPage),
  },
  {
    // Opened from the emailed link: ?identifier=…&token=…
    path: 'restablecer',
    title: 'Elegí una contraseña nueva',
    loadComponent: () => import('@fillin/shared').then((m) => m.ResetPasswordPage),
  },
] satisfies Routes;
