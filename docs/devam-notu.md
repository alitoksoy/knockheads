# Devam notu (11.12.2026)

Yeni oturumda bu dosyayı okuyarak devam edin.

## Durum

- Belgeler: YGD v0.9, YTD v0.8 (TAK-003 ve TAK-012 kısmen kapalı; ADR-008 'Kendi kafası' ölçümle güncel), YGD v0.8 (AK-004 kısmen kapalı, GNL-NFR-070 eklendi).
- Oyun deposu: `main` dalında; TAK-003 prototipi, TAK-012, girdi gönderen istemci (tahmin + uzlaştırma) ve grafik istemci (`tools/oyna.sh`) commit'li.
- ERP deposu (`../../erp`): hiç commit yok; `compose.yaml` içinde `name: yz_workspace` var.
- Bu makinede git kimliği tanımlı değil; commit'ler `-c user.name/-c user.email` ile atıldı.
- Ölçüm sonuçları ve yeniden çalıştırma: `docs/prototip-tak003.md`.

## Açık işler (öneri sırası)

0. Şarjör prototipte (AmmoConfig, -ammo0/-ammo1), halka göstergeli. Temel 8 / 200 ms oyunla onaylandı;
   doldurma süresi ve ağır değerleri için AK-015 açık.
   4 mühimmat (Temel, Orta, Gelişmiş, Ağır) ve kaydırmalı seçici var; Orta/Gelişmiş mermi değerleri uydurma —
   kullanıcıyla ayrıntılı mühimmat çalışması yapılacak (YGD'ye işlenecek). oyna.sh varsayılanı takım başına 4 (-teamSize).
   Depo: github.com/alitoksoy/knockheads (private); push yalnız kullanıcı isteyince.
   Bant hedefi karşılandı: 98 → 57 kbps (tek tick paketi + bit düzeyinde kodlama). Sıradaki önerilen iş: şarjör/mühimmat
   tipleri (önce YGD'ye gereksinim olarak, sonra prototipe).
   İlk oyun testi geri bildirimi uygulandı (takip kamerası, sürtünmesiz mermi, zemin sekme sayılmaz, açılı atış).
   Kullanıcı yeniden oynayıp his hakkında geri bildirim verecek. Bant ~98 kbps'e çıktı (hedef 64): mermi olaylarını
   ve sahibe giden durumu sıkıştırmak gerekecek.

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
