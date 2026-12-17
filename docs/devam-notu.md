# Devam notu (16.12.2026)

Yeni oturumda bu dosyayı okuyarak devam edin.

## Durum

- Belgeler: YGD v0.17 (kalıcı çevre modelleri Kenney CC0; AK-024 kısmen kapalı), YGD v0.16 (çevre teması OYN-FR-100), YGD v0.15 (Freesound CC0 kayıtlı sesler; AK-023 kısmen kapalı), YGD v0.14 (ses geri bildirimi: elenmede tavuk çığlığı, esprili zıplama, atışta silah sesi denemesi; AK-023 güncel), YGD v0.13 (sesler ayrıştı, can kaybında tavuk gıdaklaması, basılı tutunca yükselen zıplama; AK-022…023 güncel), YGD v0.12 (ses GNL-FR-050, simge GNL-FR-060, zıplama KRK-FR-090 ve KNT-FR-050; AK-022…023 açık), YGD v0.11 (yüz KRK-FR-070, tavuk teması KRK-FR-080 ve FZK-FR-080, reklam panoları OYN-FR-090; AK-019…021 açık), YGD v0.10 (haritalar OYN-FR-060…080, hızlanma KRK-FR-060, dürbün KNT-FR-040; AK-016…018 açık), YTD v0.8 (TAK-003 ve TAK-012 kısmen kapalı; ADR-008 'Kendi kafası' ölçümle güncel), YGD v0.8 (AK-004 kısmen kapalı, GNL-NFR-070 eklendi).
- Oyun deposu: `main` dalında, github.com/alitoksoy/knockheads (private) ile eşit; push yalnız kullanıcı isteyince.
  TAK-003 prototipi, TAK-012, tahmin + uzlaştırma, grafik istemci (`tools/oyna.sh`), şarjör ve 4 mühimmat,
  kaydırmalı seçici, dokunmatik kontroller (iPhone'da çalışıyor), 3 harita, hızlanma, dürbün.
- ERP deposu (`../../erp`): hiç commit yok; `compose.yaml` içinde `name: yz_workspace` var.
- Git kimliği ve SSH anahtarı (~/sshAliToksoy, parolalı; kullanıcı ssh-add ile açar) yalnız bu depo için tanımlı.
- Ölçüm sonuçları ve yeniden çalıştırma: `docs/prototip-tak003.md`.

## Açık işler (öneri sırası)

-8. **Çevre teması (YGD v0.16, prototipte):** Scenery.cs engel ve duvarları temel şekillerle süsler (şehir/köy/çiftlik,
   MapDef.Scenery); çarpışma kutusu aynı, çatılar 0,35 m sığ. Pano yazısı artık derinlik sınıyor (Resources/Shaders/
   TextDepth; proje yerleşik çizim hattında, URP varlığı yok). Kalıcı modeller: Kenney CC0 paketleri (YGD v0.17, AK-024 kısmen kapalı; aday paketler AK-024'te, indirme kullanıcı onayıyla). Telefonda
   başarım denenmeli (büyük haritada çok parça; statik birleştirme açık).
-7. **Kayıtlı sesler (YGD v0.15):** elenme, vuruluş (3 çeşit) ve zıplama Freesound CC0 kayıtları
   (`unity/Assets/Resources/Sounds`, kaynaklar KAYNAKLAR.md); diğerleri kodla. Atış sesi kararı açık (silah sesi önerildi).
   Telefonda denendi (17.12.2026): kullanıcı sesleri şimdilik bu haliyle tuttu, sonra iyileştirilecek.
-6. **Ses geri bildirimi (YGD v0.14):** kullanıcı kodla üretilen sesleri beğenmedi. Elenmede feryat eden tavuk çığlığı
   (DeathScream), vuruluşta kısa gıdak, zıplamada kaydırmalı düdük, atışta silah "bang" (karar sonra, AK-023) kodla
   yeniden yapıldı. Daha iyisi için öneri: ücretsiz CC0 kayıtlar ya da ekibin kendi kaydı; kullanıcının seçimi bekleniyor.
   WAV'lar: `unity/Builds/Sounds` (SoundExport).
-5. **Ses ayrımı ve yüksek zıplama (YGD v0.13, prototipte):** atış sapan sesi, can kaybında tavuk gıdaklaması, yumurta
   atışı "plop"; zıplama kısa ≈1,5 m, basılı en çok 0,3 sn / ≈2,9 m; dış duvar üstünde görünmez sınır (katman 11,
   mermiler katman 9 ve 8 geçer). Telefonda denenmesi bekleniyor. YTD'ye işlenmedi (JumpState, basılı tutma).
-4. **Zıplama, ses, simge (16.12.2026, prototipte):** ZIPLA düğmesi / boşluk (ilk değer 1,4 m, 0,3 sn), kodla üretilen
   ses efektleri ve ses aç/kapa, oyunun kafalarından üretilen uygulama simgesi. Sesler telefonda dinlenmedi;
   kullanıcının denemesi bekleniyor. Değerler AK-022'de, kalıcı ses ve simge tasarımı AK-023'te. YTD'ye işlenmedi
   (girdi bayrağı bit4, istemci yükseklik tahmini).

-3. **Yüz, tavuk teması, reklam panoları (16.12.2026, prototipte):** bağlantı ekranında göz/burun/ağız/aksesuar
   seçimi ve önizleme; "Tavuk" teması (yumurta ilk çarpmada kırılır, kabuk/sarı saçılır); duvar ve engellerde yer
   tutucu panolar. Kullanıcının telefonda denemesi bekleniyor. YTD'ye işlenmedi (`Head.Look`, `kh.map` 2 bayt).
   Reklam için sağlayıcı/rıza kararları AK-021'de.

-2. **Haritalar, hızlanma, dürbün (14.12.2026, prototipte):** 3 sabit harita (60/90/120 m), bağlantı ekranında
   seçim; ileri tutunca 12 m/sn'ye hızlanma; sağ tık / düğmeyle dürbün (2×, Gelişmiş 4×). Değerler AK-016…018'de
   öneri; kullanıcının telefonda denemesi ve geri bildirimi bekleniyor. YTD'ye işlenmedi (harita tanımı ve
   `kh.map` mesajı, 14 bit konum).

-1. **Mobil (sürüyor):** dokunmatik kontroller iOS Simülatöründe doğrulandı (ateş, kaydırma, bakış, kamera
   düğmesi, hareket çubuğu). 14.12.2026: kullanıcının iPhone 15 Pro Max'ine (iOS 27.2.1) Xcode 26.5 ile
   imzalı derlenip yüklendi (Personal Team P64PGX6PNA). Yeniden yükleme: `tools/iphone.sh`; sunucu `tools/sunucu.sh`.
   Telefon aynı Wi-Fi'ye geçince bağlandı. Sıradaki: kontrol hissi geri bildirimi; adresi elle yazmak zor —
   sunucunun yerel ağda kendini duyurması (otomatik bulma) önerildi.

0. Şarjör prototipte (AmmoConfig, -ammo0/-ammo1), halka göstergeli. Temel 8 / 200 ms oyunla onaylandı;
   doldurma süresi ve ağır değerleri için AK-015 açık.
   4 mühimmat (Temel, Orta, Gelişmiş, Ağır) ve kaydırmalı seçici var; Orta/Gelişmiş mermi değerleri uydurma —
   kullanıcıyla ayrıntılı mühimmat çalışması yapılacak (YGD'ye işlenecek). oyna.sh ve sunucu.sh varsayılanı takım başına 5 (-teamSize; 17.12.2026 kullanıcı kararı).
   Depo: github.com/alitoksoy/knockheads (private); push yalnız kullanıcı isteyince.
   Bant hedefi karşılandı: 98 → 57 kbps (tek tick paketi + bit düzeyinde kodlama); 4 mühimmatla ~54 kbps.
   İlk oyun testi geri bildirimi uygulandı (takip kamerası, sürtünmesiz mermi, zemin sekme sayılmaz, açılı atış).

1. İnsanla kontrol hissi testi (kullanıcı `tools/oyna.sh` ile oynar): tick 20/30 kararı; dönmesiz/sürtünmesiz hareket modelinin onayı;
   gecikmeli ağda (`-latency 150 -jitter 20 -loss 3`) his. Geri bildirime göre: kendi mermisini hemen göstermek, kamera, efektler.
   Ayrıca sahibe giden durum mesajını sıkıştırmak (≈ -10 kbps) ve kendi atışında mermiyi hemen göstermek.
2. Kalan ~0,45 m mermi sapması: zemin sekmelerini de göndermek (≈ +10 kbps) ya da düzeltmeyi ~100 ms'de yumuşatmak.
3. İlk bağlantı denemesinin kayıplı ağda neden takıldığını incelemek (yeniden deneme çözüyor).
4. Linux Dedicated Server derlemesi ve OVH'de ölçüm (Unity Hub'dan Linux Dedicated Server modülü kurulmalı).

## Şarjör ve mühimmat tipleri (YGD v0.9: MHM-FR-050…070, FZK-FR-070; ilk değerler AK-015 açık)

- **Mühimmat tipleri ve şarjör:** temel ve ağır mermi yanında başka mühimmatlar gelebilir. Ardışık atışa
  mühimmat/silah tipine göre sınır: şarjör kapasitesi (ör. 6), atışlar arası aralık (ms), şarjör bitince
  doldurma süresi (ekranda gösterilir), sonra tekrar. Kapasite ve süreler mühimmata/silaha göre değişir ve
  arka planda yapılandırılabilir (Nakama storage'da sürümlü parametreler kararıyla uyumlu).

## Kararlar

- Bant hedefine oyun ayarlarıyla (mermi ömrü, atış bekleme süresi, 20 Hz tick) inilmeyecek; mermi ömrü ileride
  özellikler/modlar yüzünden uzayabilir. Yalnız ağ kodlaması iyileştirilir (rapor: "kullanılmayacak ayar kolları").

## Çalıştırma notu

zsh'te argümanları değişkenle geçirirken kelime bölünmez: bash betiği ya da `${=değişken}` kullanın.
Ağ simülatörü yalnız geliştirme derlemesinde çalışır (PrototypeBuilder öyle derliyor).
