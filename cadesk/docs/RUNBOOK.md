# CaDesk Operator Runbook

> For CaDesk platform operators only. All commands in this runbook execute server-side using the PostgreSQL `cadesk_owner` database role and are never exposed over HTTP.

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
dotnet CaDesk.Api.dll ops reset-mfa --firm <firm-uuid> --email <partner-email>
```

Example:

```bash
dotnet CaDesk.Api.dll ops reset-mfa --firm 01950a20-1234-7000-8000-000000000001 --email partner@firm.in
```

What this command does atomically in PostgreSQL:
- Verifies the non-deleted user in the target firm.
- Deletes their `user_mfa` row.
- Appends an immutable entry to `audit_logs` (`actor_type = 'platform_admin'`, `entity = 'user_mfa'`, `action = 'revoke'`, `new_values.reason = 'mfa_reset_ops'`).

### 1.3 Direct SQL Fallback (`cadesk_owner` Role)

If running manually inside `psql` connected as `cadesk_owner`:

```sql
BEGIN;

-- 1. Confirm user identity and firm match first
SELECT id, firm_id, name, email, is_active
  FROM users
 WHERE firm_id = '<firm-uuid>'::uuid
   AND email   = '<partner-email>'::citext
   AND deleted_at IS NULL;

-- 2. Clear authenticator enrollment
DELETE FROM user_mfa
 WHERE firm_id = '<firm-uuid>'::uuid
   AND user_id = '<user-uuid>'::uuid;

-- 3. Record audit trail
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
dotnet CaDesk.Api.dll ops set-plan --firm <firm-uuid> --tier <STARTER|GROWTH|ENTERPRISE>
```
