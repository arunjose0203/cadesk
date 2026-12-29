-- 0083_sprint78_billing_and_ops:
-- Sprint 78.1: CaDesk self-serve Razorpay checkout & platform webhook lookup
-- Sprint 78.2: GST invoice supplier/recipient state tracking & globally sequential FY numbering
-- Sprint 78.3: Trial expiry reminder timestamps (7d / 3d / 1d)
-- Sprint 78.4: Platform operator console accounts (never accessible via cadesk_app)

alter table subscription_invoices add column if not exists razorpay_payment_link_id text;
alter table subscription_invoices add column if not exists razorpay_payment_link_url text;
alter table subscription_invoices add column if not exists razorpay_payment_id text;
alter table subscription_invoices add column if not exists supplier_gstin text;
alter table subscription_invoices add column if not exists supplier_state_code varchar(4);
alter table subscription_invoices add column if not exists recipient_state_code varchar(4);
alter table subscription_invoices add column if not exists is_inter_state boolean not null default false;
alter table subscription_invoices add column if not exists paid_at timestamptz;
alter table subscription_invoices add column if not exists updated_at timestamptz;

create unique index if not exists ux_sub_invoices_rzp_payment_id
  on subscription_invoices (razorpay_payment_id)
  where razorpay_payment_id is not null;

create index if not exists ix_sub_invoices_rzp_link
  on subscription_invoices (razorpay_payment_link_id)
  where razorpay_payment_link_id is not null;

alter table firm_subscriptions add column if not exists trial_reminder_7d_sent_at timestamptz;
alter table firm_subscriptions add column if not exists trial_reminder_3d_sent_at timestamptz;
alter table firm_subscriptions add column if not exists trial_reminder_1d_sent_at timestamptz;

-- Platform-wide financial-year invoice sequence so CD/{FY}/{SEQ:4} never collides across firms.
create table if not exists subscription_invoice_sequences (
  fy         text primary key,
  next_value bigint not null default 1
);

create or replace function next_subscription_invoice_number(p_fy text)
returns text
language plpgsql volatile security definer set search_path = public, pg_temp as $$
declare
  v_seq bigint;
begin
  insert into subscription_invoice_sequences (fy, next_value)
  values (p_fy, 2)
  on conflict (fy) do update set next_value = subscription_invoice_sequences.next_value + 1
  returning next_value - 1 into v_seq;

  return 'CD/' || p_fy || '/' || lpad(v_seq::text, 4, '0');
end
$$;

-- Narrow SECURITY DEFINER lookup for CaDesk's platform Razorpay webhook before setting ITenantSetter.
create or replace function public_subscription_invoice_firm(p_link_id text)
returns table (invoice_id uuid, firm_id uuid)
language sql stable security definer set search_path = public, pg_temp as $$
  select i.id, i.firm_id
  from subscription_invoices i
  join firms f on f.id = i.firm_id
  where i.razorpay_payment_link_id = p_link_id
    and f.status not in ('suspended', 'closed')
  limit 1
$$;

-- Syncs firms.plan_code only for the active firm and only to commercial tiers (STARTER, GROWTH, ENTERPRISE).
create or replace function activate_firm_subscription_plan(p_plan_tier text)
returns void
language plpgsql volatile security definer set search_path = public, pg_temp as $$
declare
  v_tier text := upper(trim(coalesce(p_plan_tier, '')));
  v_firm uuid := app_current_firm();
begin
  if v_firm is null then
    raise exception 'Tenant firm is not set.';
  end if;
  if v_tier not in ('STARTER', 'GROWTH', 'ENTERPRISE') then
    raise exception 'Invalid commercial subscription tier: %', p_plan_tier;
  end if;

  update firms
     set plan_code  = case when upper(plan_code) in ('DEMO', 'DEV', 'INTERNAL') then plan_code else v_tier end,
         status     = case when status = 'trial' then 'active' else status end,
         updated_at = now()
   where id = v_firm;
end
$$;

revoke all on function
  next_subscription_invoice_number(text),
  public_subscription_invoice_firm(text),
  activate_firm_subscription_plan(text)
from public;

grant execute on function
  next_subscription_invoice_number(text),
  public_subscription_invoice_firm(text),
  activate_firm_subscription_plan(text)
to cadesk_app;

-- Platform operators (Sprint 78.4): no firm_id; never granted to cadesk_app (PlatformDb owner-only).
create table if not exists platform_operators (
  id                     uuid primary key,
  email                  citext not null,
  name                   text not null,
  password_hash          text not null,
  is_active              boolean not null default true,
  mfa_enabled            boolean not null default false,
  totp_secret            bytea,
  last_used_step         bigint not null default 0,
  recovery_hashes        text[],
  failed_attempts        int not null default 0,
  lockout_until          timestamptz,
  last_login_at          timestamptz,
  created_at             timestamptz not null default now(),
  updated_at             timestamptz,
  constraint ux_platform_operators_email unique (email)
);
