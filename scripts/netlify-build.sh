#!/usr/bin/env bash
# Builds the website on Netlify, which has no .NET of its own.
set -euo pipefail
cd "$(dirname "$0")/.."

api="${API_URL:-}"
api="${api%/}"
if [[ ! "$api" =~ ^https://[A-Za-z0-9.-]+$ ]]; then
  echo "Set API_URL on Netlify to the address of the API, like https://your-api.up.railway.app" >&2
  exit 1
fi

if ! command -v dotnet >/dev/null; then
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
