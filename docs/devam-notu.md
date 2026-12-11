# Devam notu (11.12.2026)

Yeni oturumda bu dosyayı okuyarak devam edin.

## Durum

- Belgeler: YTD v0.6 (TAK-003 ve TAK-012 kısmen kapalı), YGD v0.8 (AK-004 kısmen kapalı, GNL-NFR-070 eklendi).
- Oyun deposu: `main` dalında; TAK-003 prototipi ve TAK-012 (mermi gecikme telafisi, bağlantı yeniden denemesi) commit'li.
- ERP deposu (`../../erp`): hiç commit yok; `compose.yaml` içinde `name: yz_workspace` var.
- Bu makinede git kimliği tanımlı değil; commit'ler `-c user.name/-c user.email` ile atıldı.
- Ölçüm sonuçları ve yeniden çalıştırma: `docs/prototip-tak003.md`.

## Açık işler (öneri sırası)

1. Girdi gönderen istemci: bir kafayı oyuncu kontrol eder, istemci tahmini ve uzlaştırma (ADR-008); tick 20/30 kararı.
2. Kalan ~0,45 m mermi sapması: zemin sekmelerini de göndermek (≈ +10 kbps) ya da düzeltmeyi ~100 ms'de yumuşatmak.
3. İlk bağlantı denemesinin kayıplı ağda neden takıldığını incelemek (yeniden deneme çözüyor).
4. Linux Dedicated Server derlemesi ve OVH'de ölçüm (Unity Hub'dan Linux Dedicated Server modülü kurulmalı).

## Çalıştırma notu

zsh'te argümanları değişkenle geçirirken kelime bölünmez: bash betiği ya da `${=değişken}` kullanın.
Ağ simülatörü yalnız geliştirme derlemesinde çalışır (PrototypeBuilder öyle derliyor).
