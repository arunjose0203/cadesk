-- 0085_subscription_payment_any_firm:
-- Money already paid must be recorded even if the firm was suspended or closed meanwhile. Paying does not lift the
-- suspension: activate_firm_subscription_plan only moves a firm from trial to active.

create or replace function public_subscription_invoice_firm(p_link_id text)
returns table (invoice_id uuid, firm_id uuid)
language sql stable security definer set search_path = public, pg_temp as $$
  select i.id, i.firm_id
  from subscription_invoices i
  where i.razorpay_payment_link_id = p_link_id
  limit 1
$$;
