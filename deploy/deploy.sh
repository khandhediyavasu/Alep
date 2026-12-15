#!/usr/bin/env bash
# =============================================================================
# Deploys the code in this folder on the server. Run by .github/workflows/deploy.yml
# after it copies the new code here; it also works by hand:   bash deploy/deploy.sh
#
#   1. backs up the database (copy-only .bak inside the SQL Server volume, last 10 kept)
#   2. keeps the running images as :previous
#   3. builds the new images and restarts the stack (the API applies EF migrations at start-up)
#   4. waits until api and web report healthy; if they don't, puts the previous images back
#
# Never touches .env, secrets/ or the database volume.
# =============================================================================
set -euo pipefail

cd "$(dirname "$0")/.."

COMPOSE="${COMPOSE:-docker compose}"
KEEP_BACKUPS="${KEEP_BACKUPS:-10}"
HEALTH_TIMEOUT_SECONDS="${HEALTH_TIMEOUT_SECONDS:-300}"
IMAGES=(alep-reminder-api alep-reminder-web)

log() { printf '\n==> %s\n' "$*"; }

if [[ ! -f .env ]]; then
  echo "ERROR: $(pwd)/.env not found. Create it from .env.example first (see deploy/README.md)." >&2
  exit 1
fi

DB_NAME="$(grep -E '^APP_DB_NAME=' .env | tail -n 1 | cut -d= -f2- | tr -d '\r' || true)"
DB_NAME="${DB_NAME:-ClientExpiryReminder}"

# ----------------------------------------------------------------------------
# 1. Database backup (skipped on the very first deployment, when nothing runs yet)
# ----------------------------------------------------------------------------
if [[ -n "$($COMPOSE ps -q --status running db 2>/dev/null)" ]]; then
  STAMP="$(date +%Y%m%d-%H%M%S)"
  log "Backing up database $DB_NAME ($DB_NAME-$STAMP.bak)"
  $COMPOSE exec -T -e DB_NAME="$DB_NAME" -e STAMP="$STAMP" -e KEEP="$KEEP_BACKUPS" db bash -s <<'BACKUP'
set -euo pipefail
dir=/var/opt/mssql/backup
mkdir -p "$dir"
cat > /tmp/backup.sql <<'SQL'
IF DB_ID(N'$(DbName)') IS NOT NULL
    BACKUP DATABASE [$(DbName)] TO DISK = N'$(BackupFile)' WITH COPY_ONLY, INIT, CHECKSUM;
ELSE
    PRINT 'Database $(DbName) does not exist yet; nothing to back up.';
SQL
SQLCMDPASSWORD="$MSSQL_SA_PASSWORD" /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b \
  -v DbName="$DB_NAME" BackupFile="$dir/$DB_NAME-$STAMP.bak" -i /tmp/backup.sql
rm -f /tmp/backup.sql
# Keep only the newest $KEEP backups.
{ ls -1t "$dir/$DB_NAME"-*.bak 2>/dev/null || true; } | tail -n +"$((KEEP + 1))" | xargs -r rm -f
echo "Backups kept:"; ls -1t "$dir/$DB_NAME"-*.bak 2>/dev/null | head -n "$KEEP" || true
BACKUP
else
  log "Database container is not running (first deployment?): skipping backup"
fi

# ----------------------------------------------------------------------------
# 2. Keep the running images so a failed deployment can go back to them
# ----------------------------------------------------------------------------
HAVE_PREVIOUS=true
for image in "${IMAGES[@]}"; do
  if docker image inspect "$image:latest" > /dev/null 2>&1; then
    docker tag "$image:latest" "$image:previous"
  else
    HAVE_PREVIOUS=false
  fi
done

# ----------------------------------------------------------------------------
# 3. Build and restart
# ----------------------------------------------------------------------------
log "Building images"
$COMPOSE build --pull api web

log "Starting the stack"
# "up" fails when a container it waits on is unhealthy; the health wait below decides (and rolls back).
$COMPOSE up -d --remove-orphans || echo "WARNING: docker compose up reported a problem; checking health" >&2

# ----------------------------------------------------------------------------
# 4. Wait for health checks
# ----------------------------------------------------------------------------
health() {
  local id
  id="$($COMPOSE ps -q "$1")"
  [[ -n "$id" ]] && docker inspect -f '{{if .State.Health}}{{.State.Health.Status}}{{else}}{{.State.Status}}{{end}}' "$id" || echo missing
}

wait_healthy() {
  local deadline=$((SECONDS + HEALTH_TIMEOUT_SECONDS)) api web
  while (( SECONDS < deadline )); do
    api="$(health api)"; web="$(health web)"
    echo "    api: $api   web: $web"
    [[ "$api" == healthy && "$web" == healthy ]] && return 0
    [[ "$api" == unhealthy || "$web" == unhealthy ]] && return 1
    sleep 10
  done
  return 1
}

log "Waiting for api and web to become healthy (up to ${HEALTH_TIMEOUT_SECONDS}s)"
if wait_healthy; then
  log "Deployed successfully"
  $COMPOSE ps
  docker image prune -f > /dev/null
  exit 0
fi

echo "ERROR: the new version did not become healthy. Last API log lines:" >&2
$COMPOSE logs --no-color --tail 80 api >&2 || true

if [[ "$HAVE_PREVIOUS" == true ]]; then
  log "Rolling back to the previous images"
  for image in "${IMAGES[@]}"; do
    docker tag "$image:previous" "$image:latest"
  done
  $COMPOSE up -d --no-build api web || true
  if wait_healthy; then
    echo "Rolled back: the previous version is running again." >&2
  else
    echo "Rollback did not become healthy either: check 'docker compose logs api'." >&2
  fi
  echo "Note: database migrations from the failed version may already be applied; the backup above can restore it." >&2
else
  echo "No previous images to roll back to (first deployment)." >&2
fi
exit 1
