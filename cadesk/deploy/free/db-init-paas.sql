-- ==============================================================================
-- Managed Free PostgreSQL Bootstrap (Neon / Supabase)
-- Run ONCE in your Neon SQL Editor or Supabase SQL Editor before deploying.
-- Replace the two passwords below before executing!
-- ==============================================================================

create extension if not exists citext;

do $$
begin
  if not exists (select 1 from pg_roles where rolname = 'cadesk_owner') then
    create role cadesk_owner login password 'CHANGE_ME_OWNER_STRONG_PW_32_CHARS' nosuperuser nocreatedb nocreaterole;
  end if;
  if not exists (select 1 from pg_roles where rolname = 'cadesk_app') then
    create role cadesk_app login password 'CHANGE_ME_APP_STRONG_PW_32_CHARS' nosuperuser nocreatedb nocreaterole nobypassrls;
  end if;
end $$;

-- Allow cadesk_owner to run migrations (create tables/functions) while cadesk_app remains restricted by RLS.
grant create, usage on schema public to cadesk_owner;
grant usage on schema public to cadesk_app;
