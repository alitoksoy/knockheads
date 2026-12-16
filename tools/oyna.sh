#!/bin/bash
# Yerelde oyna: başsız sunucuyu (varsayılan 2×4 kafa, biri sana verilir) ve grafik istemciyi başlatır.
# İstemci kapanınca sunucu da kapanır. Önce derleme gerekir (README: BuildMac).
#
#   tools/oyna.sh                          # ağ koşulu yok
#   tools/oyna.sh -latency 150 -jitter 20 -loss 3   # gecikmeli ağı dene (iki tarafa da uygulanır)
#   tools/oyna.sh -tick 20                 # 20 Hz ağ tick'i
#   tools/oyna.sh -teamSize 10             # tam maç: takım başına 10 kafa (YGD)
#   tools/oyna.sh -map buyuk               # harita: kucuk (60 m) / orta (90 m, varsayılan) / buyuk (120 m)
#   tools/oyna.sh -tema tavuk              # tavuk teması (yumurta atar); -look 1,2,3,4 ile yüz seçimi
#
# Ek argümanlar hem sunucuya hem istemciye geçer. Loglar: /tmp/knockheads-*.log
set -e
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
BIN="$ROOT/unity/Builds/Mac/Knockheads.app/Contents/MacOS/Knockheads"
[ -x "$BIN" ] || { echo "Derleme yok: $BIN"; exit 1; }

# Oynanabilirlik için varsayılan takım başına 4 kafa; ölçüm betikleri tam boyu (10) kullanır.
TEAM=(-teamSize 4); for a in "$@"; do [ "$a" = "-teamSize" ] && TEAM=(); done
# Oyun testi için sakin botlar (seri atış, ara, tepki süresi); ölçüm betikleri zor botları kullanır.
BOTS=(-botLevel easy); for a in "$@"; do [ "$a" = "-botLevel" ] && BOTS=(); done

"$BIN" -batchmode -nographics -server -duration 0 "${TEAM[@]}" "${BOTS[@]}" "$@" -logFile /tmp/knockheads-server.log >/dev/null 2>&1 &
SERVER=$!
trap 'kill $SERVER 2>/dev/null' EXIT
sleep 3
"$BIN" -client -play "$@" -logFile /tmp/knockheads-client.log >/dev/null 2>&1
