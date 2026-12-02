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
RUN apk add --no-cache git
WORKDIR /caddy
# Latest Caddy release + the standard modules, built with this (latest) Go toolchain. The golang.org/x modules
# (crypto, net, text, ...) are raised to their newest releases: they keep stable APIs and are where most fixable
# CVEs land before Caddy's next release. Other dependencies stay at the versions Caddy pins.
RUN go mod init cadesk/caddy && \
    printf '%s\n' 'package main' 'import (' '  caddycmd "github.com/caddyserver/caddy/v2/cmd"' \
      '  _ "github.com/caddyserver/caddy/v2/modules/standard"' ')' 'func main() { caddycmd.Main() }' > main.go && \
    go get github.com/caddyserver/caddy/v2@latest && go mod tidy && \
    cp go.mod go.mod.pinned && cp go.sum go.sum.pinned && \
    { ( for m in $(go list -m all | awk '/^golang.org\/x\//{print $1}'); do go get "$m@latest" || exit 1; done && \
        go mod tidy && CGO_ENABLED=0 go build -trimpath -ldflags "-s -w" -o /usr/bin/caddy . ) || \
      { echo "golang.org/x upgrade did not build; using the versions Caddy pins" && \
        cp go.mod.pinned go.mod && cp go.sum.pinned go.sum && \
        CGO_ENABLED=0 go build -trimpath -ldflags "-s -w" -o /usr/bin/caddy . ; } ; } && \
    /usr/bin/caddy version && /usr/bin/caddy list-modules | grep -q '^http.handlers.file_server$'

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
