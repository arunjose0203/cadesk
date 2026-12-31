# CA Desk

Multi-tenant SaaS platform for Indian Chartered Accountant & accounting firms.

- **Practice & Compliance Core:** Client master, PAN/GSTIN validation, compliance due-date calendar, recurring tasks with maker-checker review, reminders outbox (email/WhatsApp Cloud/SMTP/SendGrid/SES), client portal, DSC custody, CA fee billing (Razorpay payment links), and encrypted Document Vault with ClamAV scanning.
- **Tax & GST Return Preparation:** Income Tax computation & AY 2026-27 ITR-1–7 JSON exports, Advance Tax 234A/B/C, Presumptive 44AD/ADA/AE, TDS 24Q/26Q/27Q return file generation & Form 16 parsing, Form 3CD clauses & schema export, GSTR-1 JSON, GSTR-3B comparison, GSTR-2B matching, and GSTR-9/9C working tables.
- **Statutory Audit & Governance:** Trial Balance importer, bank statement import & BRS reconciliation (with forensic cash/round-trip rules), SA 505 external confirmations (printable letters + tokenised portal), SA 230 workpaper dossier (SHA-256 lock), SA 700/701/705 report drafts, CARO 2020, Schedule III, AQMM v1.0, Branch/Internal/Secretarial/Cost Audit, Form 15CA/CB, Transfer Pricing (3CEB), Related Parties, and DPDP data-principal workflows.
- **Offline / Preview Modules (Off by Default):** E-invoice JSON prep, rule-based notice parser/precedent templates, workstation Tally XML bridge, staged bank payout prep, and security controls evidence vault are gated by feature flags in `FeatureKeys.DisabledByDefault` unless explicitly enabled. See [`docs/HISTORY.md`](docs/HISTORY.md) for the sprint-by-sprint log.

## What's inside

```
CaDesk.slnx
├─ src/
│  ├─ CaDesk.Domain/          Entities: Firm, Client (+ contacts, groups, notes, custom fields), base types
│  ├─ CaDesk.Application/     ITenantContext, IAppDbContext, ClientService (use cases)
│  ├─ CaDesk.Infrastructure/  AppDbContext (tenant filter + stamping), RLS interceptor,
│  │                          SQL migrations + DbMigrator, PlatformDb
│  └─ CaDesk.Api/             Minimal API, JWT auth, TenantMiddleware, endpoints, Dockerfile
├─ tests/
│  ├─ CaDesk.UnitTests/         Tenant context, naming
│  └─ CaDesk.IntegrationTests/  Real API + real PostgreSQL: Firm A vs Firm B
├─ web/                       React + Vite + TypeScript (Sprint 1 test screen)
├─ deploy/                    db-init.sql (roles), Caddyfile
├─ docker-compose.yml
└─ .github/workflows/ci.yml
```

## How firm data is kept apart (two locks)

1. **EF Core global query filter** — every `ITenantOwned` table is filtered to the firm in the
   token; new rows get the firm stamped; changing another firm's row throws.
2. **PostgreSQL row-level security** — the API connects as `cadesk_app`, which is not a table owner.
   On every connection open, `TenantConnectionInterceptor` runs
   `set_config('app.firm_id', <firm>)`. Policies only show rows for that firm. With no firm set,
   nothing is visible. Even hand-written SQL cannot cross firms.

Migrations and firm sign-up use the owner role `cadesk_owner` (via `DbMigrator` and `PlatformDb`) — keep
that connection string away from anything firm users can reach.

## Prerequisites

- .NET 10 SDK
- Node.js 22
- PostgreSQL 16 or 17 (local install or Docker)

## Run locally (without Docker for the API)

```bash
# 1. Database roles + databases (once). With Docker:
docker compose up -d db          # runs deploy/db-init.sql on first start
#    Or with a local PostgreSQL:
psql -U postgres -f deploy/db-init.sql

# 2. API (applies migrations on start) -> http://localhost:5080
dotnet run --project src/CaDesk.Api

# 3. Web -> http://localhost:5173
cd web && npm install && npm run dev
```

Open http://localhost:5173 → **Create a firm** → you're the Partner. Then:
- **Users** → invite a team member → open the invite link in a private window → they join as Staff.
- **My security** → set up two-step sign-in with an authenticator app.
- Create a second firm in another browser: each sees only its own clients and users.

## Run the tests

```bash
dotnet test CaDesk.slnx
```

Integration tests use the `cadesk_test` database created by `deploy/db-init.sql`.
To point them elsewhere set `CADESK_TEST_APP_CS` and `CADESK_TEST_OWNER_CS`.

## Run everything in Docker

```bash
docker compose up --build
# open https://localhost  (Caddy uses a local certificate; accept it in the browser)
```

On a server: set `SITE_ADDRESS=app.yourdomain.com`, `API_ENVIRONMENT=Production` and real passwords /
`JWT_SIGNING_KEY` in a `.env` file. Caddy then gets the HTTPS certificate automatically.
Change the role passwords in `deploy/db-init.sql` before the first start on a server, and remove the
`5432` port mapping.

## API (Sprint 1)

| Method | Route | Notes |
| --- | --- | --- |
| GET | /api/health | Anonymous |
| GET | /api/health/db | Anonymous |
| POST | /api/auth/signup | New firm + first user (Partner). Rate limited |
| POST | /api/auth/login | Returns `ok`, `mfa_required` (+ `mfaToken`) or `choose_firm` |
| POST | /api/auth/mfa/verify | Code from authenticator app or a recovery code |
| POST | /api/auth/refresh | Uses the `cadesk_rt` HttpOnly cookie; rotates it |
| POST | /api/auth/logout | Ends the session family |
| POST | /api/auth/accept-invite | Join a firm from an invitation |
| GET | /api/auth/me | Profile, roles, permissions |
| POST | /api/auth/password | Change password; signs out other sessions, returns a new one |
| POST | /api/auth/mfa/setup · /enable · /disable | Two-step sign-in |
| GET / PUT | /api/users · /api/users/{id} | `users.read` / `users.manage` |
| GET / POST / PUT / DELETE | /api/roles | `users.read` / `roles.manage` (built-in roles are fixed) |
| GET | /api/permissions | `roles.manage` |
| GET / POST / DELETE | /api/invitations | `users.manage` |
| GET | /api/login-events | `audit.read` |
| GET / POST / PUT / DELETE | /api/clients | `clients.read` / `clients.write` / `clients.delete` |

## Adding a migration

Add the next file in `src/CaDesk.Infrastructure/Persistence/Migrations/`, e.g. `0002_users.sql`.
Files run once each, in name order, as `cadesk_owner`.

**Zero-downtime & rollback rule (`Sprint 75.5` — expand, migrate, contract):**
Every release's migrations must remain backwards-compatible with the **previous** release's running code so an instant rollback (`./deploy/deploy.sh --rollback`) never breaks queries:
1. **Expand:** add new nullable columns, new tables, or new indexes without dropping or renaming columns that old code still reads/writes.
2. **Migrate:** backfill data and deploy code that handles both old and new shapes.
3. **Contract:** drop superseded columns, constraints, or tables only in a *subsequent* release after the old code is completely gone.

For every new firm-owned table:

```sql
alter table <t> enable row level security;
create policy tenant_isolation on <t>
  using (firm_id = app_current_firm()) with check (firm_id = app_current_firm());
grant select, insert, update, delete on <t> to cadesk_app;
```

…and make the entity implement `ITenantOwned` (usually by inheriting `TenantEntity`).

## Deploy and operate

- **Canonical production path (up to ~50 firms):** one Mumbai VM with `docker-compose.prod.yml` (see [`deploy/HOSTING.md`](deploy/HOSTING.md) and `deploy/precheck-prod.sh`). Release images are
  built, Trivy-scanned and pushed to GHCR by `.github/workflows/release.yml`; deploy and roll back with
  `deploy/deploy.sh <commit-sha>`.
- **Point-in-time recovery:** `docker-compose.pitr.yml`, `deploy/pitr/verify-pitr.sh`, and `deploy/pitr/README.md`.
- **Kubernetes (optional HA >50 firms) & Free Eval PaaS:** documented in [`deploy/HOSTING.md`](deploy/HOSTING.md) (`deploy/k8s/`, `deploy/free/`).
- **Operating it:** `docs/RUNBOOK.md` (restore & PITR drill, secret rotation, breach response, firm erasure, MFA recovery).
- **Migration rule:** each release's migrations must work with the previous release's code (expand, migrate, contract),
  so a rollback never meets a schema it can't read.
- **Production readiness status:** `docs/ROADMAP-PRODUCTION.md`.

## Feature history

What each sprint added, desk by desk, is in [`docs/HISTORY.md`](docs/HISTORY.md).

## Notes

- Package versions are in `Directory.Packages.props`. If restore can't find a version,
  update it there.
- If you already ran Sprint 1 locally, its database just gets migration `0002_identity.sql` on next start.
  Old test firms made with the Sprint 1 dev endpoint have no users; create new firms through sign-up.
