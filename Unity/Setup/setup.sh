#!/usr/bin/env bash
# Донастройка проекта Unity/BunkerGame после создания в Unity Hub (macOS / Linux).
# Запуск из корня репозитория:  bash Unity/Setup/setup.sh
# Скрипт идемпотентный: существующие файлы и записи в manifest.json не трогает.
set -euo pipefail
setup="$(cd "$(dirname "$0")" && pwd)"
project="$(dirname "$setup")/BunkerGame"
manifest="$project/Packages/manifest.json"
if [ ! -f "$manifest" ]; then
  echo "Нет $manifest. Сначала создайте проект в Unity Hub: New project -> Universal 3D -> имя BunkerGame, путь <репозиторий>/Unity" >&2
  exit 1
fi

# 1. Скрипты (Assets/Editor/Bunker, Assets/Scripts/Debug)
(cd "$setup/Assets" && find . -type f) | while read -r rel; do
  rel="${rel#./}"; dst="$project/Assets/$rel"
  if [ -e "$dst" ]; then echo "  есть  Assets/$rel"
  else mkdir -p "$(dirname "$dst")"; cp "$setup/Assets/$rel" "$dst"; echo "  +     Assets/$rel"; fi
done

# 2. Пакеты: ядро, арт, Unity MCP
add=""
for pair in \
  'com.bunker.core|file:../../../Game/BunkerCore' \
  'com.bunker.art|file:../../../Art' \
  'com.coplaydev.unity-mcp|https://github.com/CoplayDev/unity-mcp.git?path=/MCPForUnity#v10.3.0'; do
  k="${pair%%|*}"; v="${pair#*|}"
  if grep -q "\"$k\"" "$manifest"; then echo "  есть  $k"
  else add="$add    \"$k\": \"$v\",\n"; echo "  +     $k"; fi
done
if [ -n "$add" ]; then
  tmp="$(mktemp)"
  awk -v add="$add" '!done && /"dependencies"[[:space:]]*:[[:space:]]*\{/ { print; printf "%s", add; done=1; next } { print }' "$manifest" > "$tmp"
  mv "$tmp" "$manifest"
fi
echo "Готово. Вернитесь в Unity: он подтянет пакеты и скомпилирует скрипты."
