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

- Kafalardan biri sana verilir, kalanlar bot. Sol tık ateş, sağ tık (basılı) dürbün, Esc çıkış.
- Savaş alanları (YGD OYN-FR-060…080): Küçük Meydan 60 m, Orta Vadi 90 m (varsayılan), Büyük Ova 120 m; her
  haritanın engel ve rampa yerleşimi sabittir. Seçim: bağlantı ekranında ya da `tools/oyna.sh -map buyuk`
  (`kucuk` / `orta` / `buyuk`). Sunucuda başka oyuncu yoksa maç istenen haritada baştan başlar.
- Karakter (KRK-FR-070): bağlantı ekranında göz, burun, ağız ve aksesuar seçilir (◀ ▶ ya da "Rastgele yüz"),
  dönen önizlemede görünür ve hatırlanır; botların yüzü rastgeledir. Test için `-look 1,2,3,4` (0 tabanlı).
- Tavuk teması (KRK-FR-080, FZK-FR-080): bağlantı ekranında "Tavuk" ya da `-tema tavuk`. Kafalar tavuk, mermiler
  yumurta olur; yumurta ilk çarpmada (zemin hariç) kırılır, sekmez; kabuk saçılır, sarısı yere ya da çarptığı
  kafaya yayılır. Tema maç içindir: harita gibi, sunucuda başka oyuncu yoksa bağlanan oyuncunun seçimi geçer.
- Engel ve dış duvarlarda yer tutucu reklam panoları (OYN-FR-090, F2): yalnız görsel, çarpışmayı değiştirmez.
- Zıplama (KRK-FR-090, KNT-FR-050): dokunmatikte "ZIPLA" düğmesi, klavyede boşluk; yalnız bir şeyin üstündeyken,
  kısa basış ≈1,5 m, basılı tutunca 0,3 sn boyunca yükselir (en çok ≈2,9 m). Engellerin üstüne çıkılabilir, mermiden
  kaçılabilir; dış duvarların üstündeki görünmez sınır (yalnız kafalar) duvarın aşılmasını önler.
- Ses efektleri (GNL-FR-050): atış (silah "bang", ilk deneme), vurulma (bonk), zıplama (kaydırmalı düdük), vuruluş
  (kısa gıdak), elenme (tavuk çığlığı), yumurta;
  menüde "Ses" düğmesi, masaüstünde M. Dinlemek için WAV: `-executeMethod Knockheads.EditorTools.SoundExport.Export [-out klasör]`.
- Çevre teması (OYN-FR-100): Küçük Meydan şehir (bina, konteyner, beton blok), Orta Vadi köy (ev, taş duvar, odun
  yığını), Büyük Ova çiftlik (ahır, saman, sandık); yalnız görünüş, çarpışma kutuları aynı. Resimler:
  `-executeMethod Knockheads.EditorTools.ScenePreview.Capture [-out klasör]` (grafikli).
- Uygulama simgesi (GNL-FR-060): `Assets/Art/AppIcon.png`, `IconMaker` ile oyunun karakterlerinden üretilir.
- İleri tutunca hızlanma (KRK-FR-060): seyir hızı 7 m/sn'ye ulaşınca aynı yönde basılı tuttukça 3 m/sn² ile
  12 m/sn'ye kadar hızlanır; yön değişince seyir hızına iner, bırakınca yavaşlar (zemin katsayısı sınıra da uygulanır).
- Dürbün (KNT-FR-040): sağ tık basılıyken kafanın gözünden yakınlaşır (Gelişmiş'te 4×, diğerlerinde 2×); mil
  noktalı nişangâh, mesafe ve şarjör; rakip kafaya nişan alınca kırmızılaşır. Dürbünde görüş düz kalır, dikey
  hareket atış açısını değiştirir; merminin düşeceği yer turuncu halkayla işaretlenir (rakibe denk gelince kırmızı). Bakış hassasiyeti yakınlaşmayla azalır,
  hareket %60'a düşer.
- **V** iki kamera arasında geçer:
  - Yukarıdan: WASD dünya eksenleri, fare nişan noktası, fare tekerleği atış açısı.
  - Takip (kafanın arkasından/üstünden): fare yatayda döndürür, dikeyde atış açısı (0–45°), W ileri.
- `-camera chase` ile takip kamerasıyla başlar.
- `tools/oyna.sh` ve `tools/sunucu.sh` varsayılan olarak takım başına 5 kafayla açılır (rahat deneme için); tam maç: `-teamSize 10`.
- `tools/oyna.sh` ve `tools/sunucu.sh` sakin botlarla açılır (`-botLevel easy`: tepki süresi, kısa seriler ve aralar,
  14 m menzil); ölçüm koşularındaki gibi sürekli ateş eden botlar için `-botLevel hard`.
- Mühimmat (YGD MHM-FR-050…070): Temel 8 atış / 200 ms / 2 sn doldurma, Orta 6 / 300 ms / 2,2 sn,
  Gelişmiş 4 / 450 ms / 2,6 sn, Ağır 1 / – / 2 sn (maçta 5 hak). Mermi davranışı da türe göre (hız çarpanı / hasar /
  kütle çarpanı / en çok sekme / renk): Temel ×1 / 20 / ×1 / 3 / beyaz, Orta ×1,15 / 26 / ×1,5 / 3 / yeşil,
  Gelişmiş ×1,3 / 30 / ×2 / 4 / mavi, Ağır ×0,7 / 35 / ×3 / 3 / turuncu. Orta ve Gelişmiş değerleri ayrıntılı
  mühimmat çalışmasına kadar uydurma. Botlar da şarjör kuralına uyar. Değerleri denemek için
  `-ammo0` … `-ammo3` (kapasite, aralık ms, doldurma ms).
- Mühimmat seçici (sağ alt): ortada seçili mühimmatın şarjörü (dolu dilimler, ortada kalan atış; doldururken sarı
  yay ve kalan saniye), yanlarda önceki/sonraki mühimmat. Seçim: fareyle sağa sola sürükle ya da yandaki halkaya
  tıkla (yukarıdan görünüm), takip kamerasında tekerlek; her iki modda `Q` önceki, `E` sonraki,
  `1`–`4` doğrudan. Sol tık seçili mühimmatla ateş eder; ağır hakkı bitince atlanır. Değerleri derlemeden denemek için: `tools/oyna.sh -ammo0 8,200,2000 -ammo1 1,0,3000`
  (kapasite, aralık ms, doldurma ms; sunucu okur).
- Gecikmeli ağı denemek için: `tools/oyna.sh -latency 150 -jitter 20 -loss 3`
  (ağ simülatörü iki tarafa da uygulanır; yalnız geliştirme derlemesinde çalışır).
- `-tick 20` ile 20 Hz ağ tick'i (sunucu ve istemci aynı değeri alır).
- Uygulama argümansız açılırsa bağlantı ekranı gelir (başka makinedeki sunucuya bağlanmak için).
- Göstergedeki "Gecikme": girdinin sunucuda uygulandığının bildirilmesine kadar geçen süre.
- Loglar: `/tmp/knockheads-server.log`, `/tmp/knockheads-client.log`.

## Telefonda oynamak (iPhone, dokunmatik)

Bir kez gerekenler: Xcode (App Store) ve Unity Hub → Installs → 6000.6.12f1 → Add modules → **iOS Build
Support**; Xcode → Settings → Accounts'ta Apple hesabı; iPhone'da Ayarlar → Gizlilik ve Güvenlik → Geliştirici
Modu; projede bir kez Signing & Capabilities → Team seçimi (Personal Team). Telefon ve Mac aynı Wi-Fi'de olmalı.

1. Telefonu kabloyla bağla, kilidini aç ve çalıştır: `tools/iphone.sh` (Unity → Xcode → imzalı derleme →
   kurulum; ilk sefer 10–15 dk). Yalnız Xcode tarafı: `tools/iphone.sh -skipUnity`.
2. İlk kurulumda telefonda Ayarlar → Genel → VPN ve Aygıt Yönetimi → geliştirici hesabı → Güven.
   Ücretsiz hesapla imza 7 gün geçerli; sonra `tools/iphone.sh` yeniden.
3. Mac'te `tools/sunucu.sh` (adresi yazar). Telefon Mac'le **aynı Wi-Fi'de** olmalı (mobil veride bağlanamaz).
   Bağlantı ekranındaki 127.0.0.1 telefonun kendisidir: kutuya dokunup Mac'in adresini yaz (uygulama hatırlar);
   "Yerel Ağ" iznini ver. Bağlanamazsa telefondaki kayıtlar: `xcrun devicectl device process launch --console
   --terminate-existing --device <cihaz> com.alitoksoy.knockheads` (açılışta telefonun adresleri yazar).

iOS Simülatörü için: `Unity -batchmode -quit -projectPath unity -buildTarget iOS -executeMethod
Knockheads.EditorTools.PrototypeBuilder.BuildIOS -iosSimulator`, ardından Builds/iOSSimulator içinde
`xcodebuild -project Unity-iPhone.xcodeproj -scheme Unity-iPhone -sdk iphonesimulator CODE_SIGNING_ALLOWED=NO build`;
simülatör Mac'teki sunucuya 127.0.0.1 ile bağlanır.

Dokunmatik kontroller: ekranın sol kısmı yüzen hareket çubuğu (dokunduğun yer merkez), sağ kısmı sürükleyerek bakış
yönü ve atış açısı, **ATEŞ** düğmesi (basılı tutarken sürüklersen nişan da döner), mühimmat seçicisini sağa sola
kaydır ya da yandaki halkaya dokun, ATEŞ'in sol üstündeki düğme dürbünü açar / kapatır, sağ üstteki düğme
kamerayı değiştirir. Harita bağlantı ekranında seçilir. Telefonda takip kamerasıyla başlar.
Masaüstünde denemek için `tools/oyna.sh -touch` (fare tek parmak gibi davranır).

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
