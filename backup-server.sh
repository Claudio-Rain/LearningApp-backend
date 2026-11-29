#!/usr/bin/env bash
# Back up the alwaysdata Postgres database to this Mac.
#
#   ./backup-server.sh setup      once: store the DB password on the server (~/.pgpass)
#   ./backup-server.sh            take a backup now
#   ./backup-server.sh install    run it every day at 13:00 (launchd; catches up after sleep)
#   ./backup-server.sh uninstall  stop the daily run
#
# pg_dump runs on the server (same Postgres version as the database) and the
# dump streams back over SSH, so this needs the SSH key installed
# (ssh-copy-id) to run unattended. Backups are gzipped plain SQL; keeps the
# newest 30.
#
# Restore (into an empty database, e.g. a fresh one in the local Docker Postgres):
#   gzip -dc learningapp-<date>.sql.gz | psql -v ON_ERROR_STOP=1 <connection>
# With the Docker container from docker-compose.yml:
#   gzip -dc learningapp-<date>.sql.gz | docker exec -i learningapp-backend-postgres-1 \
#     psql -v ON_ERROR_STOP=1 -U admin -d <empty-database>
set -euo pipefail

ACCOUNT="${ACCOUNT:-learningapp}"
DB_HOST="${DB_HOST:-postgresql-$ACCOUNT.alwaysdata.net}"
DB_NAME="${DB_NAME:-${ACCOUNT}_db}"
DB_USER="${DB_USER:-$ACCOUNT}"
HOST="$ACCOUNT@ssh-$ACCOUNT.alwaysdata.net"
KEEP="${KEEP:-30}"

# Outside ~/Desktop and ~/Documents on purpose: macOS doesn't let scheduled
# (launchd) jobs read or write those folders, so both the backups and the copy
# of this script that launchd runs live elsewhere.
#
# On Windows (Git Bash) there's no such restriction, so backups go next to the
# repos instead, in learning-app/backups/server, which is outside any git
# repo: they never get committed.
case "$(uname -s)" in
  MINGW*|MSYS*|CYGWIN*) DEFAULT_BACKUP_DIR="$(cd "$(dirname "$0")/.." && pwd)/backups/server" ;;
  *) DEFAULT_BACKUP_DIR="$HOME/Backups/LearningApp/server" ;;
esac
BACKUP_DIR="${BACKUP_DIR:-$DEFAULT_BACKUP_DIR}"
LABEL="com.learningapp.server-backup"
PLIST="$HOME/Library/LaunchAgents/$LABEL.plist"
INSTALLED_SCRIPT="$HOME/Library/Application Support/LearningApp/backup-server.sh"

case "${1:-run}" in
  setup)
    read -r -s -p "Postgres password for user '$DB_USER': " DB_PASSWORD; echo
    [[ -n "$DB_PASSWORD" ]] || { echo "Empty password, aborting."; exit 1; }
    # Through stdin, so the password never appears in a command line.
    printf '%s:5432:%s:%s:%s\n' "$DB_HOST" "$DB_NAME" "$DB_USER" "$DB_PASSWORD" \
      | ssh "$HOST" 'umask 077 && cat > ~/.pgpass'
    echo "Saved in ~/.pgpass on the server (readable only by you). Now run: ./backup-server.sh"
    ;;

  run)
    mkdir -p "$BACKUP_DIR"
    STAMP="$(date +%Y-%m-%d-%H%M)"
    OUT="$BACKUP_DIR/learningapp-$STAMP.sql.gz"
    TMP="$OUT.partial"
    # Plain SQL, so any Postgres restores it with psql. alwaysdata's server
    # adds its own column option (ALTER COLUMN ... SET (pg_attver=...)) that
    # stock Postgres rejects, failing the whole table; those lines are dropped.
    # BatchMode: under launchd nobody can type a password, so fail instead of
    # hanging if the SSH key isn't installed.
    ssh -o BatchMode=yes -o ConnectTimeout=20 "$HOST" \
      "pg_dump --format=plain --no-owner --no-privileges --no-password -h '$DB_HOST' -U '$DB_USER' '$DB_NAME'" \
      | grep -Ev '^ALTER TABLE ONLY .* ALTER COLUMN .* SET \(pg_attver=[0-9]+\);$' \
      | gzip -9 > "$TMP"
    # pg_dump ends a finished dump with this line; a cut-off one lacks it.
    if ! gzip -dc "$TMP" | tail -n 5 | grep -q '^-- PostgreSQL database dump complete'; then
      rm -f "$TMP"; echo "$(date '+%F %T') Backup failed: incomplete dump." >&2; exit 1
    fi
    mv "$TMP" "$OUT"
    echo "$(date '+%F %T') saved $OUT ($(du -h "$OUT" | cut -f1))"
    # Keep the newest $KEEP backups.
    ls -1t "$BACKUP_DIR"/learningapp-*.sql.gz 2>/dev/null | tail -n +$((KEEP + 1)) | while read -r old; do rm -f "$old"; done
    ;;

  install)
    mkdir -p "$BACKUP_DIR" "$(dirname "$PLIST")" "$(dirname "$INSTALLED_SCRIPT")"
    # launchd runs this copy; run install again after changing the script.
    cp "$0" "$INSTALLED_SCRIPT"
    chmod +x "$INSTALLED_SCRIPT"
    cat > "$PLIST" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>Label</key><string>$LABEL</string>
  <key>ProgramArguments</key><array><string>/bin/bash</string><string>$INSTALLED_SCRIPT</string><string>run</string></array>
  <key>StartCalendarInterval</key><dict><key>Hour</key><integer>13</integer><key>Minute</key><integer>0</integer></dict>
  <key>StandardOutPath</key><string>$BACKUP_DIR/backup.log</string>
  <key>StandardErrorPath</key><string>$BACKUP_DIR/backup.log</string>
</dict>
</plist>
EOF
    launchctl bootout "gui/$(id -u)/$LABEL" 2>/dev/null || true
    launchctl bootstrap "gui/$(id -u)" "$PLIST"
    echo "Daily backup at 13:00 installed. Log: $BACKUP_DIR/backup.log"
    ;;

  uninstall)
    launchctl bootout "gui/$(id -u)/$LABEL" 2>/dev/null || true
    rm -f "$PLIST" "$INSTALLED_SCRIPT"
    echo "Daily backup removed. Existing dumps in $BACKUP_DIR are kept."
    ;;

  *)
    echo "Usage: $0 [setup|run|install|uninstall]"; exit 1 ;;
esac
