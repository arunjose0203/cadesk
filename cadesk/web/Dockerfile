# ==============================================================================
# Multi-Stage Production Dockerfile for CaDesk Web (React + Vite + Caddy)
# Build context: repository root (e.g., docker build -f web/Dockerfile .)
# ==============================================================================

# ------------------------------------------------------------------------------
# Stage 1: Build Frontend Assets
# ------------------------------------------------------------------------------
FROM node:22-alpine AS build
WORKDIR /web

# Cache node dependencies layer
COPY web/package.json web/package-lock.json ./
RUN npm ci --prefer-offline --no-audit

# Copy application source code and compile production bundle (hidden sourcemaps optionally uploaded, never shipped)
ARG BUILD_ID=dev
ARG VITE_SENTRY_DSN=
ARG VITE_SENTRY_ENVIRONMENT=production
ARG SENTRY_URL=
ARG SENTRY_ORG=
ARG SENTRY_PROJECT=
ENV BUILD_ID=${BUILD_ID} \
    VITE_BUILD_ID=${BUILD_ID} \
    VITE_SENTRY_DSN=${VITE_SENTRY_DSN} \
    VITE_SENTRY_ENVIRONMENT=${VITE_SENTRY_ENVIRONMENT} \
    SENTRY_URL=${SENTRY_URL} \
    SENTRY_ORG=${SENTRY_ORG} \
    SENTRY_PROJECT=${SENTRY_PROJECT}
COPY web/ ./
RUN --mount=type=secret,id=sentry_auth_token,required=false \
    if [ -f /run/secrets/sentry_auth_token ]; then export SENTRY_AUTH_TOKEN="$(cat /run/secrets/sentry_auth_token)"; fi && \
    npm run build && \
    find /web/dist -name '*.map' -delete

# ------------------------------------------------------------------------------
# Stage 2: Rebuild Caddy with the current Go toolchain and patched dependencies.
# The stock caddy:2-alpine binary often lags on Go stdlib / module CVE fixes, which
# makes the release pipeline's Trivy scan (CRITICAL/HIGH, fixed only) fail.
# ------------------------------------------------------------------------------
FROM golang:1-alpine AS caddy-build
RUN apk add --no-cache git && \
    go install github.com/caddyserver/xcaddy/cmd/xcaddy@latest
WORKDIR /caddy
# xcaddy builds the latest Caddy release with this (latest) Go toolchain
RUN CGO_ENABLED=0 xcaddy build --output /usr/bin/caddy && \
    /usr/bin/caddy version

# ------------------------------------------------------------------------------
# Stage 3: Serve with Hardened Caddy 2 Reverse Proxy & Web Server
# ------------------------------------------------------------------------------
FROM caddy:2-alpine
# Pick up Alpine security fixes released after the base image was published
RUN apk upgrade --no-cache
COPY --from=caddy-build /usr/bin/caddy /usr/bin/caddy
WORKDIR /srv

# Copy compiled SPA static assets
COPY --from=build /web/dist /srv

# Copy production Caddyfile configuration
COPY deploy/Caddyfile /etc/caddy/Caddyfile

# Ports for HTTP and HTTPS
EXPOSE 80 443

# Healthcheck testing HTTP response
HEALTHCHECK --interval=30s --timeout=3s --start-period=5s --retries=3 \
    CMD wget -q -O - http://localhost/ || exit 1
