#!/usr/bin/env bash
# Build the API together with the web app (LearningApp-frontend) and upload
# both to alwaysdata over SSH.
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

FRONTEND_DIR="${FRONTEND_DIR:-../LearningApp-frontend}"

cd "$(dirname "$0")"
rm -rf publish
dotnet publish API/API.csproj -c Release -o publish

# The web app ships inside the API (one site, one deploy). Built straight into
# publish/wwwroot, so the frontend's own dist/ (loaded as the Chrome
# extension) is left alone. What gets built is the frontend working tree as
# it is now, uncommitted changes included, hence the notice.
FRONTEND_DIR="$(cd "$FRONTEND_DIR" && pwd)"
echo
echo "Building the web app from $FRONTEND_DIR ($(git -C "$FRONTEND_DIR" rev-parse --abbrev-ref HEAD) @ $(git -C "$FRONTEND_DIR" rev-parse --short HEAD))"
if [[ -n "$(git -C "$FRONTEND_DIR" status --porcelain)" ]]; then
  echo "  note: the frontend has uncommitted changes; they are included in this deploy"
fi
(cd "$FRONTEND_DIR" && npm run build -- --outDir "$OLDPWD/publish/wwwroot")
[[ -f publish/wwwroot/index.html ]] || { echo "Web app build missing index.html, aborting."; exit 1; }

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
echo "Now restart the site in Web > Sites, then open:"
echo "  https://$ACCOUNT.alwaysdata.net"
