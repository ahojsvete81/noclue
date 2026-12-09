#!/usr/bin/env bash
# Builds the web app + API and deploys them as one zip to the Azure web app (code only, no infra, DB untouched).
# Usage (Git Bash, logged in with `az login`):  ./deploy/deploy.sh
# Default target: Proposal Manager, https://proposalmanager-v2-466gx.azurewebsites.net
# Other environment: RG=<resource group> APP=<web app> ./deploy/deploy.sh
set -euo pipefail
cd "$(dirname "$0")/.."

RG=${RG:-NoClue-v2}
APP=${APP:-proposalmanager-v2-466gx}

# npm ci deletes node_modules, which fails while a Vite dev server holds native modules; install only when missing
(cd web && { [ -d node_modules ] || npm ci --no-audit --no-fund; } && npm run build)
rm -rf .publish
NOCLUE_BUILD=publish dotnet publish src/NoClue.Api -c Release -o .publish/app
mkdir -p .publish/app/wwwroot && cp -r web/dist/. .publish/app/wwwroot/

# Windows tar writes forward-slash paths (Compress-Archive in PowerShell 5 does not, which breaks Linux App Service)
(cd .publish/app && /c/Windows/System32/tar.exe -a -c -f ../app.zip *)
az webapp deploy -g $RG -n $APP --src-path .publish/app.zip --type zip --clean true

curl -s -m 120 "https://$APP.azurewebsites.net/api/health"; echo
