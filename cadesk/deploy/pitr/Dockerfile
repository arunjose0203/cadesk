# Sprint 80.1: PostgreSQL 17 + pgBackRest for continuous WAL archiving and point-in-time recovery.
# Same Alpine (musl) base as the default db image, so an existing data directory keeps working.
FROM postgres:17-alpine
RUN apk add --no-cache pgbackrest && \
    mkdir -p /var/log/pgbackrest /var/spool/pgbackrest /tmp/pgbackrest && \
    chown -R postgres:postgres /var/log/pgbackrest /var/spool/pgbackrest /tmp/pgbackrest && \
    pgbackrest version
