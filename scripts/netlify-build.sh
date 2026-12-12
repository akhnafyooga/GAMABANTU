#!/usr/bin/env bash
# Builds the website on Netlify, which only has an older .NET.
set -euo pipefail
cd "$(dirname "$0")/.."

# Takes the host out of API_URL, so spaces, quotes, a missing https:// or an extra /health don't stop the build.
# The address isn't secret. Without API_URL we use the one that is online now.
host="$(grep -oE '[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)+' <<< "${API_URL:-}" | head -n 1 || true)"
if [[ -z "$host" ]]; then
  host="gamabantu-production.up.railway.app"
  echo "API_URL is empty or isn't an address."
fi
api="https://$host"
echo "The website will use the API at $api"

# Fails when the version that global.json asks for is missing.
if ! dotnet --version >/dev/null 2>&1; then
  curl -fsSL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel 10.0 --install-dir "$HOME/.dotnet"
  export PATH="$HOME/.dotnet:$PATH" DOTNET_ROOT="$HOME/.dotnet"
fi
rm -rf dist
dotnet publish src/GAMABANTU.Client -c Release -o dist

# The order matters: /api first. The last line makes links like /tasks/12 work after a refresh.
cat > dist/wwwroot/_redirects <<END
/api/*  $api/api/:splat  200!
/*      /index.html      200
END
