-- 0087_query_performance_indexes (Sprint 80.3):
-- 1. Speed up substring search in ClientService.ListAsync & TaskService.ListAsync when pg_trgm is permitted.
-- 2. Add composite B-tree indexes for Today / Deadlines / Tasks / k6 workload hot queries.
-- Safe expand-only migration (100% backwards-compatible with prior releases).

do $$
begin
  create extension if not exists pg_trgm;
exception
  when insufficient_privilege or undefined_file or feature_not_supported then
    null;
end $$;

do $$
begin
  if exists (select 1 from pg_extension where extname = 'pg_trgm') then
    execute 'create index if not exists ix_clients_name_trgm on clients using gin (lower(name) gin_trgm_ops) where deleted_at is null';
    execute 'create index if not exists ix_clients_code_trgm on clients using gin (lower(code) gin_trgm_ops) where deleted_at is null';
    execute 'create index if not exists ix_clients_legal_name_trgm on clients using gin (lower(legal_name) gin_trgm_ops) where deleted_at is null and legal_name is not null';
    execute 'create index if not exists ix_tasks_title_trgm on tasks using gin (lower(title) gin_trgm_ops)';
  end if;
end $$;

create index if not exists ix_deadlines_firm_client_status_due
  on deadlines (firm_id, client_id, status, due_date);

create index if not exists ix_deadlines_firm_filed_on
  on deadlines (firm_id, filed_on)
  where status = 'filed';

create index if not exists ix_tasks_firm_status_due
  on tasks (firm_id, status, due_date);

create index if not exists ix_tasks_firm_assignee_status_due
  on tasks (firm_id, assigned_user_id, status, due_date);
