-- =============================================================================
-- Operator Plan Assignment (run ONLY as the PostgreSQL owner role: cadesk_owner)
-- Supports STARTER, GROWTH, ENTERPRISE as well as DEMO, DEV, INTERNAL.
-- Example:
--   psql "$OWNER_CS" -v firm_id="'0193...-....'" -v tier="'GROWTH'" -f deploy/ops/set-plan.sql
-- =============================================================================

\set ON_ERROR_STOP on

begin;

update firms
   set plan_code  = upper(:tier),
       status     = 'active',
       updated_at = now()
 where id = :firm_id::uuid;

update firm_subscriptions
   set plan_tier            = case when upper(:tier) in ('DEMO', 'DEV', 'INTERNAL') then 'ENTERPRISE' else upper(:tier) end,
       status               = 'Active',
       current_period_start = now(),
       current_period_end   = now() + interval '1 year',
       updated_at           = now()
 where firm_id = :firm_id::uuid;

commit;
