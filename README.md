# Kafa Kafaya / Knockheads

Mobil, takım tabanlı, sunucu otoriteli çok oyunculu oyun. Gereksinim ve tasarım
belgeleri Google Drive'da: `Ekinoks_Game_YGD`, `Ekinoks_Game_YTD`.

## Klasörler

| Klasör | İçerik |
|---|---|
| `unity/` | Unity 6 (6000.6.12f1) projesi: istemci ve headless maç sunucusu. NGO 2.14.0, Unity Transport 6.6.0 |
| `nakama/` | Nakama 3.42.0 + PostgreSQL 16 yerel ortamı ve Go çalışma zamanı modülü |
| `docs/` | Prototip planı ve ölçüm sonuçları |

## Oynamak (grafik istemci, Mac)

Derleme (`PrototypeBuilder.BuildMac`) sonrası yerel sunucu ve grafik istemci birlikte:

```bash
tools/oyna.sh
```

- 20 kafadan biri sana verilir, kalan 19'u bot. Sol tık ateş, sağ tık ağır mermi (maçta 5), Esc çıkış.
- **V** iki kamera arasında geçer:
  - Yukarıdan: WASD dünya eksenleri, fare nişan noktası, fare tekerleği atış açısı.
  - Takip (kafanın arkasından/üstünden): fare yatayda döndürür, dikeyde atış açısı (0–45°), W ileri.
- `-camera chase` ile takip kamerasıyla başlar.
- `tools/oyna.sh` varsayılan olarak takım başına 4 kafayla açılır (rahat deneme için); tam maç: `-teamSize 10`.
- Mühimmat (YGD MHM-FR-050…070): Temel 8 atış / 200 ms / 2 sn doldurma, Orta 6 / 300 ms / 2,2 sn,
  Gelişmiş 4 / 450 ms / 2,6 sn, Ağır 1 / – / 2 sn (maçta 5 hak). Mermi davranışı da türe göre (hız çarpanı / hasar /
  kütle çarpanı / en çok sekme / renk): Temel ×1 / 20 / ×1 / 3 / beyaz, Orta ×1,15 / 26 / ×1,5 / 3 / yeşil,
  Gelişmiş ×1,3 / 30 / ×2 / 4 / mavi, Ağır ×0,7 / 35 / ×3 / 3 / turuncu. Orta ve Gelişmiş değerleri ayrıntılı
  mühimmat çalışmasına kadar uydurma. Botlar da şarjör kuralına uyar. Değerleri denemek için
  `-ammo0` … `-ammo3` (kapasite, aralık ms, doldurma ms).
- Mühimmat seçici (sağ alt): ortada seçili mühimmatın şarjörü (dolu dilimler, ortada kalan atış; doldururken sarı
  yay ve kalan saniye), yanlarda önceki/sonraki mühimmat. Seçim: fareyle sağa sola sürükle ya da yandaki halkaya
  tıkla (yukarıdan görünüm), takip kamerasında tekerlek; her iki modda `Q` önceki, `E` / sağ tık sonraki,
  `1`–`4` doğrudan. Sol tık seçili mühimmatla ateş eder; ağır hakkı bitince atlanır. Değerleri derlemeden denemek için: `tools/oyna.sh -ammo0 8,200,2000 -ammo1 1,0,3000`
  (kapasite, aralık ms, doldurma ms; sunucu okur).
- Gecikmeli ağı denemek için: `tools/oyna.sh -latency 150 -jitter 20 -loss 3`
  (ağ simülatörü iki tarafa da uygulanır; yalnız geliştirme derlemesinde çalışır).
- `-tick 20` ile 20 Hz ağ tick'i (sunucu ve istemci aynı değeri alır).
- Uygulama argümansız açılırsa bağlantı ekranı gelir (başka makinedeki sunucuya bağlanmak için).
- Göstergedeki "Gecikme": girdinin sunucuda uygulandığının bildirilmesine kadar geçen süre.
- Loglar: `/tmp/knockheads-server.log`, `/tmp/knockheads-client.log`.

## Yerel Nakama

```bash
cd nakama
docker compose up --build -d
```

- HTTP API: http://127.0.0.1:7350
- Konsol: http://127.0.0.1:7351 (kullanıcı `admin`, yerel parola `localdev`)
- Sağlık kontrolü:

```bash
curl -s -X POST "http://127.0.0.1:7350/v2/rpc/healthcheck?http_key=defaulthttpkey&unwrap" -d '{}'
```

Go modülü değişince aynı komutla yeniden derlenir. Modül, sunucuyla aynı sürümdeki
`heroiclabs/nakama-pluginbuilder` imajında derlenir; sürüm `NAKAMA_VERSION` ile değiştirilir.

## Unity

Unity Hub'dan `unity/` klasörünü açın. Komut satırından derleme:

```bash
/Applications/Unity/Hub/Editor/6000.6.12f1/Unity.app/Contents/MacOS/Unity -batchmode -nographics -quit -projectPath unity -logFile -
```

Maç sunucusu `-server`, gözlemci istemci `-client` argümanıyla başlar (`Assets/Scripts/Net/Bootstrap.cs`).
Prototip sahnesi `PrototypeBuilder` ile kodla üretilir. Ölçüm sonuçları ve çalıştırma adımları: `docs/prototip-tak003.md`.
