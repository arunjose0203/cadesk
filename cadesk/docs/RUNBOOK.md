# CaDesk Operator Runbook

> For CaDesk platform operators only. All server/database operator commands execute using the PostgreSQL `cadesk_owner` database role or host SSH and are never exposed over HTTP.

---

## 1. Sole-Partner Two-Step Sign-In (MFA) Lockout Recovery (`Sprint 74.3`)

Use this procedure **only** when a firm's sole active Partner has lost both their authenticator device **and** all single-use recovery codes. (If another Partner in the firm still has access, ask that Partner to open **Users → Reset 2-step** in the CaDesk web app instead.)

### 1.1 Mandatory Identity Verification Before Reset

Before running any database change:

1. **Ticket & Request Source:** Require a written support request from the Partner's registered email address.
2. **KYC Verification:** Verify at least **two** independent firm identifiers on record:
   - ICAI Firm Registration Number (FRN) / Member Registration Number (MRN)
   - Firm PAN or GSTIN
   - Last invoice number / subscription reference
3. **Out-of-Band Callback:** Confirm via telephone or video call with the registered firm contact number (not an arbitrary number supplied in the support email).
4. **Dual-Operator Sign-Off:** Record the ticket ID and approver initials before running the recovery command.

### 1.2 Execute MFA Reset via `ops reset-mfa` CLI (Recommended)

Run on the API container / server with `ConnectionStrings__Owner` configured:

```bash
docker compose -f docker-compose.prod.yml exec -T api \
  dotnet CaDesk.Api.dll ops reset-mfa --firm <firm-uuid> --email <partner-email>
```

What this command does atomically in PostgreSQL:
- Verifies the non-deleted user in the target firm.
- Deletes their `user_mfa` row.
- Appends an immutable entry to `audit_logs` (`actor_type = 'platform_admin'`, `entity = 'user_mfa'`, `action = 'revoke'`, `new_values.reason = 'mfa_reset_ops'`).

### 1.3 Direct SQL Fallback (`cadesk_owner` Role)

If running manually inside `psql` connected as `cadesk_owner`:

```sql
BEGIN;

SELECT id, firm_id, name, email, is_active
  FROM users
 WHERE firm_id = '<firm-uuid>'::uuid
   AND email   = '<partner-email>'::citext
   AND deleted_at IS NULL;

DELETE FROM user_mfa
 WHERE firm_id = '<firm-uuid>'::uuid
   AND user_id = '<user-uuid>'::uuid;

INSERT INTO audit_logs (id, firm_id, actor_id, actor_type, entity, entity_id, action, new_values, at)
VALUES (
  gen_random_uuid(),
  '<firm-uuid>'::uuid,
  NULL,
  'platform_admin',
  'user_mfa',
  '<user-uuid>',
  'revoke',
  jsonb_build_object('reason', 'mfa_reset_ops', 'ticket', '<TICKET-ID>', 'email', '<partner-email>'),
  now()
);

COMMIT;
```

### 1.4 Post-Recovery Steps for the Partner

1. Confirm to the Partner that two-step sign-in has been cleared.
2. Instruct them to sign in immediately at `/?auth=signin`. Because `Partner` roles require MFA (`MfaSetupGate`), CaDesk automatically redirects them to **My account → Set up two-step sign-in**.
3. Ensure they scan a new QR code and save the newly generated single-use recovery codes.

---

## 2. Changing a Firm Subscription Plan (`Sprint 73.1`)

```bash
docker compose -f docker-compose.prod.yml exec -T api \
  dotnet CaDesk.Api.dll ops set-plan --firm <firm-uuid> --tier <STARTER|GROWTH|ENTERPRISE>
```

(`DEMO`, `DEV`, and `INTERNAL` tiers are intentionally blocked from the CLI and require direct SQL via `deploy/ops/set-plan.sql`.)

---

## 3. Deploy & Rollback (`Sprint 75.5`)

Every commit to `main` builds, Trivy-scans, and pushes SHA-tagged images (`api`, `web`, `backup`) to GHCR via `.github/workflows/release.yml`, and deploys to **staging** first.

### 3.1 Deploy a Scanned Release

On the target host (`/opt/cadesk/cadesk`):

```bash
git pull --ff-only origin main
./deploy/deploy.sh <git-sha>
```

What `deploy.sh` does (target **< 10 minutes**):
1. Runs `deploy/precheck-prod.sh` to confirm `.env` and legal/help HTML have no unreplaced placeholders.
2. Pulls `cadesk-api:<sha>`, `cadesk-web:<sha>`, and `cadesk-backup:<sha>` from GHCR using `docker-compose.images.yml`.
3. Starts the containers and waits up to 90 seconds for `/health/ready` (`database`, `documentStorage`, `clamav`) to return `200`.
4. Records `CURRENT_TAG` and `PREVIOUS_TAG` in `.deploy-state`.

### 3.2 Instant Rollback

Because all migrations follow **expand → migrate → contract** (`README.md`), the prior release's code remains compatible with the latest database schema:

```bash
./deploy/deploy.sh --rollback
# or explicitly:
./deploy/deploy.sh <previous-git-sha>
```

If a rollback is triggered by a migration regression, verify `schema_migrations` as `cadesk_owner` before patching forward.

---

## 4. Backup & Restore Drill (`Sprint 73.4`)

Encrypted daily backups run at `02:00 UTC` via `deploy/backup/backup-db.sh` and produce two independently encrypted archives:
- `<db>_<ts>.dump.enc` + `.sha256` (encrypted with `BACKUP_ENCRYPTION_KEY`)
- `dpkeys_<ts>.tar.gz.enc` + `.sha256` (encrypted with `BACKUP_KEYS_ENCRYPTION_KEY`)

Both passphrases live **off the server** (password manager + sealed paper copy).

### 4.1 Restore Procedure (on a Spare / Staging Host)

1. Download the matching `db.dump.enc`, `dpkeys.tar.gz.enc`, and `.sha256` files from the off-site backup S3 bucket.
2. Start PostgreSQL (`db` service) and restore `/keys` **before** starting `api`:

```bash
export BACKUP_ENCRYPTION_KEY='<db-passphrase>'
export BACKUP_KEYS_ENCRYPTION_KEY='<keys-passphrase>'

# 1. Verify checksums and restore DataProtection /keys volume
docker compose -f docker-compose.prod.yml run --rm --no-deps \
  -v "$(pwd)/restore-artifacts:/restore:ro" \
  -v dpkeys:/keys \
  backup /scripts/restore-db.sh --keys /restore/dpkeys_<ts>.tar.gz.enc /keys

# 2. Verify checksums and restore PostgreSQL database
docker compose -f docker-compose.prod.yml exec -T \
  -e BACKUP_ENCRYPTION_KEY \
  -e PGPASSWORD="${OWNER_DB_PASSWORD}" \
  backup /scripts/restore-db.sh /restore/cadesk_<ts>.dump.enc cadesk
```

3. Start the full stack (`docker compose -f docker-compose.prod.yml up -d`) and verify:
   - `curl -fsS https://<site>/health/ready` returns `200 Healthy`.
   - A partner signs in **with two-step sign-in (TOTP)** (proves `/keys` restored).
   - Opening a client document succeeds (proves S3 document vault credentials & bucket access work).
   - **Settings → Payments** shows the Razorpay secret as set (proves `SecretStore` decryption works).
4. Record the total restore duration in `docs/PILOT.md`.

---

## 5. Secret Rotation (`Sprint 75.7`)

Rotate every secret used during pilot/testing before GA, and immediately if compromise is suspected.

### 5.1 `JWT_SIGNING_KEY`
1. Generate a new 64-byte key: `openssl rand -base64 48 | tr -d '\n'`.
2. Update `JWT_SIGNING_KEY` in `.env` and restart `api` (`docker compose -f docker-compose.prod.yml up -d api`).
3. Effect: all active 15-minute access tokens invalidate immediately; users refresh cleanly via `cadesk_rt` cookies or sign in again.

### 5.2 PostgreSQL Passwords (`POSTGRES_SUPERUSER_PASSWORD`, `APP_DB_PASSWORD`, `OWNER_DB_PASSWORD`)
1. Connect to `db` as superuser and alter roles first:
   ```sql
   ALTER ROLE postgres WITH PASSWORD '<new-super-pw>';
   ALTER ROLE cadesk_app WITH PASSWORD '<new-app-pw>';
   ALTER ROLE cadesk_owner WITH PASSWORD '<new-owner-pw>';
   ```
2. Update `.env` with the new passwords and recreate `api` and `backup`:
   `docker compose -f docker-compose.prod.yml up -d api backup`.

### 5.3 Backup Passphrases (`BACKUP_ENCRYPTION_KEY`, `BACKUP_KEYS_ENCRYPTION_KEY`)
1. Generate two **distinct** 32+ char passphrases (`BACKUP_KEYS_ENCRYPTION_KEY != BACKUP_ENCRYPTION_KEY`).
2. Store the **previous** passphrases in the password manager tagged with their valid date range (required to decrypt historical archives).
3. Update `.env`, recreate `backup`, and run an immediate manual backup test:
   `docker compose -f docker-compose.prod.yml exec -T backup /scripts/backup-db.sh`.

### 5.4 Data Protection Keys (`/keys`)
ASP.NET Core Data Protection keys decrypt MFA secrets (`user_mfa`) and firm secrets (`secrets` / `SecretStore`). **Never delete old key XML files from `/keys`**, or existing MFA secrets and firm API keys become permanently unreadable.
To rotate safely:
- Simply expire/add a new key ring entry (or move old key expiration dates past via ASP.NET Data Protection rotation), keeping all historical `<key id="...">` XML files in `/keys` so existing ciphertexts still decrypt while new writes use the new active key.

### 5.5 SMTP / SendGrid / SES, S3 & Sentry/GlitchTip Keys
1. Issue a replacement key at the provider dashboard (keep the old key active for 5 minutes during rollout).
2. Update `.env` (`SMTP_PASSWORD`, `SENDGRID_API_KEY`, `DOCUMENTS_S3_*`, `AWS_*`, `SENTRY_DSN`).
3. Recreate `api` / `backup` and verify `/health/ready`, then revoke the old provider key.

---

## 6. Server Lost (Full VM Disaster Recovery)

1. Provision a fresh Mumbai VM (`4 vCPU / 8 GB / 100 GB SSD`), install Docker + Compose plugin, harden SSH keys + firewall (`22/80/443` only).
2. Clone the repo (`git clone ...`), recreate `.env` from the password manager (with **existing** S3 document bucket settings and the **existing** `BACKUP_ENCRYPTION_KEY` / `BACKUP_KEYS_ENCRYPTION_KEY`).
3. Point DNS `A` record (`SITE_ADDRESS`) to the new VM IP so Caddy can obtain TLS certificates.
4. Start `db` alone first, wait for `initdb`, then run **Section 4.1 (Restore Procedure)** to restore `/keys` and the latest off-site database dump.
5. Start the remaining services (`./deploy/deploy.sh <active-sha>`), verify `/health/ready`, test MFA sign-in + a document download, and update external monitoring checks if the IP changed.

---

## 7. Suspected Cross-Firm Leak

If any user reports seeing data from another CA firm:

1. **Contain immediately (within minutes):** stop public traffic at the edge:
   ```bash
   docker compose -f docker-compose.prod.yml stop web
   ```
   (Do **not** destroy database volumes or logs — preserve forensic state.)
2. **Verify Two-Lock Tenant Isolation in PostgreSQL (`cadesk_owner`):**
   ```sql
   -- 1. Confirm app role is NOT superuser and NOT table owner
   SELECT rolname, rolsuper, rolbypassrls FROM pg_roles WHERE rolname IN ('cadesk_app', 'cadesk_owner');

   -- 2. Find any table with firm_id lacking RLS or policy
   SELECT c.relname
     FROM pg_class c
     JOIN pg_namespace n ON n.oid = c.relnamespace
     JOIN pg_attribute a ON a.attrelid = c.oid
    WHERE n.nspname = 'public'
      AND c.relkind = 'r'
      AND a.attname = 'firm_id'
      AND (NOT c.relrowsecurity OR NOT EXISTS (
            SELECT 1 FROM pg_policy p WHERE p.polrelid = c.oid
          ));
   ```
3. **Inspect logs & `audit_logs`:** search 180-day logs (Loki / `docker compose logs`) for the timestamp, `FirmId`, `UserId`, and request path; check `audit_logs` and `login_events` for the affected firms.
4. **Fix, test, notify:** add a failing regression test in `CaDesk.IntegrationTests` before shipping the fix; follow CERT-In (6-hour window) and DPDP notification obligations if tenant data crossed firm boundaries.

---

## 8. ClamAV Signatures Stuck / Scanner Down

Symptoms: `/health/ready` returns `503` with `checks.clamav.status = "Unhealthy"`, alert `CaDeskClamAvDown` fires, or uploaded documents stay in `pending` scan state.

1. **Check ClamAV container & daemon ping:**
   ```bash
   docker compose -f docker-compose.prod.yml ps clamav
   docker compose -f docker-compose.prod.yml logs --tail 100 clamav
   docker compose -f docker-compose.prod.yml exec -T clamav clamdscan --ping 3
   ```
2. **If `freshclam` database lock / corrupted `.cvd` signatures caused startup failure:**
   ```bash
   docker compose -f docker-compose.prod.yml stop clamav
   docker compose -f docker-compose.prod.yml run --rm --entrypoint sh clamav \
     -c "rm -f /var/lib/clamav/*.tmp /var/lib/clamav/freshclam.dat && freshclam"
   docker compose -f docker-compose.prod.yml up -d clamav
   ```
3. **Verify recovery:**
   - Wait 30–60s for `clamd` signature load, then confirm `curl -fsS https://<site>/health/ready` returns `200 Healthy` with `clamav: Healthy`.
   - `DocumentJob` automatically scans any queued documents within 10 minutes (check API logs for `Documents for firm ... scanned`).

---

## 9. Staging Server (`Sprint 75.6`)

Staging mirrors production on a smaller Mumbai VM (`2 vCPU / 4 GB`) using the exact same `docker-compose.prod.yml` + `docker-compose.images.yml` stack:
- **Isolation:** separate domain (`staging.cadesk.in`), separate PostgreSQL passwords, separate `JWT_SIGNING_KEY`, separate S3 buckets, and test-mode email/Razorpay credentials (never reuse production secrets or real client data).
- **Automated deploy:** every push to `main` builds, Trivy-scans, and deploys to staging when `STAGING_HOST` and `STAGING_SSH_KEY` are set in GitHub Actions.
- **Verification gate:** run `E2E_BASE_URL=https://staging.cadesk.in npm run e2e` against staging before promoting the same `<sha>` to production with `./deploy/deploy.sh <sha>`.
