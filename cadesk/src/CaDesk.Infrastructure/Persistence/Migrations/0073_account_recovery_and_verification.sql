-- 0073_account_recovery_and_verification: Sprint 74.1 (password reset tokens) + 74.2 (email verification).
-- Tokens store only SHA-256 hashes (single-use, time-limited).
-- SECURITY DEFINER lookup helpers allow unauthenticated reset/verification under PostgreSQL Two-Lock RLS.

alter table users add column if not exists email_verified_at timestamptz;

-- Existing accounts created prior to Sprint 74 remain verified so live firms are not locked out.
update users
   set email_verified_at = coalesce(last_login_at, created_at, now())
 where email_verified_at is null;

create table password_reset_tokens (
  id          uuid primary key,
  firm_id     uuid not null references firms(id) on delete cascade,
  user_id     uuid not null,
  token_hash  text not null,
  expires_at  timestamptz not null,
  used_at     timestamptz,
  created_at  timestamptz not null default now(),
  constraint ux_password_reset_tokens_hash unique (token_hash),
  foreign key (user_id, firm_id) references users(id, firm_id) on delete cascade
);
create index ix_password_reset_tokens_user on password_reset_tokens (user_id, created_at desc);

create table email_verification_tokens (
  id          uuid primary key,
  firm_id     uuid not null references firms(id) on delete cascade,
  user_id     uuid not null,
  token_hash  text not null,
  expires_at  timestamptz not null,
  used_at     timestamptz,
  created_at  timestamptz not null default now(),
  constraint ux_email_verification_tokens_hash unique (token_hash),
  foreign key (user_id, firm_id) references users(id, firm_id) on delete cascade
);
create index ix_email_verification_tokens_user on email_verification_tokens (user_id, created_at desc);

alter table password_reset_tokens enable row level security;
create policy tenant_isolation on password_reset_tokens
  using (firm_id = app_current_firm()) with check (firm_id = app_current_firm());

alter table email_verification_tokens enable row level security;
create policy tenant_isolation on email_verification_tokens
  using (firm_id = app_current_firm()) with check (firm_id = app_current_firm());

grant select, insert, update, delete on password_reset_tokens, email_verification_tokens to cadesk_app;

create or replace function auth_find_password_reset_token(p_hash text)
returns table (id uuid, firm_id uuid, user_id uuid, email citext, expires_at timestamptz, used_at timestamptz)
language sql stable security definer set search_path = public, pg_temp as $$
  select t.id, t.firm_id, t.user_id, u.email, t.expires_at, t.used_at
  from password_reset_tokens t
  join users u on u.id = t.user_id and u.firm_id = t.firm_id
  where t.token_hash = p_hash
    and u.deleted_at is null
$$;

create or replace function auth_find_email_verification_token(p_hash text)
returns table (id uuid, firm_id uuid, user_id uuid, email citext, expires_at timestamptz, used_at timestamptz)
language sql stable security definer set search_path = public, pg_temp as $$
  select t.id, t.firm_id, t.user_id, u.email, t.expires_at, t.used_at
  from email_verification_tokens t
  join users u on u.id = t.user_id and u.firm_id = t.firm_id
  where t.token_hash = p_hash
    and u.deleted_at is null
$$;

revoke all on function auth_find_password_reset_token(text), auth_find_email_verification_token(text) from public;
grant execute on function auth_find_password_reset_token(text), auth_find_email_verification_token(text) to cadesk_app;
