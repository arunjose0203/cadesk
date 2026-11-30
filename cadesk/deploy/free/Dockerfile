# ==============================================================================
# Single-Container Free PaaS Dockerfile (Render Web Service / Google Cloud Run / Koyeb)
# Bundles React/Vite SPA into /app/wwwroot inside CaDesk.Api so everything runs
# on a single HTTPS origin and single $PORT with SameSite=Strict refresh cookies.
# Build context: cadesk/  (docker build -f deploy/free/Dockerfile .)
# ==============================================================================

FROM node:22-alpine AS web-build
WORKDIR /web
ARG BUILD_ID=paas
ARG VITE_SENTRY_DSN=
ARG VITE_SENTRY_ENVIRONMENT=production
ENV BUILD_ID=${BUILD_ID} \
    VITE_BUILD_ID=${BUILD_ID} \
    VITE_SENTRY_DSN=${VITE_SENTRY_DSN} \
    VITE_SENTRY_ENVIRONMENT=${VITE_SENTRY_ENVIRONMENT}
COPY web/package.json web/package-lock.json ./
RUN npm ci --prefer-offline --no-audit
COPY web/ ./
RUN npm run build && find /web/dist -name '*.map' -delete

FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS api-build
WORKDIR /src
COPY Directory.Build.props Directory.Packages.props CaDesk.slnx ./
COPY src/CaDesk.Domain/CaDesk.Domain.csproj src/CaDesk.Domain/
COPY src/CaDesk.Application/CaDesk.Application.csproj src/CaDesk.Application/
COPY src/CaDesk.Infrastructure/CaDesk.Infrastructure.csproj src/CaDesk.Infrastructure/
COPY src/CaDesk.Api/CaDesk.Api.csproj src/CaDesk.Api/
RUN dotnet restore src/CaDesk.Api/CaDesk.Api.csproj
COPY src/ src/
RUN dotnet publish src/CaDesk.Api/CaDesk.Api.csproj \
    -c Release \
    -o /app \
    --no-restore \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble AS runtime
WORKDIR /app

USER root
RUN apt-get update && \
    apt-get install -y --no-install-recommends curl ca-certificates && \
    rm -rf /var/lib/apt/lists/*

COPY --from=api-build /app ./
COPY --from=web-build /web/dist ./wwwroot

RUN mkdir -p /documents && \
    chown -R $APP_UID:$APP_UID /app /documents && \
    chmod 700 /documents

USER $APP_UID

ENV ASPNETCORE_ENVIRONMENT=Production \
    PORT=8080 \
    Observability__MetricsPort=0 \
    Observability__ExposeMetrics=false \
    DataProtection__Storage=Postgres \
    Documents__Storage=Local \
    Documents__StoragePath=/documents \
    Documents__Scan__Mode=None \
    ForwardedHeaders__TrustProxyHeaders=true \
    DOTNET_EnableDiagnostics=0 \
    DOTNET_RUNNING_IN_CONTAINER=true

EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=5s --start-period=20s --retries=3 \
    CMD sh -c "curl -fsS http://127.0.0.1:${PORT:-8080}/health/live || exit 1"

ENTRYPOINT ["sh", "-c", "ASPNETCORE_URLS=http://0.0.0.0:${PORT:-8080} exec dotnet CaDesk.Api.dll"]
