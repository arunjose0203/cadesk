-- 0077_firm_offboarding (Sprint 77.3): a partner can close the firm's account; after the DPA window
-- (Offboarding:DeletionDays, default 90 as in dpa.html) FirmDeletionJob erases every row the firm owns
-- and its stored documents, then keeps a small deletion record as proof.

alter table firms add column if not exists closed_at        timestamptz;
alter table firms add column if not exists deletion_due_at  timestamptz;
alter table firms add column if not exists closure_reason   text;

-- Proof of deletion, kept after the firm's own rows are gone. Operator-only: no grants to cadesk_app,
-- and deliberately no firm_id column (the firm no longer exists; nothing here is tenant data).
create table if not exists firm_deletions (
  id                 uuid primary key default gen_random_uuid(),
  deleted_firm_id    uuid not null,
  firm_name          text not null,
  closed_at          timestamptz,
  deletion_due_at    timestamptz,
  deleted_at         timestamptz not null default now(),
  rows_deleted       jsonb not null default '{}'::jsonb,
  documents_deleted  integer not null default 0,
  confirmation_sent_to text[] not null default '{}'
);
revoke all on firm_deletions from public;

-- Deletes every row of one firm from every table that has a firm_id column, then the firm itself.
-- Foreign keys between firm tables decide the order, so it simply retries tables that are still referenced
-- until a pass deletes nothing more. Returns {table: rows deleted}. Runs as the owner role only.
create or replace function purge_firm_data(p_firm uuid) returns jsonb
language plpgsql as $$
declare
  tbl         text;
  n           bigint;
  deleted     jsonb := '{}'::jsonb;
  pending     text[];
  next_round  text[];
  pass        int := 0;
  last_error  text;
begin
  if p_firm is null then
    raise exception 'purge_firm_data: firm id is required';
  end if;
  if not exists (select 1 from firms where id = p_firm and status = 'closed') then
    raise exception 'purge_firm_data: firm % is not closed', p_firm;
  end if;

  select array_agg(c.relname order by c.relname) into pending
  from pg_class c
  join pg_namespace ns on ns.oid = c.relnamespace
  where ns.nspname = 'public'
    and c.relkind in ('r', 'p')
    and not c.relispartition
    and exists (select 1 from pg_attribute a
                where a.attrelid = c.oid and a.attname = 'firm_id' and not a.attisdropped);

  while coalesce(array_length(pending, 1), 0) > 0 loop
    pass := pass + 1;
    if pass > 50 then
      raise exception 'purge_firm_data: could not delete from % (last error: %)', pending, last_error;
    end if;
    next_round := '{}';
    foreach tbl in array pending loop
      begin
        execute format('delete from %I where firm_id = $1', tbl) using p_firm;
        get diagnostics n = row_count;
        deleted := deleted || jsonb_build_object(tbl, coalesce((deleted ->> tbl)::bigint, 0) + n);
      exception when foreign_key_violation then
        -- still referenced by another firm table; try again after that one is emptied
        last_error := sqlerrm;
        next_round := next_round || tbl;
      end;
    end loop;
    if next_round = pending then
      raise exception 'purge_firm_data: no progress deleting % (last error: %)', pending, last_error;
    end if;
    pending := next_round;
  end loop;

  delete from firms where id = p_firm;
  get diagnostics n = row_count;
  deleted := deleted || jsonb_build_object('firms', n);

  -- drop zero counts so the deletion record stays readable
  select coalesce(jsonb_object_agg(key, value), '{}'::jsonb) into deleted
  from jsonb_each(deleted) where value::text <> '0';
  return deleted;
end
$$;

revoke all on function purge_firm_data(uuid) from public;
