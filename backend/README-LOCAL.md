# FillIn backend: local environment (Docker)

PostgreSQL 19 and the .NET 10 SDK run in Linux containers. Nothing unsigned is loaded on
Windows, so Smart App Control can stay On. Run everything from `C:\FillIn\backend`.

## Requirements
Docker Desktop running (`docker info` must answer). Optional: copy `.env.example` to `.env`
to change user/password/ports (the defaults work).

## Start / stop
```
docker compose up -d          # PostgreSQL 19 (localhost:5433) + Adminer (http://localhost:8080)
docker compose ps             # postgres should be "healthy"
docker compose stop           # stop, keep data
docker compose down           # remove containers, keep data (named volume fillin-pgdata)
docker compose down -v        # remove containers AND all data
```
Adminer: System PostgreSQL, Server `postgres`, user `fillin`, password `fillin_dev_password`, database `fillin`.
`btree_gist` is enabled by `docker/postgres-init/01-extensions.sql` on the first start of an
empty volume (after `down -v` it is recreated).

## Connection string
The API reads `ConnectionStrings:FillIn`; ASP.NET maps the environment variable
`ConnectionStrings__FillIn` onto it and it wins over appsettings.
- Inside the `dotnet` container it is already set to `Host=postgres;...`.
- On the host (not usable while Smart App Control blocks the DLLs, listed for other machines):
  `$env:ConnectionStrings__FillIn = "Host=localhost;Port=5433;Database=fillin;Username=fillin;Password=<POSTGRES_PASSWORD>"`

## Migrations (inside the container)
```
docker compose --profile tools run --rm dotnet dotnet tool restore
docker compose --profile tools run --rm dotnet dotnet ef migrations add InitialCreate --context BookingsDbContext --project src/Modules/FillIn.Modules.Bookings --startup-project src/FillIn.Api --output-dir Persistence/Migrations
```
Repeat with `IdentityModuleDbContext`, `ClubsDbContext`, `PaymentsDbContext`, `NotificationsDbContext`
and each module's project. Apply to the container database:
```
docker compose --profile tools run --rm dotnet dotnet ef database update --context BookingsDbContext --project src/Modules/FillIn.Modules.Bookings --startup-project src/FillIn.Api
```
(or just start the API: `Database:MigrateOnStartup` applies every module's migrations.)
The generated migrations are written to your source folder (bind mount).

## Tests
```
docker compose --profile tools run --rm dotnet dotnet test FillIn.slnx
docker compose --profile tools run --rm dotnet dotnet test tests/FillIn.Modules.Bookings.Tests --filter "FullyQualifiedName~Concurr"
```
`FILLIN_TEST_DB` points at the container; each test class creates and drops its own
`fillin_test_<guid>` database.

## Run the API
```
docker compose --profile tools run --rm --service-ports dotnet dotnet run --project src/FillIn.Api --urls http://0.0.0.0:5000
```

## Estado de los módulos (backend)

- **Cancelación**: `POST /api/bookings/{id}/cancel` (quien organizó) y `POST /api/matches/{id}/cancel`. Reembolsa por Payments según la política del club (`CancellationNoticeHours`).
- **Seña**: `Club.DepositPercentage` (0 = se cobra el 100 %), congelada en cada reserva.
- **Confirmación por club**: `Club.RequiresOnlinePayment` (por defecto `true`; se cambia en `PUT /api/clubs/{id}` con `requiresOnlinePayment`). Si es `true`: la reserva queda retenida 10 min y se confirma al pagar la seña. Si es `false`: se confirma al crearse, sin retención, y se cobra en el club (modo `offline`; el club la marca cobrada).
- **Partidos abiertos**: nunca se cancelan por no completarse; se juegan en su horario (los lugares pueden cubrirse fuera de la app). Anotarse no exige pago y nadie pierde el lugar por no pagar. El pago en la app (completo/dividido/alias) es opcional. `fillDeadline` es solo el límite para anotarse o salirse desde la app. Un club con pago online obligatorio retiene el partido hasta que quien organiza paga su seña; recién ahí se puede anotar gente.
- **Liberación automática**: `HoldReleaser` solo libera retenciones vencidas (reservas o partidos que esperan la seña).
- **Bloqueos**: son reservas con `source = 'block'` en Bookings (`/api/clubs/{clubId}/courts/{courtId}/blocks`), así que la misma exclusion constraint evita solapamientos. La tabla `clubs.blocks` se elimina (migración `MoveBlocksToBookings`; no copia datos: no había bloqueos en producción).
- **Recuperar contraseña**: `POST /api/auth/password/forgot` y `/password/reset`. El link va por email; por SMS solo a un celular verificado y con proveedor de SMS.
- **Celular y SMS** (`Sms:Provider`, `Verification:RequirePhone`):
  - `Sms:Provider=None` (por defecto, también en producción): no se mandan SMS. El email es obligatorio y es lo único que se verifica al registrarse; el celular es opcional, queda **sin verificar** y se carga o borra desde el perfil sin código (`PUT /api/me/phone`). `POST /api/auth/otp/request` con canal teléfono responde `409 sms_unavailable`.
  - `Sms:Provider=Log`: solo Development. Escribe cada SMS (con el código) en el log, para probar la verificación del celular; en Production la API no arranca con él.
  - `Verification:RequirePhone=true`: obliga a verificar el celular después de registrarse. Necesita un proveedor de SMS; si no hay, la API no arranca.
  - Las apps preguntan qué pedir con `GET /api/auth/verification` (público): `{ phoneVerificationAvailable, phoneVerificationRequired }`.
  - Sumar un proveedor real (p. ej. Twilio): un valor nuevo en `SmsProvider` y sus credenciales en `SmsOptions`, una implementación de `INotificationSender` en `Modules/FillIn.Modules.Notifications/Sms/` (una llamada HTTP a la API del proveedor) y su caso en `AddSms()`.
- Pendiente: persistir el key ring de Data Protection (hoy se pierde al reiniciar: invalida tokens de reseteo y de vendedor).

## Fotos de canchas

- Subir (club admin del club): `POST /api/clubs/{clubId}/courts/{courtId}/images`, `multipart/form-data` con el campo `file`. Borrar: `DELETE .../images/{imageId}`. La primera foto es la portada.
- Validación: solo JPG, PNG o WebP (se mira el contenido, no el nombre ni el Content-Type), máximo 5 MB (`Clubs:Images:MaxBytes`) y 10 fotos por cancha (`Clubs:Images:MaxPerCourt`).
- Se ven en `GET /api/courts/search` y en los detalles de reserva/partido (`court.images`), en `GET /api/clubs/{id}/courts` (panel) y en el nuevo detalle público `GET /api/courts/{courtId}`.
- Almacenamiento (`Storage:*`): `Provider=Local` guarda en `Storage:LocalPath` (por defecto `uploads/`, ignorado por git) y lo sirve la API en `/media`. En producción poné `Storage:PublicBaseUrl` con la URL del CDN. Para object storage hay que registrar una implementación propia de `IFileStorage` (no se incluye ningún adaptador S3/GCS todavía).
- En el front, `ng serve` de las dos apps reenvía `/api` y `/media` a la API (`proxy.conf.json`): si ya tenías los servidores levantados, reinicialos.

## Foto de perfil

- Subir o cambiar (usuario logueado): `POST /api/me/avatar`, `multipart/form-data` con el campo `file`. Quitar: `DELETE /api/me/avatar` (vuelve el placeholder con la inicial).
- Misma validación por contenido (JPG, PNG o WebP); máximo 2 MB (`Profile:Avatar:MaxBytes`). Se guarda con el mismo `IFileStorage` que las fotos de canchas (`avatars/{userId}/…`) y se borra la anterior.
- Llega como `avatarUrl` en `GET /api/me`, como claim `picture` en el access token (el front refresca la sesión después de cambiarla) y como `avatarUrl` de cada jugador en el detalle de partido y en el plan de pago.

## Datos de ejemplo (solo Development)

- Comando: `docker exec fillin-api dotnet FillIn.Api.dll seed` (con la API levantada en Development). Aplica migraciones, carga y termina; se puede correr de nuevo sin duplicar nada.
- Fuera de Development no carga nada: muestra un error y sale con código 1.
- Carga: el club «Club Demo FillIn» ya aprobado (Nueva Córdoba), las canchas «Pádel 1», «Pádel 2» y «Fútbol 5» con una foto generada cada una, turnos de 1 hora de 08:00 a 23:00 todos los días (más caros desde las 18:00), y dos cuentas verificadas:
  - `club.demo@fillin.local` (dueño del club; en el panel pide 2FA: usá «Saltear verificación (dev)»).
  - `jugador.demo@fillin.local` (jugador).
- Contraseña de las dos: `Demo12345`, o la de `DevSeed:Password` en user-secrets. Si corrés el seed otra vez, la contraseña se restablece.

## Secretos y configuración

**Nada secreto va en archivos del repo.** En desarrollo se usan *user-secrets* (carpeta `docker/usersecrets/`, ignorada por git, montada en el contenedor `dotnet`); en producción, variables de entorno o el key vault del hosting (`Seccion__Clave`).

```bash
# Desarrollo (desde C:\FillIn\backend)
docker compose --profile tools run --rm dotnet dotnet user-secrets set "Jwt:SigningKey" "<32+ bytes aleatorios>" --project src/FillIn.Api
docker compose --profile tools run --rm dotnet dotnet user-secrets set "ConnectionStrings:FillIn" "Host=localhost;Port=5433;Database=fillin;Username=fillin;Password=..." --project src/FillIn.Api
docker compose --profile tools run --rm dotnet dotnet user-secrets set "Payments:MercadoPago:ClientId" "..." --project src/FillIn.Api
docker compose --profile tools run --rm dotnet dotnet user-secrets set "Payments:MercadoPago:ClientSecret" "..." --project src/FillIn.Api
docker compose --profile tools run --rm dotnet dotnet user-secrets set "Payments:MercadoPago:WebhookSecret" "..." --project src/FillIn.Api
docker compose --profile tools run --rm dotnet dotnet user-secrets list --project src/FillIn.Api
```

| Qué | Clave (user-secrets) | Producción (variable de entorno) |
|---|---|---|
| Base de datos | `ConnectionStrings:FillIn` | `ConnectionStrings__FillIn` |
| Firma de JWT | `Jwt:SigningKey` | `Jwt__SigningKey` |
| Mercado Pago | `Payments:MercadoPago:ClientId/ClientSecret/WebhookSecret` | `Payments__MercadoPago__ClientSecret` … |
| Cert. que cifra las llaves | `DataProtection:CertificatePassword` | `DataProtection__CertificatePassword` |
| Email por SMTP | `Email:Smtp:Username`, `Email:Smtp:Password` | `Email__Smtp__Username`, `Email__Smtp__Password` |
| Email por Resend | `Email:Resend:ApiKey` | `Email__Resend__ApiKey` |

### Email (verificación de cuenta y "olvidé mi contraseña")
Todo email sale por `IEmailSender` (contrato en `FillIn.Shared/Email`, implementaciones en el módulo Notifications). Plantillas HTML + texto en `Identity/Application/Emails/IdentityEmails.cs` (marco común: `FillIn.Shared/Email/EmailLayout.cs`).

- **Desarrollo (`Email:Provider=Log`, el valor por defecto):** no hace falta SMTP. Cada email completo (asunto, código, enlace) se escribe en el log: `docker logs fillin-api 2>&1 | grep -A12 "DEV EMAIL"`. Además se guarda el HTML en `backend/docker/outbox/` para verlo en el navegador.
- **Producción:** `Log` **no arranca** en Production (la validación de opciones frena la API). Elegí un proveedor:

| Clave | Valor | Dónde |
|---|---|---|
| `Email:Provider` | `Smtp` o `Resend` | variable de entorno `Email__Provider` |
| `Email:FromAddress`, `Email:FromName` | p. ej. `no-reply@fillin.com.ar`, `FillIn` (dominio verificado en el proveedor) | variable de entorno |
| `Email:Smtp:Host`, `Port` (587), `EnableSsl` (true) | servidor SMTP (STARTTLS; el 465 con TLS implícito no está soportado) | variable de entorno |
| `Email:Smtp:Username`, `Email:Smtp:Password` | **secreto** | user-secrets / key vault |
| `Email:Resend:ApiKey` | **secreto** (`re_...`) | user-secrets / key vault |
| `PasswordReset:LinkBase`, `PasswordReset:ClubLinkBase` | URL de `/restablecer` en la app y en el panel | variable de entorno |

SendGrid y Mailgun funcionan con `Provider=Smtp` (usuario/clave SMTP que da cada uno). Para probar SMTP en local: `docker compose --profile tools run --rm dotnet dotnet user-secrets set "Email:Provider" "Smtp" --project src/FillIn.Api` y las claves de arriba.

### Llaves de Data Protection
Firman y cifran los tokens de restablecer contraseña, los desafíos de 2FA, el `state` de OAuth y los tokens de Mercado Pago de cada club. El anillo de llaves se **guarda en disco** (`DataProtection:KeysPath`, por defecto `keys/` junto a la API, ignorado por git; en desarrollo es la carpeta del código montada en el contenedor), así que sobrevive a reinicios. En producción: una carpeta compartida por todas las instancias (volumen persistente) y `DataProtection:CertificatePath` + `CertificatePassword` para cifrar las llaves en reposo. Para un key vault (Azure Key Vault, AWS KMS…) poné `DataProtection:Provider=Custom` y pasá el callback a `AddFillInDataProtection`: no se incluye ningún paquete de vault todavía. **No cambies `DataProtection:ApplicationName`.**

### CORS
`Development`: los de la lista más los de loopback en cualquier puerto (`http://localhost:*`, `http://127.0.0.1:*`) y `capacitor://localhost`; ningún otro sitio. Resto de entornos: solo `Cors:AllowedOrigins` (orígenes exactos, sin comodines ni rutas), por ejemplo:

```
Cors__AllowedOrigins__0=https://app.fillin.com
Cors__AllowedOrigins__1=https://panel.fillin.com
Cors__AllowedOrigins__2=capacitor://localhost      # app nativa iOS
Cors__AllowedOrigins__3=https://localhost          # app nativa Android
```
Sin lista, ningún origen cruzado está permitido.

### Sesión web: cookie del refresh token
Los clientes web mandan el header `X-FillIn-Client: web`: la API guarda el refresh token en la cookie `fillin_rt` (`HttpOnly; Secure; SameSite=Strict; Path=/api/auth`) y **no lo devuelve en el body**. `POST /api/auth/refresh` y `/logout` lo leen de la cookie (solo si viene ese header: es la defensa contra CSRF). La app nativa (sin el header) sigue recibiéndolo en el body para guardarlo en el Keychain/Keystore. Si el front y la API están en sitios distintos, `Auth:RefreshCookie:SameSite=None` y el origen web en `Cors:AllowedOrigins`.

### Verificación en dos pasos (TOTP)
- Opcional para jugadores; **obligatoria** para `club_admin` y `platform_admin` (`Auth:TwoFactor:RequiredRoles`).
- El login dice desde qué app entra: `POST /api/auth/login` `{ identifier, password, app }` con `app` = `player` | `club` (si falta: `club`, lo estricto).
  - `app=player`: **nunca** hay paso de 2FA (ni activarla ni el código). La sesión es solo de jugador: el token deja afuera los roles que exigen 2FA (`club_admin`, `platform_admin`) aunque la cuenta los tenga, y un refresh no los agrega (`refresh_tokens.includes_two_factor_roles = false`). Así un dueño de club entra a la app de jugador sin 2FA, pero para gestionar el club tiene que ingresar al panel.
  - `app=club`: lo de abajo (202 y segundo paso si el rol lo exige o la cuenta tiene 2FA).
- `POST /api/auth/login` devuelve **202** con `{ setupRequired, challengeToken }` cuando falta un segundo paso: con 2FA activa se completa en `POST /api/auth/2fa/login` (`code` o `recoveryCode`); si el rol la exige y todavía no la tiene, `setupRequired=true` y se activa con `POST /api/auth/2fa/setup` y `/2fa/enable` mandando el `challengeToken` (al activar, esa misma respuesta trae la sesión y los 10 códigos de recuperación).
- Jugadores logueados: `GET /api/auth/2fa` (estado), `POST /setup`, `POST /enable`, `POST /disable` (contraseña + código). Los roles obligatorios no pueden desactivarla.
- Los códigos erróneos cuentan para el bloqueo de cuenta, igual que las contraseñas.
- Panel del club: `/ingresar` → `/ingresar/dos-pasos` (activación con la clave, o el código en cada ingreso).
- **Atajo solo para desarrollo:** `POST /api/auth/2fa/dev-skip` `{ challengeToken }` termina el ingreso sin el segundo paso (no activa 2FA). Solo se mapea con `ASPNETCORE_ENVIRONMENT=Development`; en cualquier otro entorno no existe (404). En el panel aparece como "Saltear verificación (dev)" solo en builds de desarrollo (`ng serve`).

### Renovación del token de Mercado Pago
Un job en segundo plano (`Payments:TokenRenewal`: `Interval` 1 h, `RenewBefore` 30 días) renueva el token OAuth de cada club antes de que venza (~180 días). Si falla, reintenta con backoff (15 min → 12 h); si el token vence igual, el club queda desconectado y su dueño recibe un aviso para reconectar.

### Web Push (VAPID)
Claves en user-secrets: `Notifications:WebPush:Subject` (contacto `mailto:…`, lo ven los servicios de push; cambialo por el real), `PublicKey` y `PrivateKey` (P-256, base64url). En producción: `Notifications__WebPush__PrivateKey` etc. Sin las tres, `GET /api/push/config` devuelve `null` y el perfil muestra «no disponible». **No cambies el par una vez que hay suscripciones**: los dispositivos suscriptos con la clave anterior dejan de recibir. Para generar otro par: ECDSA P-256, pública sin comprimir (65 bytes) y privada (32 bytes), ambas en base64url.
Avisos que se envían: reserva confirmada, pago pendiente, partido completo y recordatorio antes de jugar (`Bookings:ReminderBeforeStart`). La cola de envío sigue en memoria (`PushQueue`): lo que está encolado se pierde si la API se reinicia.

### Mercado Pago sandbox con una sola cuenta (sin OAuth)
Por defecto (`Payments:Routing=SingleCollector`) **todos los cobros van a tu cuenta de prueba del marketplace**; los clubes no necesitan conectar nada. Cargá tus credenciales de TEST en user-secrets (nunca en archivos del repo):

```bash
docker compose --profile tools run --rm dotnet dotnet user-secrets set "MercadoPago:AccessToken" "APP_USR-..." --project src/FillIn.Api
docker compose --profile tools run --rm dotnet dotnet user-secrets set "MercadoPago:PublicKey" "APP_USR-..." --project src/FillIn.Api
docker compose --profile tools run --rm dotnet dotnet user-secrets set "MercadoPago:MarketplaceFeePercentage" "5" --project src/FillIn.Api
docker compose --profile tools run --rm dotnet dotnet user-secrets set "Payments:MercadoPago:WebhookSecret" "<firma secreta del webhook de tu app>" --project src/FillIn.Api
```
- La comisión del 5 % se **calcula y guarda** en cada pago, pero Mercado Pago no la descuenta (no hay split sin OAuth).
- **URL pública (sin hardcodear):** la API arma el webhook con `Payments:MercadoPago:PublicApiBaseUrl` y la pantalla de resultado con `Payments:MercadoPago:PlayerAppBaseUrl` (+ `/pago`). Con docker compose se setean por variables de entorno (en `backend/.env` o en la shell):
  ```bash
  FILLIN_PUBLIC_API_URL=https://<tu-subdominio>.ngrok-free.app   # local: túnel a http://localhost:5281 · VPS: https://api.<dominio>
  FILLIN_PLAYER_APP_URL=http://localhost:4200                     # VPS: https://app.<dominio>
  docker compose up -d api
  ```
  Fuera de compose: `Payments__MercadoPago__PublicApiBaseUrl` / `Payments__MercadoPago__PlayerAppBaseUrl`. Sin URL pública no se manda `notification_url` (solo llegan los webhooks configurados en tu app de MP). Topic `payment`; `merchant_order` se recibe y se ignora.
- **Firma del webhook:** con `Payments:MercadoPago:WebhookSecret` cargado se exige `x-signature`. En Development, si falta, se aceptan avisos sin firma (se loguea un warning); igual el pago siempre se relee de Mercado Pago con nuestro token.
- La app pregunta `GET /api/payments/availability` (`online`: hay credenciales) y solo ofrece «Pagar con Mercado Pago» si es `true`.
- Pagá con una tarjeta de prueba de Mercado Pago y un comprador de prueba (usuario distinto al vendedor).
- Cada resultado vuelve a `/pago?bookingId=…&paymentId=…&resultado=ok|error|pendiente`; la pantalla confirma sola cuando llega el webhook.
- **Producción / cobro real a cada club:** `Payments:Routing=ClubOAuth` (`ClubOAuthRouting`: token OAuth de cada club + `marketplace_fee`). Es el único cambio; el código ya existe detrás de `IPaymentRouting`.

### Admins de FillIn y aprobación de clubes
Un club nuevo queda `pending` y **no lo ven los jugadores** hasta que un admin (`platform_admin`) lo aprueba (`verified`). El admin también puede pedir cambios (`rejected`, con un motivo que el club lee en su panel); cuando el club guarda sus datos, vuelve solo a `pending`.

- **Panel:** `http://localhost:4300/admin` (el panel de clubes). Un admin sin club propio entra directo ahí.
- **Quién es admin** (no hay pantalla para dar el rol):
  - `Admin:BootstrapEmails` (cualquier entorno): cuentas ya registradas que reciben `platform_admin` al arrancar la API. En producción: la persona se registra, agregás `Admin__BootstrapEmails__0=<email>` y reiniciás.
  - **Solo Development:** `Admin:DevAccount:Email` / `Admin:DevAccount:Password` (user-secrets) crean esa cuenta al arrancar, con el email ya verificado:
    ```bash
    docker compose --profile tools run --rm dotnet dotnet user-secrets set "Admin:DevAccount:Email" "admin@fillin.local" --project src/FillIn.Api
    docker compose --profile tools run --rm dotnet dotnet user-secrets set "Admin:DevAccount:Password" "<una clave de 8+ con un número>" --project src/FillIn.Api
    ```
- **Atajos solo para Development** (la API no los publica en otro entorno, ahí dan 404):
  - Botón «Aprobar mi club (solo desarrollo)» en el panel del club → `POST /api/clubs/{id}/dev-approve`.
  - Botón «Saltear verificación (dev)» en el paso de verificación en dos pasos → `POST /api/auth/2fa/dev-skip`.
- **Ojo con `user-secrets set` en el contenedor `dotnet`:** corre como root y deja `secrets.json` con permisos `600`; la API (usuario `app`) no lo puede leer y no arranca (`UnauthorizedAccessException`). Después de setear un secreto:
  `docker compose --profile tools run --rm --entrypoint sh dotnet -c "chmod 644 /root/.microsoft/usersecrets/fillin-api-dev/secrets.json"` y `docker restart fillin-api`.

## Producción (VPS): configuración obligatoria y seguridad
**Deploy con Coolify:** paso a paso, `docker-compose.prod.yml` y la lista de variables con ejemplos en [`DEPLOY.md`](../DEPLOY.md) (raíz del repo). Esta sección explica qué hace cada clave de la API.

La API corre con `ASPNETCORE_ENVIRONMENT=Production` detrás de un proxy inverso (nginx/Caddy) que termina TLS. **Todo sale de variables de entorno o de un key vault; nada va en archivos del repo.** En Production: Swagger no se publica, no hay atajos `dev-*`, CORS solo acepta la lista y todo HTTP se redirige a HTTPS (con HSTS).

| Variable de entorno | Para qué | Ejemplo / nota |
|---|---|---|
| `ConnectionStrings__FillIn` | Base de datos | **secreto** |
| `Jwt__SigningKey` | Firma de los access tokens (32+ bytes aleatorios) | **secreto** |
| `Cors__AllowedOrigins__0`, `__1`, … | Únicos orígenes web/nativos que pueden llamar a la API (sin `*`) | `https://app.<dominio>`, `https://panel.<dominio>`, `capacitor://localhost`, `https://localhost` |
| `ReverseProxy__Enabled` | Confiar en `X-Forwarded-For/Proto/Host` | `true` |
| `ReverseProxy__KnownProxies__0` o `ReverseProxy__KnownNetworks__0` | Solo esas IPs/redes pueden mandar `X-Forwarded-*` (si no, se ignoran: así nadie falsea su IP ante el rate limiter) | `172.18.0.0/16` (red de Docker del proxy) |
| `Https__Port` | Puerto HTTPS público al que redirigir | `443` (por defecto) |
| `Https__Enforce` | Redirección a HTTPS + HSTS. Por defecto **on** fuera de Development | dejarlo sin setear |
| `DataProtection__KeysPath` | Carpeta del anillo de llaves en un **volumen persistente** (si se pierde, se caen las sesiones, los links de reset y los tokens de MP de los clubes) | `/app/keys` (volumen `fillin-dp-keys`) |
| `DataProtection__CertificatePath`, `DataProtection__CertificatePassword` | Cifrar las llaves en reposo (.pfx) | password = **secreto** |
| `Auth__RefreshCookie__SameSite` | `Strict` si app y API comparten sitio (`app.<dominio>` / `api.<dominio>`); `None` si no | `Strict` |
| `AuthThrottling__RequestsPerMinutePerIp` | Login, registro, reset, 2FA, OTP: intentos por minuto por IP | `10` |
| `AuthThrottling__SessionRequestsPerMinutePerIp` | Refresh/logout silenciosos por minuto por IP | `120` |
| `AuthThrottling__MaxFailedLoginAttempts`, `LockoutDuration` | Bloqueo por cuenta | `5`, `00:15:00` |
| `Email__*` | Proveedor de email real (ver «Email»); sin él la API no arranca en Production | credenciales = **secreto** |
| `PasswordReset__LinkBase`, `PasswordReset__ClubLinkBase` | Links de los emails | `https://app.<dominio>/restablecer` |
| `Payments__MercadoPago__PublicApiBaseUrl`, `PlayerAppBaseUrl` | Webhook y vuelta del checkout | `https://api.<dominio>`, `https://app.<dominio>` |
| `MercadoPago__AccessToken`, `Payments__MercadoPago__WebhookSecret` | Cobros | **secretos** |
| `Admin__BootstrapEmails__0` | Primer admin de FillIn | email ya registrado |

El proxy tiene que mandar `X-Forwarded-For`, `X-Forwarded-Proto` y `X-Forwarded-Host` (nginx: `proxy_set_header X-Forwarded-Proto $scheme;` etc.). `GET /health` responde también por HTTP plano para el health check interno.

**Paquetes:** `dotnet list FillIn.slnx package --vulnerable --include-transitive` (en el contenedor `tools`) tiene que salir limpio; las dependencias transitivas vulnerables se fijan en `Directory.Packages.props` (pinning transitivo activado). Reconstruí la imagen con `docker compose build --pull api` para tomar el último runtime 10.0.x.

## Arrancar la API en local desde cero (checklist)
La API necesita `ConnectionStrings:FillIn` **y** `Jwt:SigningKey` o no arranca / no puede emitir tokens. Ninguno vive en archivos del repo.

1. `docker compose up -d` (PostgreSQL en `127.0.0.1:5433`; usuario, base y password salen de `docker-compose.yml`/`.env`, ver `.env.example`).
2. Secretos (ver «Secretos y configuración» arriba). Hay **dos almacenes**, según dónde corra `dotnet`:
   - **Contenedor `dotnet`** (lo que se usa si Smart App Control bloquea el SDK de Windows): `backend/docker/usersecrets/` (ignorado por git). Allí ya llega `ConnectionStrings__FillIn` por variable de entorno apuntando al servicio `postgres`.
   - **`dotnet` instalado en Windows**: `%APPDATA%\Microsoft\UserSecrets\fillin-api-dev\secrets.json`. Es el mismo formato: copiá el archivo de `docker/usersecrets/fillin-api-dev/` o apuntá `USER_SECRETS_PATH=%APPDATA%\Microsoft\UserSecrets` para compartirlo.
   - Cadena de conexión desde el host: `Host=localhost;Port=5433;Database=<POSTGRES_DB>;Username=<POSTGRES_USER>;Password=<POSTGRES_PASSWORD>`.
3. Migraciones (también se aplican solas al arrancar en Development: `Database:MigrateOnStartup=true`). A mano, una por módulo con tablas:
   `dotnet ef database update --context <Ctx> --project src/Modules/FillIn.Modules.<M> --startup-project src/FillIn.Api` con `IdentityModuleDbContext` (Identity), `ClubsDbContext` (Clubs), `BookingsDbContext` (Bookings), `PaymentsDbContext` (Payments), `NotificationsDbContext` (Notifications). Matches no tiene tablas.
4. API (imagen Docker, recomendado: Smart App Control bloquea los DLL recién compilados en Windows):
   `docker compose up -d --build api` → contenedor `fillin-api`, **http://localhost:5281** (Swagger en `/swagger`, `/` redirige ahí; `GET /health` → `OK`; el healthcheck de compose lo usa).
   - Se reconstruye con cada cambio de código: volvé a correr el mismo comando. Logs: `docker logs -f fillin-api`.
   - Corre en Development y lee los secretos del almacén del contenedor (`docker/usersecrets/`, montado de solo lectura); ahí `ConnectionStrings:FillIn` apunta al servicio `postgres` (`Host=postgres;Port=5432`). El archivo de secretos del host (`%APPDATA%\Microsoft\UserSecrets\fillin-api-dev`) apunta a `localhost:5433` y no se toca.
   - Las llaves de Data Protection y las fotos subidas viven en los volúmenes `fillin-dp-keys` y `fillin-uploads`.
   - Botón *Authorize* de Swagger: pegá el `accessToken` de `/api/auth/login`. Swagger no existe fuera de Development.

### Claves de configuración que lee la API
| Clave | ¿Obligatoria? | Dónde |
|---|---|---|
| `ConnectionStrings:FillIn` | **Sí**, sin ella no arranca | user-secrets / `ConnectionStrings__FillIn` |
| `Jwt:SigningKey` (32+ bytes) | **Sí** para login/registro | user-secrets / `Jwt__SigningKey` |
| `Notifications:WebPush:Subject`, `PublicKey`, `PrivateKey` | No: sin ellas, push apagado | user-secrets |
| `MercadoPago:AccessToken`, `PublicKey`, `MarketplaceFeePercentage` | Para cobrar (sandbox, una cuenta) | user-secrets |
| `Payments:MercadoPago:WebhookSecret` | Para que el webhook se acepte | user-secrets |
| `Payments:MercadoPago:UseSandbox` (y opcionales `NotificationUrl` / `PlayerReturnUrl`, que pisan a las URLs derivadas) | Para el checkout | config / variables de entorno |
| `Payments:MercadoPago:ClientId`, `ClientSecret`, `RedirectUri`, `PanelReturnUrl` | Solo con `Payments:Routing=ClubOAuth` | user-secrets |
| `Email:Provider` + credenciales (ver «Email») | En Development no (usa `Log`); **en Production sí**, o no arranca | user-secrets / `Email__*` |
| `Payments:MercadoPago:PublicApiBaseUrl`, `PlayerAppBaseUrl` | No; sin ellas no hay webhook ni vuelta a la app | variables de entorno (`FILLIN_PUBLIC_API_URL`, `FILLIN_PLAYER_APP_URL`) |
| `Admin:BootstrapEmails` | No; es la forma de tener el primer admin en producción | variables de entorno |
| `Admin:DevAccount:Email`, `Password` | No; solo Development (cuenta admin de prueba) | user-secrets |
| `Database:MigrateOnStartup` | No: `true` en Development (appsettings) y en `docker-compose.prod.yml`, `false` si no. También existe el comando `dotnet FillIn.Api.dll migrate` | config / variables de entorno |
| `Sms:Provider` | No: `None` (sin SMS, celular opcional). `Log` solo en Development | config / variables de entorno |
| `Verification:RequirePhone` | No (`false`). `true` solo con un proveedor de SMS | config / variables de entorno |
| `DevSeed:Password` | No; solo para el comando `seed` en Development (por defecto `Demo12345`) | user-secrets |
| `Profile:Avatar:MaxBytes` | No (2 MB por defecto) | config |
| `PasswordReset:LinkBase`, `ClubLinkBase` | No en local (`localhost:4200` / `4300`); sí en producción | config / variables de entorno |
| `DataProtection:*`, `Cors:AllowedOrigins`, `ReverseProxy:*`, `Https:*`, `AuthThrottling:*`, `Storage:*`, `Auth:*`, `Otp:*`, `Bookings:*` | No en local (valores por defecto); en producción ver «Producción (VPS)» | config / variables de entorno |
