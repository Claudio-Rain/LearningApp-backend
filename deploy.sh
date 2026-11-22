#!/usr/bin/env bash
# Build the API and upload it to alwaysdata over SSH.
#
#   ./deploy.sh
#
# The server keeps its own appsettings.Production.json (connection string and
# API key); it is never in this repo and this script never overwrites it.
# After uploading, restart the site in Web > Sites so the new build runs.
set -euo pipefail

ACCOUNT="${ACCOUNT:-learningapp}"
REMOTE_DIR="${REMOTE_DIR:-learningapp-api}"
HOST="$ACCOUNT@ssh-$ACCOUNT.alwaysdata.net"

cd "$(dirname "$0")"
rm -rf publish
dotnet publish API/API.csproj -c Release -o publish

# One SSH connection shared by every step below, so the password (when there
# is no SSH key) is asked once, not once per command.
SOCKET="$(mktemp -u /tmp/deploy-ssh.XXXXXX)"
SSH_OPTS="-o ControlMaster=auto -o ControlPath=$SOCKET -o ControlPersist=120"
trap 'ssh -o ControlPath="$SOCKET" -O exit "$HOST" 2>/dev/null || true' EXIT

echo
echo "Connecting to $HOST ..."
ssh $SSH_OPTS "$HOST" "mkdir -p '$REMOTE_DIR'"

echo "Uploading (each file is listed as it goes) ..."
rsync -avz --delete --exclude 'appsettings.Production.json' -e "ssh $SSH_OPTS" publish/ "$HOST:$REMOTE_DIR/"

echo
echo "Uploaded to $HOST:~/$REMOTE_DIR"
echo "Now restart the site in Web > Sites, then check:"
echo "  curl https://$ACCOUNT.alwaysdata.net/health"
