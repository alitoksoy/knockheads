#!/bin/bash
# Telefondan bağlanmak için yalnız sunucuyu başlatır (takım başına 4 kafa; -teamSize ile değişir).
# Telefon ve Mac aynı Wi-Fi'de olmalı; telefondaki bağlantı ekranına aşağıda yazan adres girilir.
# Durdurmak için Ctrl+C. Log: /tmp/knockheads-server.log
set -e
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
BIN="$ROOT/unity/Builds/Mac/Knockheads.app/Contents/MacOS/Knockheads"
[ -x "$BIN" ] || { echo "Derleme yok: $BIN"; exit 1; }
TEAM=(-teamSize 4); for a in "$@"; do [ "$a" = "-teamSize" ] && TEAM=(); done
IP="$(ipconfig getifaddr en0 2>/dev/null || ipconfig getifaddr en1 2>/dev/null || echo '?')"
echo "Sunucu adresi: $IP  port 7777  (telefonda bunu gir)"
echo "Durdurmak için Ctrl+C"
exec "$BIN" -batchmode -nographics -server -duration 0 "${TEAM[@]}" "$@" -logFile /tmp/knockheads-server.log
