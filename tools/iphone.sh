#!/bin/bash
# iPhone'a derleyip yükler: Unity → Xcode projesi → imzalı derleme → kabloyla bağlı telefona kurulum.
# Gerekenler: Xcode'da Apple hesabı, telefonda Geliştirici Modu, telefon kabloyla bağlı ve kilidi açık.
#
#   tools/iphone.sh                 # tam derleme ve kurulum
#   tools/iphone.sh -skipUnity      # yalnız Xcode derlemesi ve kurulum (Unity projesi değişmediyse)
#
# Ekip (Personal Team) KH_TEAM ile değiştirilebilir. Ücretsiz hesapla imza 7 gün geçerli; sonra yeniden çalıştır.
set -e
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
UNITY=/Applications/Unity/Hub/Editor/6000.6.12f1/Unity.app/Contents/MacOS/Unity
TEAM="${KH_TEAM:-P64PGX6PNA}"
OUT="${TMPDIR:-/tmp}/knockheads-ios"
mkdir -p "$OUT"

if [ "$1" != "-skipUnity" ]; then
  echo "Unity: Xcode projesi üretiliyor…"
  "$UNITY" -batchmode -nographics -quit -projectPath "$ROOT/unity" -buildTarget iOS \
    -executeMethod Knockheads.EditorTools.PrototypeBuilder.BuildIOS -team "$TEAM" -logFile "$OUT/unity.log" \
    || { echo "Unity derlemesi başarısız: $OUT/unity.log"; exit 1; }
fi

# Bağlı (kablo ya da aynı ağda eşlenmiş) ilk iPhone
UDID="$(xcrun devicectl list devices 2>/dev/null | grep iPhone | grep -E 'connected|available' | grep -oE '[0-9A-F]{8}-[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{12}' | head -1)"
[ -n "$UDID" ] || { echo "Bağlı iPhone bulunamadı (kablo, kilit, Geliştirici Modu?)"; exit 1; }
HWUDID="$(xcrun devicectl device info details --device "$UDID" 2>/dev/null | awk '/ udid:/ {print $3; exit}')"

echo "Xcode: imzalı derleme (ilk sefer 10–15 dk)…"
xcodebuild -project "$ROOT/unity/Builds/iOS/Unity-iPhone.xcodeproj" -scheme Unity-iPhone -configuration Debug \
  -destination "id=$HWUDID" -allowProvisioningUpdates -allowProvisioningDeviceRegistration \
  DEVELOPMENT_TEAM="$TEAM" -derivedDataPath "$OUT/dd" build > "$OUT/xcodebuild.log" 2>&1 \
  || { grep -E 'error:' "$OUT/xcodebuild.log" | head -5; echo "Xcode derlemesi başarısız: $OUT/xcodebuild.log"; exit 1; }

APP="$OUT/dd/Build/Products/Debug-iphoneos/Knockheads.app"
echo "Telefona yükleniyor…"
xcrun devicectl device install app --device "$UDID" "$APP"
echo "Tamam. Telefonda Knockheads'i aç; Mac'te sunucu için: tools/sunucu.sh"
