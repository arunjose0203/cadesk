-- 0080_public_flow_firm_lookups (Sprint 76.1): closes H1 properly.
-- Unauthenticated flows (SA 505 public confirmation, Portal OTP, WhatsApp delivery webhook) run
-- BEFORE authentication, so PostgreSQL RLS has app.firm_id = ''. Narrow SECURITY DEFINER helpers
-- owned by cadesk_owner resolve the target firm from the token / registered portal contact / phone-number id
-- so services can initialize ITenantSetter cleanly and execute all reads/writes under full RLS.

create or replace function public_confirmation_firm(p_token text)
returns table (request_id uuid, firm_id uuid)
language sql stable security definer set search_path = public, pg_temp as $$
  select r.id, r.firm_id
  from audit_external_confirmations r
  join firms f on f.id = r.firm_id
  where r.secure_access_token = p_token
    and f.status not in ('suspended', 'closed')
  limit 1
$$;

create or replace function public_portal_otp_target(p_channel text, p_destination text, p_wa_phone text)
returns table (portal_user_id uuid, firm_id uuid, client_id uuid, email text, phone text, name text)
language sql stable security definer set search_path = public, pg_temp as $$
  select u.id, u.firm_id, u.client_id, u.email, u.phone, u.name
  from client_portal_users u
  join clients c on c.id = u.client_id and c.firm_id = u.firm_id
  join firms f on f.id = u.firm_id
  where u.is_active = true
    and c.deleted_at is null
    and c.is_active = true
    and f.status not in ('suspended', 'closed')
    and (
      (lower(coalesce(p_channel, 'email')) <> 'whatsapp'
        and lower(u.email) = lower(trim(coalesce(p_destination, ''))))
      or
      (lower(coalesce(p_channel, '')) = 'whatsapp'
        and coalesce(p_wa_phone, '') <> ''
        and coalesce(u.phone, '') <> ''
        and (
          regexp_replace(u.phone, '[^0-9]', '', 'g') = p_wa_phone
          or (length(p_wa_phone) = 12 and p_wa_phone like '91%' and regexp_replace(u.phone, '[^0-9]', '', 'g') = substr(p_wa_phone, 3))
          or (length(regexp_replace(u.phone, '[^0-9]', '', 'g')) = 12 and regexp_replace(u.phone, '[^0-9]', '', 'g') like '91%' and substr(regexp_replace(u.phone, '[^0-9]', '', 'g'), 3) = p_wa_phone)
        ))
    )
  order by u.created_at desc
  limit 1
$$;

create or replace function public_whatsapp_webhook_firm(p_phone_number_id text)
returns uuid
language sql stable security definer set search_path = public, pg_temp as $$
  select cv.firm_id
  from config_values cv
  join firms f on f.id = cv.firm_id
  where cv.key = 'whatsapp.phone_number_id'
    and cv.firm_id is not null
    and (cv.value #>> '{}') = p_phone_number_id
    and f.status not in ('suspended', 'closed')
  order by cv.updated_at desc
  limit 1
$$;

revoke all on function
  public_confirmation_firm(text),
  public_portal_otp_target(text, text, text),
  public_whatsapp_webhook_firm(text)
from public;

grant execute on function
  public_confirmation_firm(text),
  public_portal_otp_target(text, text, text),
  public_whatsapp_webhook_firm(text)
to cadesk_app;

-- Align notifications.related_type check constraint with SA 505 and invoice dispatches in CommunicationGatewayService.
alter table notifications drop constraint if exists notifications_related_type_check;
alter table notifications add constraint notifications_related_type_check
  check (related_type is null or related_type in ('deadline', 'task', 'sa505_request', 'invoice'));
