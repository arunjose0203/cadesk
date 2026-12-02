# Point-in-time recovery (Sprint 80.1)

Continuous, encrypted WAL archiving with [pgBackRest](https://pgbackrest.org) to an S3 bucket, plus weekly full
and daily differential base backups. Together they let you restore the database to any second in the retention
window. **Targets: RPO ≤ 5 minutes** (WAL is pushed at least every 60 s), **RTO ≤ 4 hours**.

The nightly `pg_dump` in `deploy/backup` keeps running: it is a second, independent copy and also covers the
Data Protection keys. PITR covers the database only.

## 1. Bucket

- A **separate account or region** from the server (for example `ap-south-2` Hyderabad when the server is in Mumbai),
  versioning on, and an IAM user limited to that bucket (`s3:ListBucket`, `s3:GetObject`, `s3:PutObject`,
  `s3:DeleteObject`). pgBackRest deletes old backups itself, by the retention below.
- Put these in `.env` (values in the password manager, never in git):

  ```
  PITR_S3_BUCKET=cadesk-pitr-prod
  PITR_S3_REGION=ap-south-2
  PITR_S3_ENDPOINT=s3.ap-south-2.amazonaws.com
  PITR_S3_ACCESS_KEY=...
  PITR_S3_SECRET_KEY=...
  PITR_CIPHER_PASS=<64 random characters; losing it makes every PITR backup unreadable>
  PITR_RETENTION_FULL=4          # weekly fulls kept, so about 4 weeks of point-in-time history
  ```

## 2. Turn it on (once)

```bash
cd /opt/cadesk/cadesk
docker compose -f docker-compose.prod.yml -f docker-compose.pitr.yml up -d --build db
docker compose -f docker-compose.prod.yml -f docker-compose.pitr.yml exec -u postgres db pgbackrest stanza-create
docker compose -f docker-compose.prod.yml -f docker-compose.pitr.yml exec -u postgres db pgbackrest check
docker compose -f docker-compose.prod.yml -f docker-compose.pitr.yml exec -u postgres db pgbackrest backup --type=full
```

`check` must say the WAL segment was archived. From now on use both `-f` files for every `docker compose` command
on this server (put `COMPOSE_FILE=docker-compose.prod.yml:docker-compose.pitr.yml` in `.env` to make it the default).

## 3. Schedule base backups (host crontab)

```cron
# full on Sunday, differential every other night (Asia/Kolkata server time)
30 1 * * 0   cd /opt/cadesk/cadesk && docker compose exec -T -u postgres db pgbackrest backup --type=full >> /var/log/pitr.log 2>&1 && curl -fsS -m 10 "$PITR_HEALTHCHECK_URL" >/dev/null
30 1 * * 1-6 cd /opt/cadesk/cadesk && docker compose exec -T -u postgres db pgbackrest backup --type=diff >> /var/log/pitr.log 2>&1 && curl -fsS -m 10 "$PITR_HEALTHCHECK_URL" >/dev/null
```

Alert if the healthcheck ping is missed (same as the nightly dump). `pgbackrest info` shows the backups and the
WAL range you can restore to.

## 4. Restore to a point in time (on a fresh VM or the staging server)

1. Stop the API so nothing writes: `docker compose stop api web`.
2. Stop the database and move the old data directory aside (never delete it until the restore is verified):
   ```bash
   docker compose stop db
   docker run --rm -v cadesk_pgdata:/data alpine sh -c 'mv /data/pgdata /data/pgdata.before-restore'
   ```
3. Restore to the chosen time (IST shown; use the time *before* the mistake):
   ```bash
   docker compose run --rm -u postgres db pgbackrest restore \
     --type=time --target="2027-01-18 14:05:00+05:30" --target-action=promote
   ```
4. Start the database, then check the data and the timestamps of the latest rows; then start `api` and `web`.
5. After any restore: set `Offboarding__PurgeEnabled=false` until you have re-applied the erasures listed in
   `firm_deletions` (see RUNBOOK §11), then take a new full backup (`pgbackrest backup --type=full`).

Write the time each step took in `docs/PILOT.md` (restore drill log). Drill this every quarter (Sprint 80.2).
