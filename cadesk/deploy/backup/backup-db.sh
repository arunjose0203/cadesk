#!/usr/bin/env bash
# ==============================================================================
# CaDesk Automated Encrypted Backup Engine (Sprint 73.4 / Close B3)
# - Dumps PostgreSQL (-Fc) + archives DataProtection /keys (MFA & SecretStore)
# - Encrypts DB dump with BACKUP_ENCRYPTION_KEY and /keys with a SECOND passphrase
#   (BACKUP_KEYS_ENCRYPTION_KEY) using OpenSSL AES-256-CBC (PBKDF2 100k iter)
# - Computes SHA-256 checksums, applies GFS rotation, syncs off-site to S3/GCS
# - Any failure triggers HEALTHCHECK_BACKUP_URL/fail before exiting non-zero
# ==============================================================================

set -euo pipefail

DB_HOST="${DB_HOST:-db}"
DB_PORT="${DB_PORT:-5432}"
DB_NAME="${DB_NAME:-cadesk}"
DB_USER="${DB_USER:-cadesk_owner}"
PGPASSWORD="${PGPASSWORD:-owner_dev_pw}"
export PGPASSWORD

BACKUP_DIR="${BACKUP_DIR:-/backups}"
KEYS_DIR="${BACKUP_KEYS_DIR:-/keys}"
TIMESTAMP=$(date -u +"%Y%m%d_%H%M%SZ")
DAY_OF_WEEK=$(date -u +"%u")
DAY_OF_MONTH=$(date -u +"%d")

DB_PASSPHRASE="${BACKUP_ENCRYPTION_KEY:?BACKUP_ENCRYPTION_KEY must be set}"
KEYS_PASSPHRASE="${BACKUP_KEYS_ENCRYPTION_KEY:?BACKUP_KEYS_ENCRYPTION_KEY (second passphrase) must be set}"
S3_BUCKET="${BACKUP_S3_BUCKET:-}"
S3_ENDPOINT="${BACKUP_S3_ENDPOINT:-}"
GCS_BUCKET="${BACKUP_GCS_BUCKET:-}"
HEALTHCHECK_URL="${HEALTHCHECK_BACKUP_URL:-}"

RAW_DUMP="/tmp/${DB_NAME}_${TIMESTAMP}.dump"
KEYS_TAR="/tmp/dpkeys_${TIMESTAMP}.tar.gz"
FAIL_PINGED=0

cleanup() {
    shred -u "${RAW_DUMP}" "${KEYS_TAR}" 2>/dev/null || rm -f "${RAW_DUMP}" "${KEYS_TAR}"
}

notify_fail() {
    local code=$?
    cleanup
    if [[ "${FAIL_PINGED}" -eq 0 && -n "${HEALTHCHECK_URL}" ]]; then
        FAIL_PINGED=1
        curl -fsS --retry 3 "${HEALTHCHECK_URL%/}/fail" >/dev/null 2>&1 || true
    fi
    exit "${code}"
}
trap notify_fail ERR

if [[ "${DB_PASSPHRASE}" == "${KEYS_PASSPHRASE}" ]]; then
    echo "ERROR: BACKUP_KEYS_ENCRYPTION_KEY must be a distinct second passphrase from BACKUP_ENCRYPTION_KEY." >&2
    false
fi

mkdir -p "${BACKUP_DIR}/daily" "${BACKUP_DIR}/weekly" "${BACKUP_DIR}/monthly"

encrypt_and_checksum() {
    local src="$1"
    local enc_dest="$2"
    local sha_dest="$3"
    local passphrase="$4"

    openssl enc -aes-256-cbc -salt -pbkdf2 -iter 100000 -in "${src}" -out "${enc_dest}" -pass pass:"${passphrase}"
    shred -u "${src}" 2>/dev/null || rm -f "${src}"
    sha256sum "${enc_dest}" > "${sha_dest}"
    echo "      Created: ${enc_dest} ($(du -h "${enc_dest}" | cut -f1))"
}

gfs_rotate() {
    local enc_file="$1"
    local sha_file="$2"
    if [[ "${DAY_OF_WEEK}" -eq 7 ]]; then
        cp "${enc_file}" "${BACKUP_DIR}/weekly/"
        cp "${sha_file}" "${BACKUP_DIR}/weekly/"
    fi
    if [[ "${DAY_OF_MONTH}" -eq "01" ]]; then
        cp "${enc_file}" "${BACKUP_DIR}/monthly/"
        cp "${sha_file}" "${BACKUP_DIR}/monthly/"
    fi
}

upload_offsite() {
    local file_path="$1"
    if [[ -n "${S3_BUCKET}" ]]; then
        if [[ -n "${S3_ENDPOINT}" ]]; then
            aws --endpoint-url "${S3_ENDPOINT}" s3 cp "${file_path}" "s3://${S3_BUCKET}/backups/daily/"
        else
            aws s3 cp "${file_path}" "s3://${S3_BUCKET}/backups/daily/"
        fi
    fi
    if [[ -n "${GCS_BUCKET}" ]]; then
        if command -v gcloud >/dev/null 2>&1; then
            gcloud storage cp "${file_path}" "gs://${GCS_BUCKET}/backups/daily/"
        else
            gsutil cp "${file_path}" "gs://${GCS_BUCKET}/backups/daily/"
        fi
    fi
}

echo "=========================================================="
echo " Starting CaDesk Encrypted Backup (DB + dpkeys): ${TIMESTAMP}"
echo "=========================================================="

echo "[1/5] Dumping PostgreSQL database ${DB_NAME}..."
pg_dump -h "${DB_HOST}" -p "${DB_PORT}" -U "${DB_USER}" -d "${DB_NAME}" \
    --format=custom --no-owner --no-privileges --file="${RAW_DUMP}"

DB_ENC_FILE="${BACKUP_DIR}/daily/${DB_NAME}_${TIMESTAMP}.dump.enc"
DB_SHA_FILE="${BACKUP_DIR}/daily/${DB_NAME}_${TIMESTAMP}.sha256"
echo "[2/5] Encrypting DB dump & /keys (two independent passphrases)..."
encrypt_and_checksum "${RAW_DUMP}" "${DB_ENC_FILE}" "${DB_SHA_FILE}" "${DB_PASSPHRASE}"
gfs_rotate "${DB_ENC_FILE}" "${DB_SHA_FILE}"

if [[ ! -d "${KEYS_DIR}" ]]; then
    echo "ERROR: Data Protection keys directory '${KEYS_DIR}' not mounted!" >&2
    false
fi

tar -C "${KEYS_DIR}" -cf - . | gzip -c > "${KEYS_TAR}"
KEYS_ENC_FILE="${BACKUP_DIR}/daily/dpkeys_${TIMESTAMP}.tar.gz.enc"
KEYS_SHA_FILE="${BACKUP_DIR}/daily/dpkeys_${TIMESTAMP}.sha256"
encrypt_and_checksum "${KEYS_TAR}" "${KEYS_ENC_FILE}" "${KEYS_SHA_FILE}" "${KEYS_PASSPHRASE}"
gfs_rotate "${KEYS_ENC_FILE}" "${KEYS_SHA_FILE}"

echo "[3/5] Uploading DB and /keys archives off-site..."
upload_offsite "${DB_ENC_FILE}"
upload_offsite "${DB_SHA_FILE}"
upload_offsite "${KEYS_ENC_FILE}"
upload_offsite "${KEYS_SHA_FILE}"

echo "[4/5] Applying GFS retention policy..."
find "${BACKUP_DIR}/daily" -type f -mtime +7 -delete
find "${BACKUP_DIR}/weekly" -type f -mtime +28 -delete
find "${BACKUP_DIR}/monthly" -type f -mtime +365 -delete

echo "[5/5] Sending backup completion heartbeat..."
if [[ -n "${HEALTHCHECK_URL}" ]]; then
    curl -fsS --retry 3 "${HEALTHCHECK_URL%/}" >/dev/null
fi

trap - ERR
cleanup
echo "=========================================================="
echo " CaDesk Encrypted Backup (DB + /keys) COMPLETED"
echo "=========================================================="
