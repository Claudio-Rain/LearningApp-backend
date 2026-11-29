#!/usr/bin/env bash
# Build the API together with the web app (LearningApp-frontend) and upload
# both to alwaysdata over SSH.
#
#   ./deploy.sh
#
# The server keeps its own appsettings.Production.json (connection string and
# API key); it is never in this repo and this script never overwrites it. The
# web app is built with that API key (read from the server at deploy time).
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

# The app sends the API key with every request, so the build needs it. It's
# read from the server's own appsettings.Production.json (the one source of
# truth, written by configure-server.sh) and handed to the build through the
# environment: never printed, never written to a file here. Without it the
# deployed app would get 401 on every call, so stop.
echo
echo "Reading the API key from the server ..."
VITE_SERVER_API_KEY="$(ssh "$HOST" "cat '$REMOTE_DIR/appsettings.Production.json'" \
  | node -e "let s='';process.stdin.on('data',d=>s+=d).on('end',()=>{try{process.stdout.write(JSON.parse(s).Api?.Key??'')}catch{}})")"
[[ -n "$VITE_SERVER_API_KEY" ]] || { echo "No Api.Key in the server's appsettings.Production.json (run ./configure-server.sh), aborting."; exit 1; }
export VITE_SERVER_API_KEY

echo
echo "Building the web app from $FRONTEND_DIR ($(git -C "$FRONTEND_DIR" rev-parse --abbrev-ref HEAD) @ $(git -C "$FRONTEND_DIR" rev-parse --short HEAD))"
if [[ -n "$(git -C "$FRONTEND_DIR" status --porcelain)" ]]; then
  echo "  note: the frontend has uncommitted changes; they are included in this deploy"
fi
(
  cd "$FRONTEND_DIR"
  # The frontend pins its Node version in .nvmrc (engine-strict); switch to it
  # when fnm is installed (used on Windows, harmless elsewhere).
  if command -v fnm >/dev/null 2>&1; then
    eval "$(fnm env --shell bash)"
    fnm use --install-if-missing --silent-if-unchanged
  fi
  npm run build -- --outDir "$OLDPWD/publish/wwwroot"
)
[[ -f publish/wwwroot/index.html ]] || { echo "Web app build missing index.html, aborting."; exit 1; }

# Uploaded as one tar stream over a single SSH connection (no rsync needed, so
# it runs the same from Git Bash on Windows and from macOS; the password, when
# there is no SSH key, is asked once). The build is unpacked next to the live
# folder and swapped in with two renames, so the server never holds a
# half-uploaded build. The server-only appsettings.Production.json is carried
# over; the previous build stays in ~/$REMOTE_DIR.old as a quick rollback.
echo
echo "Uploading to $HOST ..."
tar -czf - -C publish . | ssh "$HOST" "set -e
  cd ~
  rm -rf '$REMOTE_DIR.new'
  mkdir -p '$REMOTE_DIR.new' '$REMOTE_DIR'
  tar -xzf - -C '$REMOTE_DIR.new'
  if [ -f '$REMOTE_DIR/appsettings.Production.json' ]; then
    cp -p '$REMOTE_DIR/appsettings.Production.json' '$REMOTE_DIR.new/'
  else
    echo '  warning: no appsettings.Production.json on the server; run ./configure-server.sh'
  fi
  rm -rf '$REMOTE_DIR.old'
  mv '$REMOTE_DIR' '$REMOTE_DIR.old'
  mv '$REMOTE_DIR.new' '$REMOTE_DIR'
  echo \"  \$(find '$REMOTE_DIR' -type f | wc -l) files in ~/$REMOTE_DIR\""

echo
echo "Uploaded to $HOST:~/$REMOTE_DIR (previous build in ~/$REMOTE_DIR.old)"
echo "Now restart the site in Web > Sites, then open:"
echo "  https://$ACCOUNT.alwaysdata.net"
