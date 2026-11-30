#!/usr/bin/env bash
# ==============================================================================
# CaDesk Production / Staging Deploy & Rollback Script (Sprint 75.5)
# Usage:
#   ./deploy/deploy.sh <git-sha>
#   ./deploy/deploy.sh --rollback
# ==============================================================================
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
APP_ROOT="$(cd "${SCRIPT_DIR}/.." && pwd)"
STATE_FILE="${APP_ROOT}/.deploy-state"
HISTORY_FILE="${APP_ROOT}/.deploy-history"
COMPOSE_FILES=(-f "${APP_ROOT}/docker-compose.prod.yml" -f "${APP_ROOT}/docker-compose.images.yml")

SKIP_PRECHECK=false
ROLLBACK=false
TARGET_TAG=""

while [[ $# -gt 0 ]]; do
  case "$1" in
    --rollback) ROLLBACK=true; shift ;;
    --skip-precheck) SKIP_PRECHECK=true; shift ;;
    -h|--help)
      echo "Usage: $0 <image-sha-tag> [--skip-precheck]"
      echo "       $0 --rollback [--skip-precheck]"
      exit 0
      ;;
    *)
      if [[ -n "${TARGET_TAG}" ]]; then
        echo "ERROR: Unexpected argument '$1'." >&2
        exit 2
      fi
      TARGET_TAG="$1"
      shift
      ;;
  esac
done

CURRENT_TAG=""
PREVIOUS_TAG=""
if [[ -f "${STATE_FILE}" ]]; then
  # shellcheck disable=SC1090
  source "${STATE_FILE}"
fi

if [[ "${ROLLBACK}" == "true" ]]; then
  if [[ -z "${PREVIOUS_TAG}" ]]; then
    echo "ERROR: No previous release tag recorded in ${STATE_FILE}." >&2
    exit 1
  fi
  TARGET_TAG="${PREVIOUS_TAG}"
  echo "Rolling back from '${CURRENT_TAG:-unknown}' to '${TARGET_TAG}'..."
elif [[ -z "${TARGET_TAG}" ]]; then
  echo "ERROR: Specify a commit SHA tag or pass --rollback." >&2
  exit 2
fi

if [[ ! -f "${APP_ROOT}/.env" ]]; then
  echo "ERROR: ${APP_ROOT}/.env not found. Run ./deploy/precheck-prod.sh --init-env first." >&2
  exit 1
fi

if [[ "${SKIP_PRECHECK}" != "true" ]]; then
  "${SCRIPT_DIR}/precheck-prod.sh" --env "${APP_ROOT}/.env"
fi

export CADESK_IMAGE_TAG="${TARGET_TAG}"

echo "[1/4] Pulling GHCR images for tag '${CADESK_IMAGE_TAG}'..."
docker compose "${COMPOSE_FILES[@]}" pull api web backup

echo "[2/4] Starting updated containers..."
docker compose "${COMPOSE_FILES[@]}" up -d --remove-orphans

echo "[3/4] Waiting for /health/ready..."
READY_OK=false
for _ in $(seq 1 45); do
  if docker compose "${COMPOSE_FILES[@]}" exec -T api curl -fsS http://localhost:8080/health/ready >/dev/null 2>&1; then
    READY_OK=true
    break
  fi
  sleep 2
done

if [[ "${READY_OK}" != "true" ]]; then
  echo "ERROR: API readiness check did not pass within 90s for tag '${CADESK_IMAGE_TAG}'." >&2
  docker compose "${COMPOSE_FILES[@]}" logs --tail 50 api >&2 || true
  if [[ -n "${CURRENT_TAG}" && "${ROLLBACK}" != "true" ]]; then
    echo "Rollback with: $0 ${CURRENT_TAG}" >&2
  fi
  exit 1
fi

echo "[4/4] Recording release state..."
{
  echo "CURRENT_TAG=${CADESK_IMAGE_TAG}"
  if [[ -n "${CURRENT_TAG}" && "${CURRENT_TAG}" != "${CADESK_IMAGE_TAG}" ]]; then
    echo "PREVIOUS_TAG=${CURRENT_TAG}"
  elif [[ -n "${PREVIOUS_TAG}" ]]; then
    echo "PREVIOUS_TAG=${PREVIOUS_TAG}"
  fi
} > "${STATE_FILE}"
echo "$(date -u +"%Y-%m-%dT%H:%M:%SZ") ${CADESK_IMAGE_TAG}" >> "${HISTORY_FILE}"

echo "Deploy succeeded: active tag is '${CADESK_IMAGE_TAG}'."
