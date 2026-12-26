#!/usr/bin/env bash
# Internet Friends 2 launcher installer for Linux.
#
# Local install (from source checkout):
#   ./install.sh
#
# One-line install from GitHub Releases (replace OWNER/REPO before publishing):
#   curl -fsSL https://raw.githubusercontent.com/OWNER/REPO/main/install.sh | bash
set -euo pipefail

# Change this after creating the GitHub repository.
REPO="${IF2_REPO:-NoNPrO123/InternetFriends2-linux}"
ASSET="internetfriends2-linux-x64.tar.gz"
PREFIX="${PREFIX:-$HOME/.local}"

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SOURCE_DIR=""

if [[ -x "$SCRIPT_DIR/dist/linux-x64/InternetFriends2" ]]; then
  SOURCE_DIR="$SCRIPT_DIR/dist/linux-x64"
elif [[ -x "$SCRIPT_DIR/InternetFriends2" ]]; then
  SOURCE_DIR="$SCRIPT_DIR"
else
  if [[ -z "$REPO" ]]; then
    echo "Не задан GitHub-репозиторий. Укажите REPO в install.sh или установите IF2_REPO=user/repo." >&2
    exit 1
  fi

  echo "Скачиваю последний релиз Internet Friends 2..."
  TMP_DIR="$(mktemp -d)"
  trap 'rm -rf "$TMP_DIR"' EXIT
  URL="https://github.com/$REPO/releases/latest/download/$ASSET"
  if ! curl -fL "$URL" -o "$TMP_DIR/$ASSET"; then
    echo "Не удалось скачать $URL" >&2
    echo "Соберите проект локально: ./tools/build-release.sh && ./install.sh" >&2
    exit 1
  fi
  tar -xzf "$TMP_DIR/$ASSET" -C "$TMP_DIR"
  SOURCE_DIR="$TMP_DIR/linux-x64"
  [[ -x "$SOURCE_DIR/InternetFriends2" ]] || SOURCE_DIR="$TMP_DIR"
fi

mkdir -p "$PREFIX/bin" "$PREFIX/share/internetfriends2" "$PREFIX/share/applications" \
         "$PREFIX/share/icons/hicolor/256x256/apps"

cp -a "$SOURCE_DIR/." "$PREFIX/share/internetfriends2/"

cat > "$PREFIX/bin/InternetFriends2" <<EOF
#!/usr/bin/env bash
exec "$PREFIX/share/internetfriends2/InternetFriends2" "\$@"
EOF
chmod +x "$PREFIX/bin/InternetFriends2"

ICON_SRC="$SCRIPT_DIR/decompiled/If2Offline.snowflake.ico"
if [[ -f "$ICON_SRC" ]]; then
  cp "$ICON_SRC" "$PREFIX/share/icons/hicolor/256x256/apps/internetfriends2.ico"
elif [[ -f "$SCRIPT_DIR/src/Launcher.App/Assets/snowflake.ico" ]]; then
  cp "$SCRIPT_DIR/src/Launcher.App/Assets/snowflake.ico" "$PREFIX/share/icons/hicolor/256x256/apps/internetfriends2.ico"
fi

cat > "$PREFIX/share/applications/internetfriends2.desktop" <<EOF
[Desktop Entry]
Type=Application
Name=Internet Friends 2
Comment=Launcher for Internet Friends 2 (Minecraft Java / Fabric)
Exec=$PREFIX/bin/InternetFriends2
Icon=internetfriends2
Terminal=false
Categories=Game;
StartupWMClass=InternetFriends2
EOF

echo "Установлено в $PREFIX"
echo "Запуск: $PREFIX/bin/InternetFriends2"
