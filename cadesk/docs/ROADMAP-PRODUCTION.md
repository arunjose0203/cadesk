# CaDesk: Production readiness (Sprints 73–80)

Written 29 Nov 2026 after reading the code at commit `757f1ab`. This follows `ROADMAP-COMMERCIAL.md` (Sprints 65–72).

## 0. Status on 31 Dec 2026

The planned code is written. What is left needs a server, a CA, a lawyer or the owner.

| Sprint | What is left |
| --- | --- |
| 73 Pilot gate | Production VM live (73.10), restore drill on a fresh VM (73.4) |
| 74 Account recovery | k6 load test on a production-size VM (74.5) |
| 75 Monitoring | Staging VM, each alert fired once on staging, rollback rehearsal |
| 76 Security II | First ZAP run (needs staging) |
| 77 Data protection | Placeholders filled and lawyer sign-off on the legal pages (77.1), tabletop exercise (77.5) |
| 78 Getting paid | Razorpay live keys and CaDesk's own GSTIN, a CA checks one invoice (78.2), then `SUBSCRIPTIONS_ENFORCE_EXPIRY=true` (78.3) |
| 79 Only sell what's real | Files accepted by the FVU, the ITD utility and the GSTN offline tool; one e-invoice file accepted by the IRP bulk upload, one e-way bill file by the e-way bill portal, and one payment CSV by a bank (79.6) |
| 80 Resilience | Turn PITR on and test it, second restore drill, k6 at 2x, screen-reader and Safari/Android pass, go/no-go |

Done on 29-31 Dec: no-login flows (76.1), 12-desk isolation tests (76.5), Razorpay plan purchase, GST invoice PDF, trial
reminders and operator console (78.1-78.4), e2e in CI (73.9), personal data masked in all server logs (77.4),
`pg_stat_statements` with `deploy/ops/slow-queries.sql`, migration `0087_query_performance_indexes.sql` (`pg_trgm` GIN +
composite indexes) + single-pass `DeadlineService.ListAsync` summary, `SCALE=2` load script (80.3), `deploy/HOSTING.md` (80.4),
`deploy/pitr/verify-pitr.sh` + `--pitr` precheck + `RUNBOOK.md` §4.2 PITR restore drill (80.1-80.2), modular `web/src/api/` split,
trimmed navigation, product wording & `<SchemaNotice />` currency warnings across ITR-1–7/3CD/TDS/GSTR-1/GSTR-9 (79.1-79.5),
skip links, modal ARIA/`Escape`, multi-browser Playwright config (`chromium`, `edge`, `firefox`, `webkit`, `android-chrome`), and
WCAG 2.1 AA + keyboard E2E verified (`80.5`), CDNURA & Table 10 B2CSA in GSTR-1, GSTR-9 Tables 4–18 + Table 18 HSN upload, real NIC 1.1 e-invoice & 1.0.0621 e-way bill bulk JSON + portal IRN/EWB recording, and maker-checker payment batches with bank CSV exports & UTR recording (migrations `0089`–`0090`). Also fixed earlier in branch:
**client invoices printed a sample GSTIN, address, bank account and UPI ID for every firm** (migration 0086; firms now enter
their own in Settings > Billing); and **audit, FEMA, CSR and anti-profiteering reports avoid invented UDINs/IDs when blank** (migration `0088`).

Not offered, because each needs an agreement CaDesk does not have: registering IRNs by API (a GSP), live bank feeds (a licensed
Account Aggregator) and paying by API (a bank or payment provider). E-invoices, e-way bills and payments work through upload files
instead, and both features stay off until a firm turns them on in Settings.

ITR and 3CD files still need a well-formed value where one is missing, so they use a placeholder and list a warning.

Done on 2 Dec: rate limits on every anonymous route plus a per-user limit (76.2), hashed
header-only agent tokens (76.3), no raw exception text to clients (76.4), WhatsApp webhook signature check (76.1),
RLS coverage test and migration 0076 fixing 16 tables whose policies errored instead of returning no rows (76.5),
Dependabot + NuGet/npm vulnerability gates + ZAP workflow (76.6), DPDP request queue for portal and staff (77.2),
firm export ZIP + account closure + erasure after 90 days (77.3), breach runbook (77.5), trial/period read-only
gate behind `Subscriptions:EnforceExpiry` (78.3), PITR with pgBackRest (80.1, opt-in), k8s single worker +
keys in PostgreSQL + no `:latest` + placeholder secrets (80.4), README split into `docs/HISTORY.md` and lint
warnings fail CI (79.4). Also fixed, not in this roadmap: **client-portal tokens carried `clients.read` and could
call staff routes** (a client could list every client of the firm); portal tokens are now confined to `/api/portal`.

Also added on 2 Dec (domain gaps, not in this roadmap; details in `docs/HISTORY.md`): Form 121 / 15G / 15H register
for payer clients, updated return (ITR-U) calculator and case tracker, trust audit report planner (Form 10B / 10BB,
Form 112 from tax year 2026-27), and LLP Form 11 / Form 8 with LLP fees. **LLPs could not be added before**: the
company master rejected every LLPIN as an invalid CIN.

## 1. Short answer

CaDesk is not ready for paying firms yet. It is also not ready for the pilot firms' real client data until Sprint 73 is done.

The foundations are good. What's missing falls into three groups:

1. **Defects in the code.** Three of them block real data: anyone can upgrade their own plan, user text in reports can run scripts, and a restore would lose sign-in keys and documents.
2. **Production operations that don't exist yet.** Off-site backups of everything a restore needs, monitoring and alerts, error tracking, log retention, a staging server, and a deploy and rollback path.
3. **Checks and SaaS basics never done.** The Sprint 66–72 checks were never run (offline tools, FVU, load test, restore drill, legal review). The product also lacks things every paid SaaS needs: password reset, email verification, self-serve billing, DPDP requests and firm offboarding.

`PILOT.md` has onboarding starting 30 Nov. **Recommendation:** do Sprint 73 first and onboard the firms on Fri 4 or Sat 5 Dec. Monthly GSTR-1 is due 11 Dec, so the November cycle still fits.

## 2. What was checked

| Check | Result (Verified 31 Dec 2026) |
| --- | --- |
| `npm run lint -- --max-warnings 0` | **Pass** — 0 errors, 0 warnings (`eslint.config.js` restricts `fetch` to `src/api/client.ts`) |
| `npm test` | **Pass** — **76 / 76** Node unit tests (`node --experimental-strip-types`) |
| `npm run build` (`tsc -b && vite build`) | **Pass** — 558 modules built cleanly |
| `npm audit --omit=dev` | Covered in CI (`.github/workflows/ci.yml`) |
| `dotnet test` (.NET 10 SDK + PG 17) | **Pass** — **994 / 994** unit + **240 / 240** integration (including `SchemaDriftTests`, `RlsCoverageTests`, `PermissionCoverageTests`, `Sprint76–79`) |
| Playwright E2E (`web/e2e/01–17`) | **Pass** — **35 / 35** in Chrome (`49.8s`) + **14 / 14** in Edge (`19.7s`, WCAG 2.1 AA light/dark + keyboard + responsive `360–1440px`) |
| GitHub Actions CI | Configured at `/.github/workflows/ci.yml` (`gitleaks`, `api`, `web`, `e2e`) + `release.yml` + `zap-baseline.yml` |

**Already solid:**

- Two-lock tenancy: an EF query filter plus PostgreSQL row-level security, and the API's database role is not the table owner.
- Sign-in tokens: the refresh token is an HttpOnly, SameSite=Strict cookie and the access token is kept only in memory.
- Two-step sign-in: TOTP with hashed recovery codes.
- Sign-in rate limit and account lockout.
- Razorpay webhook signatures are checked (HMAC, constant-time compare).
- Migrations run in transactions under an advisory lock.
- Backups are encrypted, with daily/weekly/monthly rotation.
- Uploaded files are scanned by ClamAV, and document downloads are served with `CSP: sandbox`.
- Permission-coverage and tenant-isolation tests exist.

## 3. Defects found in the code

### Blockers: fix before real client data goes in

| ID | Problem | Evidence | Fix (sprint) |
| --- | --- | --- | --- |
| **B1** | **Any partner can give their own firm a free top plan.** `POST /api/subscriptions/admin/apply-upgrade` needs only `settings.manage`, which every partner has. It accepts any tier, including `INTERNAL`, which unlocks every desk. It also marks the invoice Paid and sets a one-year period. | `src/CaDesk.Api/Endpoints/SubscriptionEndpoints.cs:39`, `src/CaDesk.Application/Subscriptions/SubscriptionService.cs:150`, `src/CaDesk.Domain/Subscriptions/PlanDesks.cs:40` | Remove the route; plan changes become operator-only (73.1, console in 78.4) |
| **B2** | **Stored XSS through generated HTML reports.** 13 of the 14 server-side HTML builders put user text into HTML without encoding; only `TaxCopilotService` encodes. The web app shows this HTML with `window.open()` + `document.write()` (11 places) or `<iframe srcDoc>` without `sandbox` (6 places). Either way it runs on CaDesk's origin and can call the API as the signed-in user. The CSP doesn't stop it because it allows `'unsafe-inline' 'unsafe-eval'`. `DisputeReason` is typed by the outside party on the public SA 505 page, so once that page works (H1), anyone with a confirmation link could plant a script that runs when the auditor opens the summary. | `src/CaDesk.Domain/Audit/ConfirmationEntities.cs:222,241,296,302`; also `AqmmService`, `AuditService`, `BankFeedService`, `GstInvoiceEngine`, `CommunicationGatewayService`, `OfficeService`, `SecurityComplianceService`, `AuditorReportEntities`, `EsgCsrEntities`, `FemaFirmsFlaEntities`, `IbcCirpEntities`, `TaxLitigationEntities`; `deploy/Caddyfile:95` | Encode, show reports in a sandbox, tighten the CSP (73.2, 73.3) |
| **B3** | **A restore would lose two-step sign-in, saved secrets and documents.** `backup-db.sh` only dumps PostgreSQL. Two volumes are not backed up. `dpkeys` holds the Data Protection keys that decrypt MFA secrets and every firm secret in `SecretStore` (Razorpay key and webhook secrets, WhatsApp tokens). `documents` holds the vault, because `.env.production.example` defaults to `DOCUMENTS_STORAGE=Local`. Backups also stay on the same server unless `BACKUP_S3_BUCKET` is set. If the server is lost, the database restores but nobody with two-step sign-in can log in, saved secrets can't be read, and client documents are gone. | `deploy/backup/backup-db.sh`, `src/CaDesk.Api/Configuration/SecretStore.cs:24`, `docker-compose.prod.yml` volumes | S3 for documents, back up the keys, store off-site, test a restore (73.4) |

### High: fix before paid launch

| ID | Problem | Evidence | Fix (sprint) |
| --- | --- | --- | --- |
| **H1** | **No-login flows can't find their data.** Requests without a sign-in have no firm, so `app.firm_id` is empty and every row-level security policy returns nothing. `IgnoreQueryFilters()` only skips the EF filter, not row-level security. Broken: SA 505 public confirmation (GET and POST), Tally/Busy agent endpoints, the WhatsApp delivery webhook and portal OTP. Portal uploads, client portal sign-in, the branch-auditor portal and the Razorpay webhook do set the firm and work. No integration test calls the broken routes. | `src/CaDesk.Application/Audit/AuditService.cs:1762`, `src/CaDesk.Api/Endpoints/LedgerSyncEndpoints.cs:50-139`, `src/CaDesk.Api/Endpoints/CommunicationGatewayEndpoints.cs:39,63`, `src/CaDesk.Infrastructure/Persistence/TenantConnectionInterceptor.cs` | Switch off now (73.5); fix after B2 (76.1) |
| **H2** | **8 downloads always fail with 401.** They call `fetch()` directly and read a token from `localStorage` that is never written (the token lives in memory), or send no token at all. The 401 body is then shown as the document. | `web/src/api.ts:1440,7867,8069`, `ForeignRemittancePage.tsx:399,528`, `IbcCirpDeskPage.tsx:481`, `EsgCsrDeskPage.tsx:408`, `TaxLitigationDeskPage.tsx:333` | `apiText()`/`apiBlob()` helpers plus a lint rule (74.4) |
| **H3** | **Features that look real but aren't connected to anything.** E-invoicing generates the IRN, Ack No and "signed QR" locally. A QR that the IRP didn't sign is not a valid e-invoice, and an invoice issued without IRP registration isn't a valid invoice under CGST Rule 48. "Open Banking live feed" creates an empty statement. Vendor payout batches reach `Completed` with no money moved and the UTR stays empty. The Tally/Busy "live sync agent" has server routes but no agent program in this repo. The only real outbound integrations are SMTP, SendGrid, SES, WhatsApp Cloud, Razorpay and S3. | `src/CaDesk.Application/EInvoicing/EInvoicingService.cs:39-83`, `src/CaDesk.Application/ConnectedBanking/ConnectedBankingService.cs:158,346,356` | Switch off now (73.5); build, relabel or remove (79.1) |
| **H4** | **No "forgot password" and no email verification.** The auth routes are signup, login, MFA, refresh, accept-invite, logout and change password. A partner who forgets their password can only be helped through the database. | `src/CaDesk.Api/Endpoints/AuthEndpoints.cs` | 74.1–74.3 |
| **H5** | **There is no real monitoring.** `/metrics` is anonymous and Caddy exposes it to the internet. It runs two `COUNT` queries per hit, and those counts go through row-level security with no firm, so they always read 0. There are no request rate, error or latency metrics. Readiness doesn't really check storage or ClamAV and returns `ex.Message` publicly. There is no error tracking, no log shipping and no alerts. | `src/CaDesk.Api/Endpoints/SystemEndpoints.cs:91,94-107,207`, `deploy/Caddyfile:32`, `Directory.Packages.props` | Block now (73.7); full setup (75.1–75.4) |
| **H6** | **Every deploy breaks open tabs.** The service worker has a fixed cache name (`cadesk-pwa-v1`) and serves `/` stale-while-revalidate. After a release, users get the old `index.html`, which points at chunk files that no longer exist, so desks fail to load. | `web/public/sw.js:2,52` | 73.8 |
| **H7** | **Unsafe config fallbacks.** `appsettings.json` ships a 41-character dev JWT key, which passes the ≥32-character check, so a deploy that forgets `Jwt__SigningKey` runs with a key that's in the repo. The WhatsApp verify token falls back to `cadesk_meta_verify_secret`. The WhatsApp POST webhook doesn't check `X-Hub-Signature-256`. `appsettings.json` points at a Supabase pooler while the compose file runs its own PostgreSQL. `k8s/02-secret.yaml` has sample passwords. | `src/CaDesk.Api/Program.cs:221`, `appsettings.json`, `CommunicationGatewayEndpoints.cs:55` | 73.6, 76.1, 80.4 |
| **H8** | **Anonymous routes have no rate limit, and 42 places return raw exception text.** Unlimited routes: portal OTP (it sends WhatsApp/email, which costs money and can be abused), public confirmations, agent routes and the WhatsApp webhook. Agent tokens are stored and compared in plain text, returned in list responses and accepted in the query string. | `CommunicationGatewayEndpoints.cs:39`, `src/CaDesk.Application/LedgerSync/LedgerSyncService.cs:90,543`, `grep "ex.Message" src/CaDesk.Api` | 76.2–76.4 |
| **H9** | **No database-level tests for 12 desks.** Sprints 51–61 have no integration tests against real PostgreSQL with row-level security: TaxLitigation, EsgCsr, IbcCirp, UaeTax, PracticeHealth, LedgerSync, ConnectedBanking, PartnerCompanion, SecurityCompliance, Aqmm, CommunicationGateway and TaxCopilot. Migration `0068` already had to patch grants and row-level security for tables from Sprints 53, 54, 71 and 72, which is the same kind of bug. | `tests/CaDesk.IntegrationTests/` | 76.5 |
| **H10** | **Data protection obligations aren't built.** Legal drafts exist, but there is no flow for data-principal requests (access, correction, erasure, grievance), no firm export or offboarding, and no breach runbook. CERT-In expects incidents reported within 6 hours and logs kept for 180 days; Docker's `json-file` (5 × 50 MB) keeps days, not months. | `grep` finds no erasure or export code; `docker-compose.prod.yml` logging | 75.3, 77.x |
| **H11** | **Up to a day of work can be lost, and there is one server.** Backups are a daily `pg_dump` at 02:00 UTC with no WAL archiving. A disk failure during filing season loses that day's work. | `deploy/backup/crontab` | 80.1 |
| **H12** | **No operator tools.** Plan changes, problem reports and firm suspension are done with SQL as the owner role. | `docs/PILOT.md:19-23,65-73` | 78.4 |
| **H13** | **CaDesk can't take payment for itself.** "Upgrade" only creates a pro-forma invoice. Self-serve checkout and the GST invoice for the subscription, both planned in Sprint 69, were not built. | `SubscriptionService.cs:131` | 78.1–78.3 |

### Medium

| ID | Problem | Fix (sprint) |
| --- | --- | --- |
| M1 | 52 lint warnings. Most are missing effect dependencies on data-loading effects, which can show stale data after switching client or year. | 79.4 |
| M2 | `api.ts` is 10,015 lines; `AuditWorkspacePage.tsx` is 3,400 lines; there are 57 desks in the navigation. | 79.3, 79.4 |
| M3 | The README is 181 KB of sprint history, and there is no operations runbook. | 75.7, 79.4 |
| M4 | Repo hygiene: there is no root `.gitignore`, so `test-results/` at the root is untracked noise. 12 screenshots are committed under `Claude outputs/`. | 73.9 |
| M5 | k8s: 2 API replicas share a `ReadWriteOnce` keys volume, images use `:latest`, and the settings cache is per pod (`SettingsService.cs:32`), so a settings change shows on one pod only until the cache expires. | 80.4 |
| M6 | The ITR-1, ITR-4 and 3CD exports target AY 2026-27 schemas, and that season is over. FY 2026-27 (AY 2027-28) is the first year under the Income-tax Act 2025, and its CBDT schemas will change. | 79.5; plan a sprint when CBDT publishes them |

## 4. Carried over from `ROADMAP-COMMERCIAL.md` and `PILOT.md`

These are checks and decisions, not code:

- [ ] `dotnet build` + `dotnet test` + `npm run e2e` green in CI and against staging (73.9, 75.6).
- [ ] GSTR-1 JSON imported into the GSTN offline tool for each pilot firm (73, CA partner); 3B Table 4 mapping and one GSTR-9 year checked by a CA (79.6).
- [ ] ITR-1, ITR-4 and 3CD JSON imported into the ITD utility (79.6).
- [ ] 24Q, 26Q and 27Q `.txt` files passed through the Protean FVU (79.6). The Q3 TDS returns are due 31 Jan 2027.
- [ ] Razorpay test-mode payment link and webhook (74, CA partner).
- [ ] S3 tested with a real bucket (73.4); dossier PDF opened in Acrobat.
- [ ] **24 placeholders** in `web/public/legal/*.html` and `help/report-a-problem.html` filled: operator legal name, registered address, grievance officer name and email, hosting provider, email/SMS provider, city, notice periods, support email and number. Then a lawyer review. `precheck-prod.sh` fails until they are filled.
- [ ] k6 load test on a production-size server (no `summary.json` yet) (74.5).
- [ ] Nightly backup plus a tested restore on a spare machine; uptime alert on `/health/ready` (73.4, 73.10).
- [ ] 3 pilot firms confirmed (the table in `PILOT.md` is still empty).
- [ ] Desk-to-plan split confirmed.
- [ ] Landing, sign-up and sign-in pages restyled (Sprint 65 leftover).
- Later: B2CSA/CDNURA amendments, the GSTR-9 upload file, GSTR-9 Tables 6–19, and PDFs for invoices and the other desks.

## 5. Sprints

Same rules as before: one sprint is one week for one developer. "You" means the owner or CA partner (not code). Estimates are in developer days.

| Sprint | Dates | Theme | Exit |
| --- | --- | --- | --- |
| **73** | 30 Nov – 4 Dec | Pilot gate | B1–B3 closed; broken/simulated features off; production live with a tested restore; firms onboarded |
| **74** | 7 – 11 Dec | Account recovery + pilot week 1 | Forgot password, email verification, MFA recovery; downloads fixed; load test passed |
| **75** | 14 – 18 Dec | See problems before firms do | Metrics, error tracking, 180-day logs, alerts, staging, deploy and rollback |
| **76** | 21 – 24 Dec | Security hardening II | No-login flows fixed and tested; rate limits; RLS coverage test; CI scanning |
| **77** | 28 Dec – 1 Jan | Data protection | Pilot review (28 Dec); DPDP requests; firm export/offboarding; breach runbook |
| **78** | 4 – 8 Jan | Getting paid | Self-serve purchase, GST invoice, trial expiry, operator console |
| **79** | 11 – 15 Jan | Only sell what's real | Decision per simulated desk; filing outputs validated; code health |
| **80** | 18 – 22 Jan | Resilience + GA gate | Point-in-time recovery; second restore drill; go / no-go |

---

### Sprint 73: Pilot gate (Mon 30 Nov – Fri 4 Dec)

**Goal:** real client data can go in safely, production is running, and firms onboard on Fri 4 or Sat 5 Dec.

| # | Task | Where | Done when | Days |
| --- | --- | --- | --- | --- |
| 73.1 | **Close B1.** Delete `/admin/apply-upgrade` from the firm API. Add an operator command run on the server as the owner role (`dotnet CaDesk.Api.dll ops set-plan --firm <id> --tier GROWTH`, or `deploy/ops/set-plan.sql`). It allows only STARTER, GROWTH or ENTERPRISE; DEMO, DEV and INTERNAL only from SQL. | `SubscriptionEndpoints.cs:39`, `SubscriptionService.cs:150` | Integration test: a partner calling the old route gets 404; `/upgrade` still only creates a pending order | 0.5 |
| 73.2 | **Close B2, server side.** One `Html.E()` helper (`WebUtility.HtmlEncode`) used for every interpolated value in the 13 builders. Add a test that fills every string field with `<img src=x onerror=alert(1)>` and asserts no builder output contains a raw `<img`. | 13 files listed under B2 | The new unit test passes for every builder | 1.0 |
| 73.3 | **Close B2, browser side.** Replace the 11 `window.open + document.write` calls and the 6 bare `srcDoc` frames with one `<HtmlPreview>`: `<iframe sandbox srcDoc>` with no `allow-same-origin` and no scripts. Print and download go through the Sprint 70 PDF writer (`web/src/pdf`). HTML responses from the API get `Content-Security-Policy: sandbox`, as `DocumentEndpoints.cs:106` already does. In the Caddy CSP, drop `'unsafe-eval'`, move the inline `<script>` in `web/index.html` to a file, and drop `'unsafe-inline'` from `script-src`. | `web/src/*Page.tsx`, `deploy/Caddyfile`, `web/index.html` | `grep document.write web/src` is empty; E2E is green with the stricter CSP | 1.0 |
| 73.4 | **Close B3.** In production, use `DOCUMENTS_STORAGE=S3` (a Mumbai bucket with versioning). The backup job also archives `/keys`, encrypted with a second passphrase, and pushes the DB dump and keys to a bucket in another account or region with versioning or Object Lock. Any failed part fails the healthcheck ping. Keep both passphrases off the server (password manager plus a sealed paper copy). | `deploy/backup/*`, `docker-compose.prod.yml` (mount `dpkeys` read-only into `backup`), `.env.production.example` | **Restore drill on a fresh VM:** a partner signs in **with two-step sign-in**, opens a client document, and Settings → Payments shows the Razorpay secret as set. The time taken is written in `PILOT.md`. | 1.0 |
| 73.5 | **Switch off what's broken or not real**, for all firms: SA 505 public confirmation sending, ledger sync, connected banking and payouts, e-invoicing, WhatsApp webhook processing, and the portal OTP route. Use `FeatureFlagService` defaults and hide them from the navigation and the plan page. | `src/CaDesk.Application/Features`, `PlanDesks.cs`, `web/src/shell/nav.tsx` | A Growth firm can't open them; the API returns 403 or 404 | 0.25 |
| 73.6 | **Startup guards.** In Production, refuse to start if the JWT key equals the repo's dev key, if email `Mode=Log`, or if WhatsApp `Mode=Cloud` has no verify token. Remove the `cadesk_meta_verify_secret` fallback. Remove the dev key and the Supabase strings from `appsettings.json`. | `Program.cs:221`, `appsettings.json`, `CommunicationGatewayEndpoints.cs:55` | One test per guard | 0.25 |
| 73.7 | **Edge.** Caddy returns 404 for `/metrics` and `/api/metrics`; readiness stops returning `ex.Message`. | `deploy/Caddyfile:32`, `SystemEndpoints.cs:91` | `curl https://<site>/metrics` → 404 | 0.25 |
| 73.8 | **Service worker.** Cache name includes the build id; navigations and `index.html` are network-first; a failed lazy chunk reloads the page once. | `web/public/sw.js`, `web/vite.config.ts`, desk loader in `web/src/shell` | Two deploys on the server; an open tab picks up the new build with no desk errors | 0.5 |
| 73.9 | **Prove the build.** Install the .NET 10 SDK, start the local PostgreSQL 17 service, then run `dotnet build`, `dotnet test` (unit, integration and schema drift) and `npm run e2e`. Confirm GitHub Actions is green on `main`. Add a root `.gitignore` for `test-results/`. | — | Everything green; counts recorded in `PILOT.md` | 0.5 |
| 73.10 | **Production server.** One VM in Mumbai (4 vCPU / 8 GB / 100 GB SSD is plenty for 3 firms), SSH keys only, firewall open on 22/80/443 only, automatic security updates. Set up DNS, run `precheck-prod.sh --init-env`, set up the mail domain with SPF, DKIM and DMARC, then `docker compose -f docker-compose.prod.yml up -d` and `precheck-prod.sh --site`. Add an uptime check on `/health/ready` every minute alerting a phone, and a backup healthcheck ping. | `deploy/` | precheck passes; a test reminder email lands in a Gmail inbox, not spam | 1.0 |
| | | | **Total** | **6.25** |

**You:** fill the 24 placeholders and book the lawyer; confirm the 3 firms in `PILOT.md`; have the CA partner import one CaDesk GSTR-1 JSON per pilot firm into the GSTN offline tool.

The sprint is about 6 developer days. If it slips, onboard on Mon 7 Dec: monthly GSTR-1 is due 11 Dec and IFF 13 Dec, so the cycle still works.

**Exit:** B1–B3 closed; H1 and H3 features off; production up with a restore drill passed; precheck clean; firms onboarded.

---

### Sprint 74: Account recovery + pilot week 1 (7 – 11 Dec)

This is GSTR-1 week, so 1.5 days are kept free for pilot bugs. `PILOT.md` promises an answer to blockers within 2 hours.

| # | Task | Where | Done when | Days |
| --- | --- | --- | --- | --- |
| 74.1 | **Forgot password.** An emailed single-use link: a random token stored hashed, 30-minute expiry, one open token per user. The reply is the same whether or not the email exists. Rate-limited per IP and per email. A reset revokes all refresh tokens and is written to the audit log and login history. Includes the web screens. | `AuthEndpoints.cs`, `AuthService.cs`, `web/src/AuthScreens.tsx`, new migration | Integration tests: a link works once; expired or used links are refused; other sessions are signed out | 1.5 |
| 74.2 | **Email verification at sign-up.** Until the partner clicks the link, the firm can't invite users or import clients. Resend is rate-limited. | same | E2E: sign up → verify → full access | 0.75 |
| 74.3 | **Two-step sign-in recovery.** A partner can reset a staff member's two-step sign-in; the action is audited and the user is emailed. Write the operator procedure for a sole partner who lost both phone and recovery codes (identity check, then an operator command). | `UserEndpoints.cs`, `docs/RUNBOOK.md` | Test + runbook entry | 0.5 |
| 74.4 | **Fix H2.** Add `apiText()` and `apiBlob()` to `api.ts` (adds the token, refreshes on 401, throws on errors) and use them in the 8 places. Add an ESLint `no-restricted-globals` rule for `fetch` outside `api.ts`. | `web/src` | Lint rule on; E2E for 2 of the downloads | 0.5 |
| 74.5 | **Load test** on a copy of the production VM size, never on production itself. Record the `summary.json` numbers in `deploy/load/README.md` and fix any target that's missed. | `deploy/load` | All k6 thresholds pass | 0.5 + fixes |
| 74.6 | Pilot support buffer | — | No blocker open more than a day | 1.5 |
| | | | **Total** | **5.25** |

**You:** test-mode Razorpay link plus webhook on one pilot firm's invoice; Friday pilot calls (`docs/pilot-notes/`).

---

### Sprint 75: See problems before firms do (14 – 18 Dec)

| # | Task | Where | Done when | Days |
| --- | --- | --- | --- | --- |
| 75.1 | **OpenTelemetry** in the API: HTTP metrics per route (rate, errors, duration), Npgsql, outbound HTTP and runtime. The Prometheus endpoint goes on an internal port that Caddy doesn't route. This replaces the hand-written `/metrics`. Firm and client counts are worked out by a background job as the owner role, not on every scrape. | `Program.cs`, `SystemEndpoints.cs`, `Directory.Packages.props` | A dashboard shows p95 per route and the error rate | 1.0 |
| 75.2 | **Error tracking for the API and the web app**: Sentry, or self-hosted GlitchTip to keep data in India. Scrub PAN, Aadhaar, GSTIN, phone and email. Tag each error with the existing `E-XXXXXXXXXX` reference and the firm id. Upload source maps at build time; don't serve them. | API + `web/src/main.tsx` | A test error shows up with the firm id and no PAN | 0.75 |
| 75.3 | **Logs off the server** (Grafana Loki, Better Stack, or OpenSearch hosted in India), kept **180 days** (CERT-In). | `docker-compose.prod.yml` | Search by `E-` reference works; retention set | 0.5 |
| 75.4 | **Alerts to a phone** for: 5xx above 1% for 5 min, p95 above 1.5 s, `/health/ready` down, backup ping missed, disk above 80%, TLS certificate under 14 days, ClamAV down, notification outbox older than 30 min, DB connections above 80%. Readiness really checks ClamAV (`PING`) and does a write/read probe on the file store. | `SystemEndpoints.cs:94` | Each alert fired once on staging | 0.75 |
| 75.5 | **Release pipeline.** Actions builds the api, web and backup images tagged with the commit SHA, scans them with Trivy and pushes them to GHCR. `deploy/deploy.sh <sha>` pulls and restarts; rollback is the previous SHA. Write the migration rule in the README: each release's migrations must work with the previous release's code (expand, then migrate, then contract). | `.github/workflows`, `deploy/` | Deploy and rollback rehearsed on staging, under 10 min each | 1.0 |
| 75.6 | **Staging server**: a smaller VM with the same compose file, its own secrets and anonymised seed data. Every `main` build deploys there first. | `deploy/` | Staging URL live | 0.5 |
| 75.7 | **`docs/RUNBOOK.md`**: deploy, rollback, restore, rotate each secret (JWT key, DB passwords, backup passphrase, Data Protection keys), server lost, suspected cross-firm leak, ClamAV signatures stuck. | `docs/` | Read through once end to end | 0.5 |
| | | | **Total** | **5.0** |

---

### Sprint 76: Security hardening II (Mon 21 – Thu 24 Dec)

| # | Task | Where | Done when | Days |
| --- | --- | --- | --- | --- |
| 76.1 | **Fix H1 properly** (only after B2 is closed). For each flow, add a `security definer` function owned by `cadesk_owner` that maps a token to its firm (`public_confirmation_firm(token)`, `ledger_agent_firm(token_hash)`), then call `ITenantSetter.Set`. WhatsApp webhook: check `X-Hub-Signature-256` with the app secret and map the phone-number id to a firm. Portal OTP: send only to the contact on record for that portal user. | `AuditService.cs:1762`, `LedgerSync*`, `CommunicationGateway*`, new migration | Integration test through the real API with the app role for each flow; SA 505 switched back on | 1.5 |
| 76.2 | **Rate limits** on every anonymous route (per IP and per token), plus a global per-user limit for signed-in calls. | `Program.cs` | Test gets 429 past the limit | 0.25 |
| 76.3 | **Agent tokens**: store a hash, accept them in a header only, compare in constant time, never return them in lists. | `LedgerSyncService.cs:90,543` | Tests | 0.25 |
| 76.4 | **No raw exception text** to clients: replace the 42 `ex.Message` responses with fixed messages via `RequestValidationException` or ProblemDetails. | `src/CaDesk.Api/Endpoints` | `grep "ex.Message" src/CaDesk.Api/Endpoints` finds no client responses | 0.5 |
| 76.5 | **RLS coverage test.** Read `pg_catalog` and fail if any table with a `firm_id` column lacks row-level security, a policy using `app_current_firm()`, or grants to `cadesk_app`. Add a **Firm A / Firm B smoke test** for each of the 12 desks in H9: create, list and export as A; B sees nothing. | `tests/CaDesk.IntegrationTests` | Green in CI | 1.0 |
| 76.6 | **Scanning in CI**: `dotnet list package --vulnerable`, `npm audit`, Trivy, and Dependabot for NuGet, npm, Docker and Actions. Run an OWASP ZAP baseline scan against staging. | `.github/workflows` | CI fails on high CVEs; ZAP findings triaged | 0.5 |
| | | | **Total** | **4.0** |

---

### Sprint 77: Data protection (Mon 28 Dec – Thu 31 Dec)

Mon 28 Dec is the pilot review from `PILOT.md`; its findings go to the top of Sprint 78.

DPDP Rules 2025 start in phases, so check with the lawyer which duties apply now. Build them anyway, because firms will ask in vendor due diligence.

| # | Task | Where | Done when | Days |
| --- | --- | --- | --- | --- |
| 77.1 | **Final legal pages**: the lawyer's changes, a version bump (the existing acceptance screen asks users again), grievance officer details, and a sub-processor list (hosting, email, WhatsApp, Razorpay, S3, error tracking). | `web/public/legal` | precheck clean; lawyer sign-off on file | 0.25 |
| 77.2 | **Data-principal requests.** A client (via the portal) or a firm user can ask to see, correct or erase their data, or raise a grievance. The firm, which is the data fiduciary for its clients, gets a queue with due dates. CaDesk handles requests from its own users. Every step is recorded. | new module, `web/src/PortalPage.tsx` | E2E: a portal user files an erasure request, the firm completes it, and it appears in the audit log | 1.25 |
| 77.3 | **Firm export and offboarding.** A partner downloads a ZIP with every desk's data (JSON/CSV) plus documents. Closing the account suspends sign-in, deletes the data after the DPA window (the `[90]` days in `dpa.html`) and emails a deletion confirmation. Records the law says to keep (audit papers, invoices) are flagged before deletion. | new module | Integration test: the export covers every firm table; after deletion, a `pg_catalog` sweep finds no rows for that firm | 1.5 |
| 77.4 | **No personal data in logs or errors**: mask PAN, Aadhaar, phone and email. Check that full Aadhaar numbers are never stored unless a form requires it. | logging, entities | One day of staging logs has no full PAN | 0.5 |
| 77.5 | **Breach runbook**: who decides; notifying the Data Protection Board and affected people; CERT-In within 6 hours; contact list and message templates. | `docs/RUNBOOK.md` | One tabletop exercise done | 0.25 |
| | | | **Total** | **3.75** |

---

### Sprint 78: Getting paid (4 – 8 Jan)

| # | Task | Where | Done when | Days |
| --- | --- | --- | --- | --- |
| 78.1 | **Self-serve purchase** using **CaDesk's own** Razorpay account (Checkout or Subscriptions): choose a plan, pay, and a webhook activates the plan. The webhook checks the signature and is idempotent, reusing the `OnlinePayments.cs` pattern. | `src/CaDesk.Application/Subscriptions`, new webhook route | A test-mode payment activates GROWTH end to end | 1.5 |
| 78.2 | **GST tax invoice for CaDesk's fee**: CaDesk's GSTIN and the right SAC (confirm with your CA), CGST + SGST or IGST by the firm's state, numbering per FY, and an emailed PDF. | same | A CA checks one invoice | 0.75 |
| 78.3 | **Trial end and non-payment.** After the 14-day trial the firm goes read-only (it can still export). Reminders go out 7, 3 and 1 days before. Renewals get a grace period. Define what happens when a downgrade leaves a firm over the client or user limit. | `PlanAccessService.cs` | Integration test for each state | 1.0 |
| 78.4 | **Operator console**: a separate sign-in with two-step sign-in and an IP allow-list, with every action audited. It can search firms, set a plan, extend a trial, suspend and unsuspend, view and resolve problem reports, resend verification, and start two-step sign-in recovery. It replaces the SQL in `PILOT.md`. | new `/ops` area | The pilot SQL is no longer needed | 1.75 |
| | | | **Total** | **5.0** |

---

### Sprint 79: Only sell what's real (11 – 15 Jan)

| # | Task | Where | Done when | Days |
| --- | --- | --- | --- | --- |
| 79.1 | **Decide each feature switched off in 73.5** (see H3) and do the cheap part. Suggested: **e-invoicing**: go through a GSP to the IRP sandbox, or relabel as "e-invoice JSON preparation" and stop showing IRN, Ack No and QR. **Banking and payouts**: relabel as "bank statement import" until a bank or Account Aggregator partner is signed. **Ledger sync**: needs a Windows agent that talks Tally XML on port 9000, which is a separate project. **Copilot**: describe it as templates and citations; don't claim OCR or DIN lookup. | `src/CaDesk.Application`, `web/src` | A written decision per desk; labels changed | 0.5 |
| 79.2 | **Product wording audit.** The landing page is mostly about file imports, which is real. The desk headers, the plan page, help and the README still say "live feed", "1-click payout", "live sync agent" and "AI". Make each say what the desk actually does. | `web/src`, `web/public/help`, `README.md` | Read-through done | 0.5 |
| 79.3 | **Trim the navigation.** Starter shows the roughly 10 desks a small firm uses (the pilot firms' usage tells you which); the rest go under "More desks". | `web/src/shell/nav.tsx` | | 0.5 |
| 79.4 | **Code health.** Fix the 52 lint warnings and make warnings fail CI. Split `api.ts` by desk. Move the README's sprint history to `docs/HISTORY.md`, keeping the README to setup, run, test and deploy. | `web/`, `README.md` | `npm run lint` gives 0 warnings | 1.5 |
| 79.5 | **Yearly statutory refresh**: name an owner and a date for each of CBDT ITR/3CD schemas (AY 2027-28, the first under the Income-tax Act 2025), GSTN offline-tool versions, Protean RPU/FVU versions, due-date extensions and holidays. Export panels warn when the built-in schema is older than the current one. | `docs/schemas`, export panels | Calendar entries exist; warning shown | 0.5 |
| 79.6 | **Filing outputs validated**, with the CA checking and the developer fixing: 24Q, 26Q and 27Q through the Protean FVU (Q3 is due 31 Jan), 3B Table 4 and one GSTR-9 year by a CA, and ITR-1, ITR-4 and 3CD in the ITD utility. | — | Each file type is accepted with no errors | 1.5 |
| | | | **Total** | **5.0** |

---

### Sprint 80: Resilience + GA gate (18 – 22 Jan)

| # | Task | Where | Done when | Days |
| --- | --- | --- | --- | --- |
| 80.1 | **Point-in-time recovery.** `docker-compose.pitr.yml`, `deploy/pitr/verify-pitr.sh`, `--pitr` precheck, and `RUNBOOK.md` §4.2 implemented. *(Host drill pending live VM + S3 bucket.)* | `deploy/pitr`, `docs/RUNBOOK.md` | Restored to a chosen minute on a fresh VM, and timed | 1.5 |
| 80.2 | **Second restore drill**, non-developer checklist documented in `docs/RUNBOOK.md` §4.2 & `docs/PILOT.md` log. *(Host execution pending.)* | `docs/RUNBOOK.md`, `docs/PILOT.md` | Done within the RTO | 0.5 |
| 80.3 | **Performance**: added `0087_query_performance_indexes.sql` (`pg_trgm` GIN + composite indexes), single-pass `DeadlineService.ListAsync` aggregation, `deploy/ops/slow-queries.sql`, and `SCALE=2` in `deploy/load/run.sh`. *(Run `SCALE=2` against prod-sized VM before GA.)* | `Migrations/0087*`, `DeadlineService.cs`, `deploy/load` | k6 passes at 2× | 1.0 |
| 80.4 | **One hosting path.** Canonical single Mumbai VM (`docker-compose.prod.yml` + `docker-compose.pitr.yml`) documented in [`deploy/HOSTING.md`](../deploy/HOSTING.md) & `README.md`; `k8s` and `free` labeled cleanly. | `deploy/HOSTING.md`, `README.md`, `deploy/k8s` | One documented path | 0.5 |
| 80.5 | **Accessibility and browsers**: skip links, modal ARIA/`Escape`, keyboard navigation, multi-browser Playwright config (`chromium`, `edge`, `firefox`, `webkit`, `android-chrome`), and `@axe-core/playwright` light/dark checks (`35/35` Chrome + `14/14` Edge verified). *(Manual macOS Safari & physical Android sanity check optional pre-GA.)* | `web/` | Fixed or logged | 0.75 |
| 80.6 | **Go / no-go** against the checklist in §6 — software & automated verification gates green; awaiting owner/infra provisioning & CA utility sign-off. | `docs/ROADMAP-PRODUCTION.md` | Signed off | 0.25 |
| | | | **Total** | **4.5** |

## 6. Go-live checklist (what "production ready" means here)

**Security**
- [ ] B1–B3 and H1–H8 closed
- [ ] No high findings from ZAP
- [ ] Every secret used during testing rotated
- [ ] Two-step sign-in required for partners

**Data**
- [ ] Off-site, encrypted backups of the database, keys and documents
- [ ] Point-in-time recovery running
- [ ] Two restore drills passed
- [ ] RPO and RTO written down

**Operations**
- [ ] Metrics, alerts, error tracking and 180-day logs
- [ ] Staging server
- [ ] Deploy and rollback each under 10 minutes
- [ ] Runbooks written
- [ ] A named person on call

**Product**
- [ ] Only real features are sold
- [ ] Every filing file type accepted by the official tool
- [ ] Legal pages reviewed by a lawyer
- [ ] Support email and number published

**Commercial**
- [ ] Self-serve purchase with a GST invoice
- [ ] Trial expiry enforced
- [ ] Operator console

**Pilot**
- [ ] The `PILOT.md` targets met: 0 blockers open at 28 Dec, GSTR-1 under 10 minutes per client, 2 of 3 firms willing to pay

## 7. Decisions for you

1. **Pilot date:** onboard on 4–5 Dec after Sprint 73 (recommended), or keep 30 Nov with B1–B3 still open?
2. **Hosting:** a single VM in Mumbai with compose (recommended), managed PostgreSQL, or k8s? `appsettings.json` points at Supabase today.
3. **Documents in production:** an S3-compatible bucket in Mumbai (recommended) or a local volume?
4. **Each simulated desk:** build, relabel or remove (79.1)?
5. **Error tracking:** hosted Sentry (data leaves India, so it needs to be in the DPA's sub-processor list) or self-hosted GlitchTip?
6. **Legal details:** the operator's legal name, address and grievance officer for the legal pages.
