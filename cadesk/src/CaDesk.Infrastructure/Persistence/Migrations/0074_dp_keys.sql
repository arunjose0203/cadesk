-- 0074_dp_keys: platform-level ASP.NET Core Data Protection key ring for stateless PaaS
-- (Render, Cloud Run, Koyeb) and multi-replica Kubernetes deployments.
-- Owned by cadesk_owner and intentionally NOT granted to cadesk_app.
create table if not exists dp_keys (
  id            uuid primary key,
  friendly_name text not null unique,
  xml           text not null,
  created_at    timestamptz not null default now()
);
