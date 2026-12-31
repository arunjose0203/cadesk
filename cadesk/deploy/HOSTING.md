# CaDesk Hosting Topology (Sprint 80.4)

> **Canonical Recommendation (up to ~50 CA firms):** run **one Mumbai Linux VM** (`4 vCPU / 8 GB RAM / 100 GB SSD`) with **`docker-compose.prod.yml`** (+ **`docker-compose.pitr.yml`** for continuous PostgreSQL WAL archiving), Mumbai S3 document storage (`DOCUMENTS_STORAGE=S3`), and Caddy TLS.

This single-VM path runs API, background jobs (`DocumentJob`, `FirmDeletionJob`, reminders, trial expiry), PostgreSQL 17, ClamAV, Caddy, and encrypted off-site backups cleanly in one operational footprint. Do not split across Kubernetes pods unless a cluster already manages shared S3, distributed rate limits, and secrets.

---

## Comparison of Deployment Topologies in `deploy/`

| Topology | Files | Target Scale / Use Case | Status & Notes |
| --- | --- | --- | --- |
| **1. Single VM + Compose (Primary)** | [`docker-compose.prod.yml`](../docker-compose.prod.yml), [`docker-compose.pitr.yml`](../docker-compose.pitr.yml), [`docker-compose.images.yml`](../docker-compose.images.yml) | **Production GA** up to ~50 firms (150–300 concurrent users) | Default path: includes Caddy CSP/TLS, ClamAV antivirus, nightly encrypted DB + `/keys` backup, and pgBackRest S3 PITR. |
| **2. Kubernetes / Kustomize (Optional HA)** | [`deploy/k8s/`](./k8s/kustomization.yaml) | >50 firms / managed Kubernetes clusters | Runs stateless `cadesk-api` (`BackgroundJobs__Enabled=false`) + single `cadesk-worker`, `DataProtection__Storage=Postgres`, commit-SHA tags (`never :latest`), and shared S3 storage. `SettingsService` uses DB `config_version` cache invalidation (multi-pod safe). |
| **3. Free Single-Container PaaS (Eval/Staging Only)** | [`deploy/free/Dockerfile`](./free/Dockerfile), [`render.yaml`](../../render.yaml) | ₹0 demos, QA, or staging previews | Runs API + built React SPA on one port with Postgres DataProtection keys; sets `Documents__Scan__Mode=None` because ClamAV needs ~1.5 GB RAM. Not recommended for untrusted client uploads. |

---

## Production Pre-Launch Verification

```bash
# Linux/macOS (add --pitr when enabling docker-compose.pitr.yml)
./deploy/precheck-prod.sh --init-env
./deploy/precheck-prod.sh --env .env --pitr --site https://app.yourdomain.in
```

```powershell
# Windows Server / Dev workstation
.\deploy\precheck-prod.ps1 -InitEnv
.\deploy\precheck-prod.ps1 -EnvFile .env -Pitr -SiteUrl https://app.yourdomain.in
```
