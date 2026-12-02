-- 0078_data_principal_requests (Sprint 77.2): DPDP Act 2023 rights requests. A client (through the portal) or
-- a firm user on someone's behalf records a request to see, correct or erase personal data, or a grievance.
-- The firm is the data fiduciary for its clients, so the firm works its own queue; every step is audited.
create table if not exists data_principal_requests (
  id                 uuid primary key,
  firm_id            uuid not null references firms(id) on delete cascade,
  client_id          uuid references clients(id) on delete set null,
  portal_user_id     uuid references client_portal_users(id) on delete set null,
  kind               text not null check (kind in ('access', 'correction', 'erasure', 'grievance', 'nomination')),
  status             text not null default 'open' check (status in ('open', 'in_progress', 'completed', 'rejected')),
  source             text not null check (source in ('portal', 'staff')),
  requester_name     text not null check (length(requester_name) between 1 and 200),
  requester_email    text check (requester_email is null or length(requester_email) <= 320),
  requester_phone    text check (requester_phone is null or length(requester_phone) <= 30),
  details            text not null check (length(details) between 1 and 4000),
  resolution         text check (resolution is null or length(resolution) <= 4000),
  due_at             timestamptz not null,
  completed_at       timestamptz,
  handled_by         uuid references users(id) on delete set null,
  created_at         timestamptz not null default now(),
  updated_at         timestamptz
);

alter table data_principal_requests enable row level security;
create policy data_principal_requests_firm_isolation on data_principal_requests
  using (firm_id = app_current_firm()) with check (firm_id = app_current_firm());
grant select, insert, update on data_principal_requests to cadesk_app;

create index if not exists ix_data_principal_requests_queue on data_principal_requests (firm_id, status, due_at);
