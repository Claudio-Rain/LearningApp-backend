#!/usr/bin/env bash
# Build the Chrome extension (LearningApp-frontend/dist/, the folder Chrome
# loads it from) with the server's API key, like deploy.sh does for the web
# app. Run it after a deploy on each computer, then reload the extension in
# chrome://extensions.
#
#   ./build-extension.sh
#
# The key is read from the server's appsettings.Production.json over SSH and
# handed to the build through the environment: never printed, never saved.
set -euo pipefail

ACCOUNT="${ACCOUNT:-learningapp}"
REMOTE_DIR="${REMOTE_DIR:-learningapp-api}"
HOST="$ACCOUNT@ssh-$ACCOUNT.alwaysdata.net"
FRONTEND_DIR="${FRONTEND_DIR:-../LearningApp-frontend}"

cd "$(dirname "$0")"
FRONTEND_DIR="$(cd "$FRONTEND_DIR" && pwd)"

echo "Reading the API key from the server ..."
VITE_SERVER_API_KEY="$(ssh "$HOST" "cat '$REMOTE_DIR/appsettings.Production.json'" \
  | node -e "let s='';process.stdin.on('data',d=>s+=d).on('end',()=>{try{process.stdout.write(JSON.parse(s).Api?.Key??'')}catch{}})")"
[[ -n "$VITE_SERVER_API_KEY" ]] || { echo "No Api.Key in the server's appsettings.Production.json, aborting."; exit 1; }
export VITE_SERVER_API_KEY

echo "Building the extension from $FRONTEND_DIR ($(git -C "$FRONTEND_DIR" rev-parse --abbrev-ref HEAD) @ $(git -C "$FRONTEND_DIR" rev-parse --short HEAD))"
(
  cd "$FRONTEND_DIR"
  if command -v fnm >/dev/null 2>&1; then
    eval "$(fnm env --shell bash)"
    fnm use --install-if-missing --silent-if-unchanged
  fi
  npm run build
)
[[ -f "$FRONTEND_DIR/dist/manifest.json" ]] || { echo "Build missing dist/manifest.json, aborting."; exit 1; }

echo
echo "Built $FRONTEND_DIR/dist. Now reload the extension in chrome://extensions."
