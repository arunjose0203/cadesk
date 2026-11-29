#!/usr/bin/env bash
# ==============================================================================
# CaDesk Encrypted Backup Restore Tool (Database + DataProtection /keys)
# Usage:
#   Restore DB:   restore-db.sh <db.dump.enc> [target_db_name]
#   Restore Keys: restore-db.sh --keys <dpkeys.tar.gz.enc> [target_keys_dir]
# ==============================================================================

set -euo pipefail

if [[ $# -lt 1 ]]; then
    echo "Usage: $0 <path_to_encrypted_db.dump.enc> [target_db_name]"
    echo "   or: $0 --keys <path_to_encrypted_dpkeys.tar.gz.enc> [target_keys_dir]"
    exit 1
fi

verify_checksum_if_present() {
    local enc_file="$1"
    local sha_file="${enc_file%.enc}.sha256"
    if [[ ! -f "${sha_file}" && "${enc_file}" == *.tar.gz.enc ]]; then
        sha_file="${enc_file%.tar.gz.enc}.sha256"
    fi
    if [[ -f "${sha_file}" ]]; then
        echo "[1] Verifying SHA-256 checksum (${sha_file})..."
        sha256sum -c "${sha_file}"
    fi
}

if [[ "$1" == "--keys" ]]; then
    if [[ $# -lt 2 ]]; then
        echo "Usage: $0 --keys <path_to_encrypted_dpkeys.tar.gz.enc> [target_keys_dir]" >&2
        exit 1
    fi
    KEYS_ENC_FILE="$2"
    TARGET_KEYS_DIR="${3:-/keys}"
    KEYS_PASSPHRASE="${BACKUP_KEYS_ENCRYPTION_KEY:?BACKUP_KEYS_ENCRYPTION_KEY must be set to restore /keys}"
    KEYS_TAR="/tmp/dpkeys_restore_decrypted.tar.gz"

    if [[ ! -f "${KEYS_ENC_FILE}" ]]; then
        echo "ERROR: Keys archive '${KEYS_ENC_FILE}' not found!" >&2
        exit 1
    fi
    verify_checksum_if_present "${KEYS_ENC_FILE}"
    echo "[2] Decrypting /keys archive..."
    openssl enc -d -aes-256-cbc -pbkdf2 -iter 100000 -in "${KEYS_ENC_FILE}" -out "${KEYS_TAR}" -pass pass:"${KEYS_PASSPHRASE}"
    mkdir -p "${TARGET_KEYS_DIR}"
    gzip -dc "${KEYS_TAR}" | tar -C "${TARGET_KEYS_DIR}" -xf -
    shred -u "${KEYS_TAR}" 2>/dev/null || rm -f "${KEYS_TAR}"
    echo "Restored /keys into '${TARGET_KEYS_DIR}'."
    exit 0
fi

ENC_FILE="$1"
DB_NAME="${2:-cadesk_restored}"
DB_HOST="${DB_HOST:-db}"
DB_PORT="${DB_PORT:-5432}"
DB_USER="${DB_USER:-cadesk_owner}"
PGPASSWORD="${PGPASSWORD:-owner_dev_pw}"
export PGPASSWORD

BACKUP_PASSPHRASE="${BACKUP_ENCRYPTION_KEY:?BACKUP_ENCRYPTION_KEY must be set to restore database}"

if [[ ! -f "${ENC_FILE}" ]]; then
    echo "ERROR: Backup file '${ENC_FILE}' not found!" >&2
    exit 1
fi

verify_checksum_if_present "${ENC_FILE}"

DEC_FILE="/tmp/cadesk_restore_decrypted.dump"
echo "[2/4] Decrypting DB archive using OpenSSL..."
openssl enc -d -aes-256-cbc -pbkdf2 -iter 100000 -in "${ENC_FILE}" -out "${DEC_FILE}" -pass pass:"${BACKUP_PASSPHRASE}"

echo "[3/4] Ensuring database '${DB_NAME}' exists..."
psql -h "${DB_HOST}" -p "${DB_PORT}" -U "${DB_USER}" -d postgres -c \
    "SELECT 1 FROM pg_database WHERE datname = '${DB_NAME}';" | grep -q 1 || \
psql -h "${DB_HOST}" -p "${DB_PORT}" -U "${DB_USER}" -d postgres -c \
    "CREATE DATABASE \"${DB_NAME}\" OWNER \"${DB_USER}\";"

echo "[4/4] Restoring database schema and data..."
pg_restore -h "${DB_HOST}" -p "${DB_PORT}" -U "${DB_USER}" -d "${DB_NAME}" \
    --clean --if-exists --no-owner --no-privileges --verbose "${DEC_FILE}"

shred -u "${DEC_FILE}" 2>/dev/null || rm -f "${DEC_FILE}"
echo "Restore completed successfully into '${DB_NAME}'."
