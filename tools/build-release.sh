#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"
. tools/env.sh

dotnet publish src/Launcher.App/Launcher.App.csproj \
  -c Release -r linux-x64 --self-contained true \
  -o dist/linux-x64

echo "Готово: dist/linux-x64/InternetFriends2"
