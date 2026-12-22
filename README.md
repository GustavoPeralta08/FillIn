# FillIn

**Book padel and football courts and fill your open matches in Córdoba, Argentina.**

FillIn connects players with clubs. Players find a free court, book and pay for it, and when they're short of
players they open the match to others at their level. Clubs manage their courts, schedules, prices and payments
from a web panel.

> Status: in active development. First market: Córdoba capital. UI in Spanish (Argentina), prices in ARS,
> timezone America/Argentina/Cordoba.

<!-- Screenshots: replace the placeholders below with real images (e.g. docs/screenshots/*.png). -->
| Player app | Club panel |
|---|---|
| ![Court search (player app)](docs/screenshots/player-search.png) | ![Schedule (club panel)](docs/screenshots/club-agenda.png) |
| ![Turn detail with court photos](docs/screenshots/player-turn-detail.png) | ![Courts, turns and photos](docs/screenshots/club-courts.png) |
| ![Open match](docs/screenshots/player-open-match.png) | ![Payments](docs/screenshots/club-payments.png) |

## Table of contents

- [Who it's for](#who-its-for)
- [Features](#features)
- [Tech stack](#tech-stack)
- [Architecture](#architecture)
- [Getting started (local)](#getting-started-local)
- [Project structure](#project-structure)
- [Testing](#testing)
- [Deployment](#deployment)
- [Roadmap / pending](#roadmap--pending)

## Who it's for

- **Players** (mobile-first web app): find and book a court for padel or football (5, 7 or 11-a-side), split the
  cost with friends, and join or create open matches by category.
- **Clubs** (desktop web panel): publish courts and turns, see the day's schedule and occupancy, block times, take
  payments through Mercado Pago and keep their club profile up to date.

## Features

### Player app
- **Court search** by sport, day, time range and club, with each court's free 1-hour turns, price and cover photo.
- **Booking** with a turn detail (court photo gallery, address, price per player). Booking can't overlap: PostgreSQL
  enforces it with an exclusion constraint, not only the code.
- **Payment modes**: pay the whole court, split it so each player pays their share, or have players transfer their
  share to the organizer's payment alias. Clubs that don't require online payment are paid at the club.
- **Open matches**: open a booking to other players, filtered by padel category; join by link or invitation code;
  see who's in and who has paid.
- **My bookings**, cancellation with the club's notice and deposit rules, and refunds when they apply.
- **Notifications**: in-app notification center, Web Push, and reminders before playing or when a share is unpaid.
- **Profile**: name, profile photo, padel category, payment alias, verified email and phone.
- Light, dark or system theme (saved per device).

### Club panel
- **Club onboarding** and review: new clubs stay pending until a FillIn admin approves them (admin screen included).
- **Courts and schedules**: courts by sport and format, weekly turns with peak pricing, time blocks, and up to
  10 photos per court.
- **Schedule** of the day's bookings, a summary dashboard and a subscribable **iCal calendar feed**.
- **Payments**: connect Mercado Pago and see what was charged.

### Accounts and security
- Registration with **email verification by one-time code**; the phone is optional and only verified by SMS once an
  SMS provider is configured (`Sms:Provider`, `Verification:RequirePhone`). Password reset by email.
- **Two-factor authentication (TOTP)**: optional for players, required for club and admin accounts.
- Short-lived JWT access tokens plus a refresh token in an `HttpOnly`, `SameSite=Strict` cookie with silent refresh.
- Rate limiting on sign-in endpoints, account lockout, strict CORS, HTTPS + HSTS behind the proxy, persisted Data
  Protection keys.

### Payments (Mercado Pago)
- **Checkout Pro** charged to a single collector, with FillIn's commission (marketplace fee).
- **Idempotent, signature-checked webhook** that confirms the booking when the payment is approved.
- Per-club Mercado Pago connection (OAuth) is in the code but not the default yet (see Roadmap).
- No card data ever touches FillIn: Mercado Pago handles the charge.

## Tech stack

| Layer | Technology |
|---|---|
| Frontend | Angular 22 (standalone components, signals, zoneless), two apps + a shared library |
| Backend | .NET 10, ASP.NET Core minimal APIs, C# |
| Data | PostgreSQL 19, Entity Framework Core (Npgsql), one schema per module |
| Auth | ASP.NET Core Identity + JWT, TOTP 2FA |
| Payments | Mercado Pago (Checkout Pro, webhooks) |
| Email | SMTP or Resend (a log provider in development) |
| Infra | Docker / Docker Compose, nginx, Coolify on a VPS |
| Mobile | Capacitor 8 (planned: the player app will be packaged for iOS and Android) |

## Architecture

A **modular monolith**: one deployable API, split into modules with clear boundaries. Each module owns its tables (its
own PostgreSQL schema and `DbContext`) and exposes its own endpoints; modules never read each other's tables and talk
through contracts in `FillIn.Shared`. That keeps the door open to extracting a module into its own service later.

| Module | Responsibility |
|---|---|
| **Identity** | Accounts, roles, email/phone verification, passwords, 2FA, sessions, profile and profile photo |
| **Clubs** | Clubs and their review, courts, weekly turns and prices, court photos, iCal feed |
| **Bookings** | Search, bookings and their overlap rule, payment plans, cancellations, invitations, reminders |
| **Matches** | Open matches: listing, joining, players and categories |
| **Payments** | Mercado Pago checkout, webhook, refunds, club connection and token renewal |
| **Notifications** | In-app notifications, Web Push, email and SMS senders |

```
 Player app (Angular)     Club panel (Angular)
          \                    /
           \---- /api, /media -/
                    |
          FillIn.Api (ASP.NET Core)
   Identity | Clubs | Bookings | Matches | Payments | Notifications
                    |
              PostgreSQL 19
```

## Getting started (local)

### Prerequisites
- **Docker Desktop** (PostgreSQL, the API and the .NET SDK all run in containers; no .NET install needed).
- **Node.js** (current release) and npm, for the Angular apps.

### 1. Database and API secrets

Secrets live in .NET user-secrets (id `fillin-api-dev`), never in the repo. With Docker they go in
`backend/docker/usersecrets/` (git-ignored), set through the SDK container:

```sh
cd backend
docker compose up -d postgres
docker compose --profile tools run --rm dotnet dotnet user-secrets set "ConnectionStrings:FillIn" "<connection string to the postgres service>" --project src/FillIn.Api
docker compose --profile tools run --rm dotnet dotnet user-secrets set "Jwt:SigningKey" "<32+ random bytes>" --project src/FillIn.Api
chmod 644 docker/usersecrets/fillin-api-dev/secrets.json   # the API container runs as a non-root user
```

Required to boot: `ConnectionStrings:FillIn`, `Jwt:SigningKey`. Optional:

| Keys | For |
|---|---|
| `MercadoPago:AccessToken`, `MercadoPago:PublicKey`, `MercadoPago:MarketplaceFeePercentage`, `Payments:MercadoPago:WebhookSecret` | Online payments (TEST credentials locally) |
| `Notifications:WebPush:Subject`, `PublicKey`, `PrivateKey` | Web Push |
| `Admin:DevAccount:Email`, `Admin:DevAccount:Password` | A FillIn admin account in development |
| `Email:Provider` and its credentials | Real emails (by default they're logged and saved to `backend/docker/outbox/`) |
| `FILLIN_PUBLIC_API_URL` (environment) | Public HTTPS URL of the API (e.g. a tunnel) so Mercado Pago's webhook can reach it |

The full list, with what each key does, is in [`backend/README-LOCAL.md`](backend/README-LOCAL.md).

### 2. Run the API

```sh
cd backend
docker compose up -d --build api     # PostgreSQL + Adminer + API (Development); migrations run on start
docker exec fillin-api dotnet FillIn.Api.dll seed   # optional: sample club, courts, photos, turns and accounts
```

The seed creates `club.demo@fillin.local` and `jugador.demo@fillin.local` (password printed by the command). It only
runs in Development.

### 3. Run the frontends

```sh
cd frontend
npm ci
npm run start:player    # http://localhost:4200
npm run start:club      # http://localhost:4300
```

Both dev servers forward `/api` and `/media` to the API (`proxy.conf.json`).

| What | URL |
|---|---|
| Player app | http://localhost:4200 |
| Club panel | http://localhost:4300 |
| API | http://localhost:5281 |
| API docs (Swagger, Development only) | http://localhost:5281/swagger |
| Health / readiness | http://localhost:5281/health, http://localhost:5281/health/ready |
| Adminer (database UI) | http://localhost:8080 |

## Project structure

```
.
├── backend/
│   ├── src/
│   │   ├── FillIn.Api/                  # host: Program.cs, migrations runner, health checks
│   │   ├── FillIn.Shared/               # cross-module contracts, storage, security, HTTP helpers
│   │   └── Modules/
│   │       ├── FillIn.Modules.Identity/
│   │       ├── FillIn.Modules.Clubs/
│   │       ├── FillIn.Modules.Bookings/
│   │       ├── FillIn.Modules.Matches/
│   │       ├── FillIn.Modules.Payments/
│   │       └── FillIn.Modules.Notifications/
│   ├── tests/                           # Identity, Bookings and Payments test projects + shared test host
│   ├── docker-compose.yml               # local: PostgreSQL, Adminer, API, SDK tools container
│   ├── Dockerfile                       # API image
│   └── README-LOCAL.md                  # local setup, config keys, operations (Spanish)
├── frontend/
│   ├── projects/
│   │   ├── player/                      # player app (mobile-first)
│   │   ├── club/                        # club panel (desktop)
│   │   └── shared/                      # @fillin/shared: API clients, auth, UI kit, theme tokens
│   ├── docker/                          # nginx config for the production images
│   └── Dockerfile                       # builds either app (APP=player|club) and serves it with nginx
├── docker-compose.prod.yml              # production stack (Coolify)
└── DEPLOY.md                            # deployment guide (Spanish)
```

## Testing

Backend (xUnit, against a real PostgreSQL in Docker; each test project creates throwaway databases):

```sh
cd backend
docker compose up -d postgres
docker compose --profile tools run --rm -T dotnet dotnet test FillIn.slnx
```

Frontend (Angular unit tests):

```sh
cd frontend
npm test
```

## Deployment

Production runs on a VPS with **Coolify** from `docker-compose.prod.yml`: the API, both apps behind nginx, and
PostgreSQL, with persistent volumes for the database, Data Protection keys and uploads. Migrations run on start and
every setting comes from environment variables.

See **[DEPLOY.md](DEPLOY.md)** for the step-by-step guide and the full list of variables.

## Roadmap / pending

- **SMS provider** (e.g. Twilio): the integration point is ready (`Sms:Provider`, an `INotificationSender`
  implementation). Until then phones are optional and unverified, and sign-up is verified by email only.
- **Mobile apps**: package the player app with Capacitor 8 (StatusBar, SplashScreen, safe areas, native push).
- **Per-club Mercado Pago (OAuth)** as the default payment routing, so each club gets paid directly.
- **End-to-end payment test** with Mercado Pago TEST credentials and a public webhook URL.
- **Object storage / CDN** for photos (today they're stored on a Docker volume).
- Coach role and its features.
