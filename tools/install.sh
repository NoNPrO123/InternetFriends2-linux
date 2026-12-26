#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
DIST="$ROOT/dist/linux-x64"
PREFIX="${PREFIX:-$HOME/.local}"

if [[ ! -x "$DIST/InternetFriends2" ]]; then
  echo "Сначала соберите проект: ./tools/build-release.sh" >&2
  exit 1
fi

mkdir -p "$PREFIX/bin" "$PREFIX/share/internetfriends2" "$PREFIX/share/applications" "$PREFIX/share/icons/hicolor/256x256/apps"

cp -a "$DIST/." "$PREFIX/share/internetfriends2/"
cat > "$PREFIX/bin/InternetFriends2" <<EOF
#!/usr/bin/env bash
exec "$PREFIX/share/internetfriends2/InternetFriends2" "\$@"
EOF
chmod +x "$PREFIX/bin/InternetFriends2"

cp "$ROOT/decompiled/If2Offline.snowflake.ico" "$PREFIX/share/icons/hicolor/256x256/apps/internetfriends2.ico"
sed "s|Exec=InternetFriends2|Exec=$PREFIX/bin/InternetFriends2|" "$ROOT/packaging/internetfriends2.desktop" \
  > "$PREFIX/share/applications/internetfriends2.desktop"

echo "Установлено в $PREFIX. Запуск: InternetFriends2"
