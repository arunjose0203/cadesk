-- 0076_rls_policies_use_app_current_firm (Sprint 76.5): one tenant rule for every firm table.
-- Sixteen tables from Sprints 38-44 (transfer pricing, cost audit, secretarial audit, anti-profiteering, ...)
-- were created with `firm_id = current_setting('app.firm_id', true)::uuid`. That never leaks across firms, but an
-- empty setting makes the cast fail ("invalid input syntax for type uuid") instead of returning no rows, and it
-- bypasses the shared app_current_firm() helper. Replace those policies with the standard one; the RLS coverage
-- test (RlsCoverageTests) now fails if any table with firm_id lacks it.
do $$
declare
  r record;
begin
  for r in
    select c.relname as table_name, p.polname as policy_name
    from pg_policy p
    join pg_class c on c.oid = p.polrelid
    join pg_namespace n on n.oid = c.relnamespace
    where n.nspname = 'public'
      and pg_get_expr(p.polqual, p.polrelid) = '(firm_id = (current_setting(''app.firm_id''::text, true))::uuid)'
      and coalesce(pg_get_expr(p.polwithcheck, p.polrelid), pg_get_expr(p.polqual, p.polrelid))
          = pg_get_expr(p.polqual, p.polrelid)
  loop
    execute format('drop policy %I on %I', r.policy_name, r.table_name);
    execute format(
      'create policy %I on %I using (firm_id = app_current_firm()) with check (firm_id = app_current_firm())',
      r.policy_name, r.table_name);
  end loop;
end
$$;
