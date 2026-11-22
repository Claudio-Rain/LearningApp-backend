#!/usr/bin/env bash
# One-time setup of the server-only secrets file on alwaysdata:
# ~/learningapp-api/appsettings.Production.json (DB connection + API key).
#
#   ./configure-server.sh
#
# Asks for the Postgres password (hidden), generates a new API key, writes the
# file over SSH with chmod 600, and prints the key once so you can save it.
# Nothing is stored on this machine. Running it again replaces the file and
# the key (the frontend would then need the new key).
set -euo pipefail

ACCOUNT="${ACCOUNT:-learningapp}"
REMOTE_DIR="${REMOTE_DIR:-learningapp-api}"
DB_HOST="${DB_HOST:-postgresql-$ACCOUNT.alwaysdata.net}"
DB_NAME="${DB_NAME:-${ACCOUNT}_db}"
DB_USER="${DB_USER:-$ACCOUNT}"
HOST="$ACCOUNT@ssh-$ACCOUNT.alwaysdata.net"

read -r -s -p "Postgres password for user '$DB_USER': " DB_PASSWORD
echo
if [[ -z "$DB_PASSWORD" ]]; then echo "Empty password, aborting."; exit 1; fi
if [[ "$DB_PASSWORD" == *[\;\"\\]* ]]; then
  echo "The password contains ; \" or \\ which break the connection string."
  echo "Set a password with letters and numbers only in Databases > PostgreSQL > Users."
  exit 1
fi

API_KEY="$(openssl rand -hex 32)"

# Written remotely through stdin, so the secrets never appear in a command line.
ssh "$HOST" "umask 077 && mkdir -p '$REMOTE_DIR' && cat > '$REMOTE_DIR/appsettings.Production.json'" <<EOF
{
  "ConnectionStrings": {
    "DefaultConnection": "Host=$DB_HOST;Port=5432;Database=$DB_NAME;Username=$DB_USER;Password=$DB_PASSWORD"
  },
  "Api": { "Key": "$API_KEY" }
}
EOF

echo
echo "Written to $HOST:~/$REMOTE_DIR/appsettings.Production.json (only you can read it)."
echo
echo "Your API key (save it in your password manager as 'LearningApp API key'):"
echo
echo "  $API_KEY"
echo
echo "It is not stored anywhere else on this machine."
