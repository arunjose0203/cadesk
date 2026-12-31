#!/usr/bin/env bash
# Sprint 80.1–80.2: Verify pgBackRest S3 PITR archiving & inspect restorable recovery window.
# Run on a host running: docker compose -f docker-compose.prod.yml -f docker-compose.pitr.yml
set -euo pipefail

COMPOSE_ARGS=(-f docker-compose.prod.yml -f docker-compose.pitr.yml)

echo "[1/4] Verifying pgBackRest S3 stanza and WAL archive push..."
docker compose "${COMPOSE_ARGS[@]}" exec -T -u postgres db pgbackrest --stanza=cadesk check

echo "[2/4] Triggering live WAL switch to confirm continuous archiving latency..."
docker compose "${COMPOSE_ARGS[@]}" exec -T -u postgres db psql -U postgres -d cadesk -c "SELECT pg_switch_wal();"
sleep 3

echo "[3/4] Inspecting available base backups and PITR time bounds..."
docker compose "${COMPOSE_ARGS[@]}" exec -T -u postgres db pgbackrest --stanza=cadesk info

echo "[4/4] Non-destructive verification passed."
echo "To execute an actual PITR drill on a staging/spare VM, follow docs/RUNBOOK.md Section 4.2."
