#!/bin/bash
# Yerelde oyna: başsız sunucuyu (20 kafa, biri sana verilir) ve grafik istemciyi başlatır.
# İstemci kapanınca sunucu da kapanır. Önce derleme gerekir (README: BuildMac).
#
#   tools/oyna.sh                          # ağ koşulu yok
#   tools/oyna.sh -latency 150 -jitter 20 -loss 3   # gecikmeli ağı dene (iki tarafa da uygulanır)
#   tools/oyna.sh -tick 20                 # 20 Hz ağ tick'i
#
# Ek argümanlar hem sunucuya hem istemciye geçer. Loglar: /tmp/knockheads-*.log
set -e
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
BIN="$ROOT/unity/Builds/Mac/Knockheads.app/Contents/MacOS/Knockheads"
[ -x "$BIN" ] || { echo "Derleme yok: $BIN"; exit 1; }

"$BIN" -batchmode -nographics -server -duration 0 "$@" -logFile /tmp/knockheads-server.log >/dev/null 2>&1 &
SERVER=$!
trap 'kill $SERVER 2>/dev/null' EXIT
sleep 3
"$BIN" -client -play "$@" -logFile /tmp/knockheads-client.log >/dev/null 2>&1
