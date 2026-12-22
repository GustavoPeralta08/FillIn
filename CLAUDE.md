# FillIn — project rules

You are acting as a senior full-stack developer on "FillIn", an app to book padel and
football (5/7/11-a-side) courts and to organize open matches in Córdoba, Argentina.

These rules apply to every task in this repo. We work step by step: the human asks for
one module or one screen at a time. Do not build more than what is asked in each message.

## Product context

- Two user types: player (mobile app) and club (web panel). Also coach and admin roles.
- A player books and pays for a court, and can create or join "open matches" by category
  that are short of players.
- A club manages courts, schedules, prices and sees its occupancy.
- Market first: Córdoba capital. UI language: Spanish (Argentina, voseo). Currency ARS.
  Timezone America/Argentina/Cordoba.

## Stack (use these versions, not others)

- Backend: .NET 10 (ASP.NET Core Web API), C#. Entity Framework Core with Npgsql.
- Database: PostgreSQL 19.
- Web frontend and app base: Angular 22 (standalone components, signals, zoneless).
- Mobile app: the same Angular app packaged with Capacitor 8 (iOS and Android).
- Auth: ASP.NET Core Identity + JWT (short access token + refresh token).
- Payments: Mercado Pago (Split Payments 1:1 / marketplace), OAuth per club.

## Architecture

- Start as a MODULAR MONOLITH in .NET, with clear domain module boundaries:
  Identity, Clubs, Bookings, Matches, Payments, Notifications.
- Each module owns its tables and exposes its endpoints. No module reaches into another
  module's tables; they talk through internal services/events.
- Keep the code ready to later extract modules into microservices without a rewrite
  (clear interfaces, no coupling between modules).

## Code quality

- Readable code. Code identifiers in English; UI text in Spanish (Argentina).
- Don't invent libraries: if something is missing, say so.
- Write tests for Bookings and Payments.
- Never store card data: Mercado Pago handles the charge.
- After each step, explain in one or two lines what you did; don't dump all the code
  unless asked.

## Critical business rule

- There can never be two bookings for the same court at overlapping times. Enforce this
  in the database (PostgreSQL exclusion constraint with a tstzrange range type and the
  btree_gist extension), not only in code.

## UI/UX rules (apply to every screen)

- Use the installed skills for UI work: "UI UX pro max", the taste skills, and the
  design/motion principles skill. Apply them for layout, visual hierarchy, spacing,
  typography, and especially micro-interactions and transitions.
- Mobile-first for the player app; a comfortable desktop layout for the club panel.
- Keep colors and typography in one place (theme tokens) so branding can change later;
  use placeholders for now.
- Support light and dark mode from day one through the tokens: every color comes from a
  token that has a light and a dark value, no hardcoded colors. Follow the system setting
  by default and let the user override it (light / dark / system) with a persisted choice.
- After building a screen, verify it with Playwright (installed): take a screenshot, run a
  basic interaction test, and fix layout or console errors before moving on.

## Mobile (Capacitor)

- The player app is packaged with Capacitor 8; the club panel stays web-only.
- Use the StatusBar and SplashScreen plugins, respect the device system light/dark
  setting, and handle safe-area insets with CSS env(safe-area-inset-*).
- Detect native vs web (Capacitor.isNativePlatform) to adjust behavior where needed.

## Security

- Don't build auth from scratch — use ASP.NET Core Identity.
- Verify phone and email with an OTP at registration.
- 2FA is optional for players (off by default) and recommended for club and admin accounts.
- HTTPS everywhere; throttle login attempts; store tokens securely on device.

## Local setup and secrets

- Never commit secrets. In development they live in .NET user-secrets (UserSecretsId `fillin-api-dev`); in production in
  environment variables / a key vault. Required to boot: `ConnectionStrings:FillIn` and `Jwt:SigningKey`.
- The full checklist, the list of config keys and the exact commands are in `backend/README-LOCAL.md`
  ("Secretos y configuración" and "Arrancar la API en local desde cero"). Keep that list updated when you add a config key.
- Smart App Control blocks the SDK on the Windows host: run dotnet through the compose `tools` profile.
