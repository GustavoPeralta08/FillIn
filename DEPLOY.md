# Deploy de FillIn en un VPS con Coolify

Todo corre en Docker con un solo archivo: `docker-compose.prod.yml` (en la raíz del repo). Ningún secreto vive en el repo:
todo sale de variables de entorno que se cargan en Coolify.

## Qué se levanta

| Servicio | Imagen | Dominio | Qué hace |
|---|---|---|---|
| `player` | `frontend/Dockerfile` (`APP=player`) | `https://app.<dominio>` | App del jugador (Angular servido por nginx). Además reenvía `/api`, `/media` y `/health/ready` a la API. |
| `club` | `frontend/Dockerfile` (`APP=club`) | `https://panel.<dominio>` | Panel del club, mismo esquema. |
| `api` | `backend/Dockerfile` | ninguno (privada) | API .NET en `Production`. Solo se llega a través de los dos nginx. |
| `postgres` | `postgres:19` | ninguno (privada) | Base de datos. |

```
navegador ──HTTPS──> Coolify (Traefik, TLS) ──> player/club (nginx :80) ──/api, /media──> api (:5281) ──> postgres
```

Las apps llaman a `/api` en **su propio dominio** (mismo origen): así la cookie del refresh token sigue siendo
`SameSite=Strict` y no hace falta CORS para la web. La API no necesita dominio público; el webhook de Mercado Pago
entra por `https://app.<dominio>/api/...`.

**Volúmenes** (sobreviven a los redeploys; no los borres):

| Volumen | Montado en | Si se pierde… |
|---|---|---|
| `fillin-pgdata` | `postgres:/var/lib/postgresql` | se pierde la base de datos |
| `fillin-dp-keys` | `api:/app/keys` | se cierran todas las sesiones y dejan de valer los links de reseteo y los tokens de Mercado Pago guardados |
| `fillin-uploads` | `api:/app/uploads` | se pierden las fotos de canchas y de perfil |

## Paso a paso en Coolify

1. **DNS**: dos registros A apuntando a la IP del VPS: `app.<dominio>` y `panel.<dominio>`.
2. **Nuevo recurso** → *Docker Compose* desde el repo. Base directory `/`, compose file `/docker-compose.prod.yml`.
3. **Dominios** (pantalla del recurso, por servicio): `player` → `https://app.<dominio>`, `club` → `https://panel.<dominio>`,
   ambos al puerto `80`. A `api` y `postgres` no les pongas dominio. Coolify saca el certificado TLS solo.
4. **Variables de entorno**: cargá las de la tabla de abajo (marcá como secretas las que dicen **secreto**).
5. **Deploy**. En el primer arranque la API crea todo el esquema (migraciones) antes de aceptar tráfico; mirá los
   logs de `api` hasta ver `Applying database migrations on startup.` y luego `Now listening on: http://[::]:5281`.
6. **Probar**: `https://app.<dominio>/health` → `OK` (nginx) y `https://app.<dominio>/health/ready` → `Healthy`
   (API + base). Registrate en la app y entrá al panel.
7. **Primer admin de FillIn**: registrá tu cuenta, poné su email en `ADMIN_BOOTSTRAP_EMAIL` y redeployá.

Generar secretos (en tu máquina, nunca los pegues en el repo ni en un chat):

```sh
openssl rand -hex 32        # POSTGRES_PASSWORD (solo letras y dígitos: va dentro de la cadena de conexión)
openssl rand -base64 48     # JWT_SIGNING_KEY
```

## Variables de entorno

Los valores de ejemplo **no** son secretos reales. «Obligatoria» = el deploy se corta con un mensaje si falta.

### Obligatorias

| Variable | Ejemplo | Para qué |
|---|---|---|
| `POSTGRES_PASSWORD` | *(secreto)* `openssl rand -hex 32` | Contraseña de PostgreSQL. Solo letras y dígitos. |
| `JWT_SIGNING_KEY` | *(secreto)* `openssl rand -base64 48` | Firma de los access tokens (32+ bytes). Cambiarla cierra todas las sesiones. |
| `PLAYER_APP_URL` | `https://app.fillin.com.ar` | URL pública de la app. CORS, links de emails, vuelta del checkout y webhook. Sin `/` final. |
| `CLUB_APP_URL` | `https://panel.fillin.com.ar` | URL pública del panel. CORS y links de emails. |
| `EMAIL_PROVIDER` | `Resend` o `Smtp` | Sin un proveedor real la API no arranca en Production. |
| `EMAIL_FROM_ADDRESS` | `no-reply@fillin.com.ar` | Remitente, en un dominio verificado en el proveedor. |

### Email (según el proveedor)

| Variable | Ejemplo | Para qué |
|---|---|---|
| `RESEND_API_KEY` | *(secreto)* `re_…` | Con `EMAIL_PROVIDER=Resend`. |
| `SMTP_HOST` | `smtp.tuproveedor.com` | Con `EMAIL_PROVIDER=Smtp` (STARTTLS). |
| `SMTP_PORT` | `587` (por defecto) | |
| `SMTP_USERNAME` | `no-reply@fillin.com.ar` | |
| `SMTP_PASSWORD` | *(secreto)* | |
| `EMAIL_FROM_NAME` | `FillIn` (por defecto) | Nombre del remitente. |

### Mercado Pago (opcional: sin access token, el pago online queda apagado y se paga en el club)

| Variable | Ejemplo | Para qué |
|---|---|---|
| `MERCADOPAGO_ACCESS_TOKEN` | *(secreto)* `TEST-…` / `APP_USR-…` | Cobrar (Checkout Pro, un solo cobrador). |
| `MERCADOPAGO_PUBLIC_KEY` | `TEST-…` / `APP_USR-…` | Clave pública de la misma aplicación. |
| `MERCADOPAGO_WEBHOOK_SECRET` | *(secreto)* | Clave secreta de las notificaciones; sin ella en Production el webhook se rechaza. |
| `MERCADOPAGO_USE_SANDBOX` | `true` (por defecto) | Pasala a `false` recién con credenciales de producción. |
| `MERCADOPAGO_FEE_PERCENTAGE` | `5` (por defecto) | Comisión de FillIn. |
| `PUBLIC_API_URL` | *(vacío = `PLAYER_APP_URL`)* | Base pública del webhook: `<valor>/api/payments/webhooks/mercadopago`. Solo si la API tiene dominio propio. |

En el panel de Mercado Pago, la URL de notificaciones es `https://app.<dominio>/api/payments/webhooks/mercadopago`.

### Opcionales

| Variable | Ejemplo | Para qué |
|---|---|---|
| *(sin variable)* SMS | — | No hay proveedor de SMS todavía: el registro se verifica por email y el celular es opcional (sin verificar). Cuando se sume uno, se configura con `Sms__Provider` y, si se quiere obligar, `Verification__RequirePhone=true` (ver `backend/README-LOCAL.md`). |
| `ADMIN_BOOTSTRAP_EMAIL` | `vos@fillin.com.ar` | Cuenta ya registrada que pasa a admin de FillIn (aprobación de clubes). |
| `CORS_EXTRA_ORIGIN_1`, `CORS_EXTRA_ORIGIN_2` | `capacitor://localhost`, `https://localhost` | Orígenes extra, p. ej. la app nativa (Capacitor) cuando exista. |
| `WEBPUSH_SUBJECT`, `WEBPUSH_PUBLIC_KEY`, `WEBPUSH_PRIVATE_KEY` | `mailto:hola@fillin.com.ar`, *(clave pública VAPID)*, *(secreto)* | Notificaciones push. Sin las tres, push queda apagado. |
| `PLAYER_API_BASE_URL`, `CLUB_API_BASE_URL` | *(vacío, recomendado)* | URL de la API que usa el navegador. Vacío = mismo origen (`/api` vía nginx). Poné una URL absoluta solo si la API tiene dominio propio (y entonces revisá `Auth__RefreshCookie__SameSite`). |
| `POSTGRES_USER`, `POSTGRES_DB` | `fillin` (por defecto) | |
| `FILLIN_CONNECTION_STRING` | *(secreto)* `Host=…;Port=5432;Database=…;Username=…;Password=…` | Solo para usar un PostgreSQL externo en vez del servicio `postgres`. |
| `TRUSTED_PROXY_NETWORK_1`, `TRUSTED_PROXY_NETWORK_2` | `10.0.0.0/8`, `172.16.0.0/12` (por defecto) | Redes de Docker desde las que la API acepta `X-Forwarded-*`. Los valores por defecto cubren las redes privadas de Docker/Coolify. |
| `HTTPS_ENFORCE` | `true` (por defecto) | Redirección a HTTPS + HSTS en la API. Dejalo en `true` en el VPS. |

Las variables que el compose ya fija (no hace falta cargarlas): `ASPNETCORE_ENVIRONMENT=Production`, puerto `5281`,
`Database__MigrateOnStartup=true`, rutas de los volúmenes, `ReverseProxy__*`, `Auth__RefreshCookie__SameSite=Strict`
y los links de reseteo (`PLAYER_APP_URL/restablecer`, `CLUB_APP_URL/restablecer`). La lista completa de claves que
lee la API está en `backend/README-LOCAL.md`.

## Migraciones

- Automáticas: con `Database__MigrateOnStartup=true` (ya en el compose) cada arranque aplica las migraciones
  pendientes de todos los módulos **antes** de servir. Si una falla, el contenedor se cae y Coolify lo marca: mirá los logs.
- Manual (un solo paso, cualquier entorno): `docker exec <contenedor-api> dotnet FillIn.Api.dll migrate`.
- La extensión `btree_gist` (la que impide turnos superpuestos) la crean las propias migraciones.
- En un esquema vacío, EF registra un `fail:` al leer `__ef_migrations_history` antes de crearla: es normal.

## Health checks

| URL | Responde | Uso |
|---|---|---|
| `/health` en `player` / `club` (nginx) | `200 OK` | Health check de esos contenedores (ya en el compose). |
| `/health` en `api` | `200 OK` sin tocar la base | Health check del contenedor `api` (ya en el compose y en el Dockerfile). |
| `https://app.<dominio>/health/ready` | `200 Healthy` / `503 Unhealthy` | API + PostgreSQL. Para un monitor externo (Uptime Kuma, etc.). |

## Actualizar, backups y otros

- **Actualizar**: push al repo → *Redeploy* en Coolify. Las imágenes se reconstruyen y la API migra al arrancar.
  Para tomar el último runtime de .NET y nginx, usá la opción de rebuild sin caché.
- **Backup de la base**: `docker exec <contenedor-postgres> pg_dump -U fillin -Fc fillin > fillin-$(date +%F).dump`
  (o los backups programados de Coolify). Guardá también el volumen `fillin-uploads`.
- **Datos de ejemplo**: el comando `seed` solo corre en Development; en producción se niega y no toca nada.
- **App móvil (Capacitor)**: cuando exista, necesita una URL absoluta de la API y sumar su origen en `CORS_EXTRA_ORIGIN_*`.

## Probar el stack de producción en tu máquina

```sh
# .env con valores de prueba (no secretos reales): POSTGRES_PASSWORD, JWT_SIGNING_KEY, PLAYER_APP_URL=http://localhost:8081,
# CLUB_APP_URL=http://localhost:8082, EMAIL_PROVIDER=Smtp, EMAIL_FROM_ADDRESS=..., SMTP_HOST=smtp.invalid, HTTPS_ENFORCE=false
# override.yml publica los puertos: services: { player: { ports: ["127.0.0.1:8081:80"] }, club: { ports: ["127.0.0.1:8082:80"] } }
docker compose -p fillin-prodtest --env-file .env -f docker-compose.prod.yml -f override.yml up -d --build
docker compose -p fillin-prodtest -f docker-compose.prod.yml down -v   # borra todo, volúmenes incluidos
```
