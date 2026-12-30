-- 0084_trial_window_14d:
-- Align new-firm trial duration in platform_create_firm with the 14-day SaaS trial window
-- enforced across SubscriptionAccess, SubscriptionService, PlanAccessService, and reminder jobs.

create or replace function platform_create_firm(
  p_firm_id uuid, p_firm_name text, p_country char(2), p_template text,
  p_user_id uuid, p_user_name text, p_email citext, p_password_hash text)
returns void
language plpgsql as $$
declare
  c        countries%rowtype;
  tpl      jsonb;
  r        jsonb;
  v_role   uuid;
  v_owner  uuid;
begin
  select * into c from countries where code = upper(p_country);
  if not found then raise exception 'Unknown country %', p_country using errcode = '22023'; end if;

  select payload into tpl from firm_setup_templates where code = p_template and country_code = c.code;
  if tpl is null then raise exception 'No setup template % for %', p_template, c.code using errcode = '22023'; end if;

  insert into firms (id, name, country_code, data_region, base_currency, time_zone, plan_code, status, trial_ends_at)
  values (p_firm_id, p_firm_name, c.code, c.data_region, c.currency, c.default_time_zone, 'STARTER', 'trial',
          now() + interval '14 days');

  for r in select * from jsonb_array_elements(tpl -> 'roles') loop
    v_role := gen_random_uuid();
    insert into roles (id, firm_id, name, is_system)
    values (v_role, p_firm_id, r ->> 'name', coalesce((r ->> 'system')::boolean, false));

    if r -> 'permissions' ? '*' then
      insert into role_permissions (role_id, permission_code, firm_id)
      select v_role, code, p_firm_id from permissions;
      v_owner := coalesce(v_owner, v_role);
    else
      insert into role_permissions (role_id, permission_code, firm_id)
      select v_role, p.code, p_firm_id
      from jsonb_array_elements_text(r -> 'permissions') as x(code)
      join permissions p on p.code = x.code;
    end if;
  end loop;

  if v_owner is null then raise exception 'Template % has no full-access role', p_template; end if;

  insert into users (id, firm_id, name, email, password_hash)
  values (p_user_id, p_firm_id, p_user_name, p_email, p_password_hash);
  insert into user_roles (user_id, role_id, firm_id) values (p_user_id, v_owner, p_firm_id);
end $$;
