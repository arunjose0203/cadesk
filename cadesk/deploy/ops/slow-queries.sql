-- The 10 queries that take the most database time (Sprint 80.3). Run as the postgres superuser:
--   docker compose -f docker-compose.prod.yml exec -T db psql -U postgres -d cadesk < deploy/ops/slow-queries.sql
-- Start a fresh measurement (e.g. just before a k6 run) with:  select pg_stat_statements_reset();
select round(s.total_exec_time)::bigint                                             as total_ms,
       s.calls,
       round(s.mean_exec_time::numeric, 1)                                          as mean_ms,
       round(s.max_exec_time::numeric, 1)                                           as max_ms,
       s.rows,
       round((100.0 * s.shared_blks_hit
              / nullif(s.shared_blks_hit + s.shared_blks_read, 0))::numeric, 1)     as cache_hit_pct,
       left(regexp_replace(s.query, '\s+', ' ', 'g'), 200)                          as query
  from pg_stat_statements s
  join pg_database d on d.oid = s.dbid
 where d.datname = current_database()
 order by s.total_exec_time desc
 limit 10;
