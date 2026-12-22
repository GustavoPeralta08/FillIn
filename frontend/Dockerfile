# One Dockerfile for both Angular apps; pick one with --build-arg APP=player|club (docker-compose.prod.yml does).
# Stage 1 builds the production bundle; stage 2 serves it with nginx, which also forwards /api and /media to the API
# so the browser only ever talks to its own origin (the refresh cookie stays SameSite=Strict).

FROM node:26-alpine AS build
WORKDIR /src
COPY package.json package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY angular.json tsconfig.json ./
COPY projects/ projects/
ARG APP=player
RUN npx ng build "${APP}" --configuration production

FROM nginx:alpine AS runtime
ARG APP=player
# FILLIN_API_UPSTREAM: where nginx finds the API inside the Docker network.
# FILLIN_API_BASE_URL: what the browser calls; empty = same origin (recommended).
# FILLIN_DNS_RESOLVER: Docker's DNS, re-asked every 10 s so a redeployed API (new IP) is found without a restart.
ENV FILLIN_API_UPSTREAM=http://api:5281 \
    FILLIN_API_BASE_URL= \
    FILLIN_DNS_RESOLVER=127.0.0.11 \
    NGINX_ENVSUBST_FILTER=^FILLIN_
COPY docker/nginx.conf.template /etc/nginx/templates/default.conf.template
COPY docker/security-headers.conf /etc/nginx/snippets/security-headers.conf
COPY docker/40-fillin-config.sh /docker-entrypoint.d/40-fillin-config.sh
RUN sed -i 's/\r$//' /docker-entrypoint.d/40-fillin-config.sh /etc/nginx/templates/default.conf.template \
    && chmod +x /docker-entrypoint.d/40-fillin-config.sh \
    && rm -rf /usr/share/nginx/html/*
COPY --from=build /src/dist/${APP}/browser/ /usr/share/nginx/html/
EXPOSE 80
HEALTHCHECK --interval=15s --timeout=3s --start-period=10s --retries=5 \
  CMD wget -q -O /dev/null http://127.0.0.1/health || exit 1
