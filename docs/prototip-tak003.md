# TAK-003 performans prototipi: NGO ile 20 oyunculu maç

**Tarih:** 10.12.2026 (gecikmeli ağ testi 11.12.2026)  
**İlgili:** YTD TAK-003, ADR-002 (NGO + sunucu otoritesi), ADR-008 (30 Hz tick); YGD AK-004

## Amaç

NGO'nun (Netcode for GameObjects) 2 × 10 oyunculu bir maçı tek sunucu sürecinde
kaldırıp kaldıramayacağını ve istemci başına ne kadar bant genişliği harcadığını
erken ölçmek.

## Kurulum

| Öğe | Değer |
|---|---|
| Unity / NGO / Transport | 6000.6.12f1 / 2.14.0 / 6.6.0 |
| Sunucu | Mac oyuncusu, `-batchmode -nographics -server`, fizik 30 Hz |
| Makine | Intel i9-9880H (8 çekirdek / 16 iş parçacığı), 16 GB, macOS; sunucu ve istemciler aynı makinede |
| Ağ | Yerel döngü (127.0.0.1); gecikme ve paket kaybı yok |
| Sahne | 60 × 60 m arena, 4 zemin bölgesi, 14 engel, 2 rampa, dış duvarlar |
| Oyuncular | 20 bot (sunucuda): en yakın rakibe yaklaşır, yan yan dolaşır, öngörülü nişanla ateş eder |
| Mermiler | Kafa boyunda küre, en çok 3 sekme, 4 sn ömür; koşu 1–3'te NetworkObject, 4–5'te olay |
| Senkron | Koşu 1–5: NetworkTransform (yalnız konum, yarım hassasiyet) + NetworkRigidbody; koşu 6–9: HeadSync paketi |
| İstemciler | Gözlemci (girdi göndermez); tüm nesneleri alır |
| Süre | 75 sn; ilk 10 sn özet dışı |

Bant genişliği, NGO'nun transport'a verdiği yük baytlarıdır (`MeteredTransport`).
UDP/UTP başlıkları ve yeniden gönderimler dahil değil; gerçek hat kullanımı birkaç
yüzde daha yüksek olur.

## Sonuçlar

| Koşu | Tick | İstemci | Sunucu CPU (tek çekirdek) | Kare süresi ort. / en çok | İstemci başına bant ort. / en çok | Eş zamanlı mermi (en çok) | Eleme |
|---|---|---|---|---|---|---|---|
| 1 | 30 Hz | 4 | %9,1 / %10,3 | 33,6 / 120 ms | 219 / 262 kbps | 51 | 54 |
| 2 | 20 Hz | 4 | %9,2 / %10,0 | 33,6 / 37 ms | 156 / 180 kbps | 47 | 58 |
| 3 | 30 Hz | 10 | %10,8 / %12,7 | 33,6 / 115 ms | 214 / 253 kbps | 39 | 58 |
| 4 (olay mermi) | 30 Hz | 4 | %8,4 / %9,5 | 33,5 / 36 ms | **116 / 137 kbps** | 51 | 49 |
| 5 (olay mermi) | 20 Hz | 4 | %8,2 / %13,2 | 33,9 / 166 ms | **95 / 111 kbps** | 47 | 52 |
| 6 (+ kafa paketi) | 30 Hz | 4 | %7,3 / %8,2 | 33,6 / 71 ms | 85 / 95 kbps | 43 | 52 |
| 7 (+ kafa paketi) | 20 Hz | 4 | %8,3 / %9,6 | 33,5 / 102 ms | 76 / 87 kbps | 41 | 54 |
| 8 (+ zemin sekmesi atlanır) | 30 Hz | 4 | %7,4 / %8,0 | 33,5 / 35 ms | **76 / 90 kbps** | 50 | 53 |
| 9 (+ zemin sekmesi atlanır) | 20 Hz | 4 | %7,8 / %8,4 | 33,6 / 94 ms | **66 / 84 kbps** | 43 | 49 |

Koşu 1–3: her mermi ayrı NetworkObject. Koşu 4–5: mermi olay olarak gönderiliyor. Koşu 6–7: kafalar
NetworkTransform yerine tek paketle. Koşu 8–9: ayrıca zemin sekmesi düzeltmesi gönderilmiyor (aşağıda).
Ham veriler: `olcumler/` (5 sn aralıklı CSV).

## Optimizasyon 1: mermiler olay olarak (koşu 4–5)

Mermi artık ağ nesnesi değil. Sunucu mermiyi kendisi simüle eder ve atıcının `Head`
nesnesi üzerinden üç olay yollar:

| Olay | İçerik | Teslim |
|---|---|---|
| `FireEventRpc` | kimlik, başlangıç konumu, hız, ağır mı | güvenilir |
| `ProjectileBounceRpc` | kimlik, sekme anındaki konum ve hız | güvenilmez (kaybolursa sonraki düzeltir) |
| `ProjectileEndRpc` | kimlik | güvenilir |

İstemci mermiyi yerelde simüle eder ve her sekmede sunucu durumuna eşitler. Hasar,
sekme sayısı ve ömür yalnız sunucuda hesaplanır. İstemci logları, istemcideki mermi
sayısının sunucudakiyle aynı aralıkta (27–56) olduğunu gösteriyor.

## Optimizasyon 2: kafalar tek paketle (koşu 6–9)

Kafalardan NetworkTransform ve NetworkRigidbody kaldırıldı. Sunucu her tick'te tek
bir güvenilmez mesaj yollar (`HeadSync`, NGO adlı mesajı `kh.heads`):

- Başlık: tick (2 bayt) + adet (1 bayt).
- Kafa başına 7 bayt: slot (1) + x, y, z santimetre cinsinden `short` (3 × 2).
- Son gönderilenden beri hareket etmeyen kafa atlanır; her 10 tick'te bir tüm kafalar
  gider (paket kaybına karşı anahtar kare).
- 20 kafada paket ≈ 95–145 bayt; 30 Hz'de ≈ 26–35 kbps.

İstemcide kafa fiziği kapalı (kinematik). Konumlar alış zamanıyla tamponlanır ve
100 ms geriden doğrusal ara değerle gösterilir. 5 m'den büyük sıçrama (ölüm, doğma)
ara değersiz atlanır.

Koşu 8–9'da mermi sekme düzeltmesi yalnız kafa, engel ve duvar çarpmalarında
gönderilir; zemin sekmesi istemcide de aynı hesaplandığı için atlanır.

## Gecikmeli ağ testi (11.12.2026)

Unity Transport'un paket katmanı simülatörü kullanıldı (yalnız geliştirme derlemesinde
var; prototip artık geliştirme derlemesiyle üretiliyor). Her iki uç kendi gönderdiği
paketlere RTT/2 gecikme, verilen titreşim ve kaybı uygular; güvenilir teslimat bunun
üstünde çalışmaya devam eder. Argümanlar: `-latency RTT_ms -jitter ms -loss yüzde`
(sunucuya ve istemcilere aynı değerler).

İstemci ölçümleri (koşu sonunda `[ClientSummary]` satırı):

- **Kafa paketi kaybı:** paketteki tick numarasındaki boşluklardan.
- **Varış titreşimi:** ardışık kafa paketleri arasındaki sürenin standart sapması.
- **Tampon boşalması:** yakın zamanda hareket eden bir kafa için gösterim zamanının
  en yeni noktayı geçtiği kare oranı (kafa takılması).
- **Mermi düzeltme hatası:** sekme düzeltmesi geldiğinde yerel mermi kopyasının
  sunucunun bildirdiği konuma uzaklığı.

| Profil | Tick | RTT (sunucu ölçümü) | Bant (ort./en çok) | Kafa paketi kaybı | Varış titreşimi | Tampon boşalması | Mermi hatası ort. / en çok |
|---|---|---|---|---|---|---|---|
| Ağ koşulu yok | 30 Hz | ~17 ms | 76 / 90 kbps | %0,8 | 4 ms | %0,2 | 0,43 / 20–34 m |
| 80 ms, 10 ms, %1 | 30 Hz | ~152 ms | 75 / 84 kbps | %2,3–2,9 | 6 ms | %0,2 | 0,74–0,87 / 38–44 m |
| 150 ms, 20 ms, %3 | 30 Hz | ~220 ms | 75–78 / 86 kbps | %4,8–5,2 | 8 ms | %0,2 | 0,89–1,03 / 45–59 m |
| 150 ms, 20 ms, %3 | 20 Hz | ~219 ms | 64 / 79 kbps | %2,6–3,7 | 19 ms | %0,2–0,6 | 0,96–1,29 / 39–58 m |

Notlar:

- Ölçülen RTT, ayarlanandan yüksek: Unity Transport onay paketlerini kare sınırında
  gönderiyor ve sunucu 30 kare/sn'de dönüyor. İstemcinin kendi bildirdiği RTT değerleri
  tutarsız çıktı (150–530 ms); sunucu tarafı esas alındı.
- Ağ koşulu yokken görülen %0,8 kafa paketi "kaybı" gerçek kayıp değil: sunucu, hiçbir
  kafanın hareket etmediği tick'lerde paket göndermiyor.
- 20 Hz'deki 19 ms varış titreşimi ağdan değil sunucudan: 30 kare/sn'lik döngüde 20 Hz
  tick'ler 33 ve 66 ms aralıklarla düşüyor. Sunucu kare hızı tick hızının katı olmalı.
- Mermi hatası satırları istemci mermisinin kafalarla çarpışması kapalıyken. Açıkken
  ağ koşulu yokken ortalama 0,53 m'ydi (0,43'e indi); 150 ms profilinde fark yok.
- **Bağlantı riski:** %3 kayıplı 20 Hz koşusunda 4 istemciden biri hiç bağlanamadı;
  zaman aşımı ya da kopma logu yok. Aynı profil tekrarlandığında dördü de bağlandı
  (kayıplı ağdaki 12 bağlantı denemesinde 1 hata).

**Gecikmeli ağ değerlendirmesi:**

1. **Kafa hareketi sağlam.** 100 ms ara değer gecikmesi 150 ms RTT, 20 ms titreşim ve
   %3 kayıpta bile yeterli; takılma oranı ≤ %0,6.
2. **Bant genişliği ağ koşulundan etkilenmiyor** (yeniden gönderimlerle birlikte
   75–78 kbps, 30 Hz).
3. **Mermi görüntüsü gecikme telafisi istiyor.** Sekme düzeltmesi geldiğinde yerel
   kopya ortalama ~1 m sapmış oluyor; bu, görünür bir zıplama demek. 40–60 m'lik uç
   değerler, düzeltme kaybolduğunda ya da yörünge tamamen ayrıştığında oluşuyor.
4. **Bağlantı kurulumunda takılma riski var;** istemcide bağlantı zaman aşımı ve
   yeniden deneme mantığı gerekiyor.

## TAK-012: mermi gecikme telafisi ve bağlantı dayanıklılığı (11.12.2026)

**Yapılanlar:**

- **Ortak saat (`NetClock`):** Sunucu olayları kendi zamanıyla damgalar. İstemci, NGO'nun sunucu zamanı
  tahminini (tek yön gecikme + 50 ms geride, saniyede bir eşitlenir) 50 ms daha geriden gösterim saati
  olarak kullanır (`-interp`, varsayılan 0,05 sn).
- **Mermi olayları zaman damgalı:** İstemci atış, sekme ve bitiş olaylarını geliş anında değil, gösterim
  saati olayın zamanına geldiğinde uygular; aradaki farkı balistik olarak ileri sarar.
- **Kafa paketi** NGO'nun sunucu tick'ini taşır; kafalar da aynı gösterim saatiyle ara değerle gösterilir.
- **İstemci fizik adımı** sunucuyla aynı (`-physicsHz`).
- **İstemci mermisi yalnız zemine çarpar** (fizik katmanı 8 → yalnız katman 10). Kafa, engel, duvar ve
  mermi sekmelerini sunucunun olayı belirler. Sekme olayı garantili teslimle gider.
- **Bağlantı yeniden denemesi:** 5 sn içinde bağlanamayan istemci kapatıp yeniden dener (en çok 3).

**Tanı:** Ağ koşulu yokken bile sapmanın uç değerleri 30+ m idi. Büyük hataların hepsinde istemcideki
mermi, son düzeltmeden beri kendi başına 1–3 kez başka bir mermiye ya da engele çarpmıştı; bu çarpmalar
sunucudakilerle aynı anda olmadığından yörünge ayrışıyordu (istemcide ~1.800 mermi–mermi, ~1.350 engel
teması). Düzeltme olaylarında kayıp görülmedi.

**Ölçüm** (30 Hz, 4 istemci; sapma, yerel kopya sekme anına geri sarılarak ölçüldü):

| Profil | Bant | Sapma ort. / en çok | Geç düzeltme (> 1 fizik adımı) | Kafa takılması |
|---|---|---|---|---|
| Önce: ağ koşulu yok | 76 kbps | 0,43 / 20–34 m | ölçülmedi | %0,2 |
| Önce: 150 ms, 20 ms, %3 | 75–78 kbps | 0,89–1,03 / 45–59 m | ölçülmedi | %0,2 |
| Sonra: ağ koşulu yok | 75 kbps | 0,45 / 15 m | 0 | %0,2 |
| Sonra: 150 ms, 20 ms, %3 | 75 kbps | 0,50–0,60 / 13–15 m | %9, ort. 116 ms | %0,1–0,2 |
| Sonra: 150 ms, %3, `-interp 0.15` | 76 kbps | 0,49–0,58 / 25–50 m | %5, ort. 131 ms | ≤ %0,1 |

"Önce" satırlarında sapma düzeltme anında ölçülmüştü; fizik adımı içindeki düz uçuş da sapmaya
sayılıyordu. Ortalamalar bu yüzden doğrudan karşılaştırılamaz; uç değerler karşılaştırılabilir.

**Değerlendirme:**

1. Uç sapmalar 45–59 m'den 13–15 m'ye indi; büyük hata sayısı (> 5 m) 150 ms'de 4 istemcinin her birinde
   ~18 (3.700 düzeltme içinde).
2. Kalan ~0,45 m ortalama sapma ağ koşulundan bağımsız. Olası kaynak: zemin sekmeleri istemcide ayrı
   hesaplanıyor ve iki taraf fizik adımını farklı anlarda atıyor (doğrudan ölçülmedi).
3. Geç düzeltmelerin nedeni garantili olayın kayıptan sonra yeniden gönderilmesi. Gösterim payını
   150 ms'ye çıkarmak sayıyı azalttı ama uç değerleri düzeltmedi; 50 ms'de kalındı.
4. **Bağlantı yeniden denemesi gerçek koşulda çalıştı:** %3 kayıplı koşuda bir istemcinin ilk denemesi
   takıldı, 5 sn sonra ikinci denemede bağlandı.
5. Bant genişliği değişmedi (garantili sekme olayı ek yük getirmedi).

## Girdi gönderen istemci: tahmin ve uzlaştırma (11.12.2026)

**Yapılanlar:**

- **Kontrol:** `-play` ile bağlanan istemci sunucudan bir kafa ister; sunucu boştaki bir kafanın sahipliğini
  verir (takımlar sırayla), kafanın botu durur. İstemci ayrılınca kafa yok olmaz, bota döner (`DontDestroyWithOwner`).
- **Girdi:** her fizik adımında sıra numaralı, 6 baytlık girdi (hareket 2 × sbyte, nişan açısı, ateş/ağır);
  pakette önceki iki girdi de tekrar edilir, kayıp sonraki paketle telafi edilir. Prototipte girdiyi otopilot üretir.
- **Sunucu:** girdileri kuyruğa alır (en çok 4), her fizik adımında birini uygular; girdi yoksa son girdiyi
  tekrarlar. Her adımda sahibine son uygulanan sıra numarasını ve kafanın konum/hızını gönderir.
- **İstemci tahmini:** kendi kafasını aynı hareket formülüyle hemen yürütür; sabit engellerle çarpışmayı da
  hesaplar. Sunucu durumu gelince o sıradaki tahminle karşılaştırır; yatay fark 0,1 m'yi aşarsa sunucu
  durumundan sonraki girdileri yeniden oynatır, ekrandaki sıçramayı 100 ms'de yumuşatır. Yükseklik tahmin
  edilmez, sunucudan alınır.
- **Hareket modeli kararı:** tahminin tutarlı olması için kafalarda fiziksel dönme kapalı ve zemin sürtünmesi
  sıfır (sekme katsayısı 0,6 aynı). Yuvarlanan küre, ivmenin bir kısmını dönmeye harcadığı için istemcide
  birebir hesaplanamıyordu. Görsel dönme istemcide hızdan türetilebilir. **Oyun hissi testinde doğrulanmalı.**

**Ölçüm** (4 oyuncu + 16 bot; fizik 30 Hz):

| Profil | Tahmin hatası ort. / %95 / en çok | Düzeltme oranı | Düzeltmede sıçrama ort. | Girdi onay süresi | Bant aşağı / yukarı | Aç kalan adım |
|---|---|---|---|---|---|---|
| Ağ koşulu yok, tick 30 | 2–3 cm / 10–12 cm / 0,5 m | %5–7 | 0,35 m | 76–79 ms | 90 / 9 kbps | %0,3 |
| 150 ms, 20 ms, %3, tick 30 | 2–3 cm / 7–11 cm / 0,9–1,4 m | %4–6 | 0,76–0,88 m | 284–305 ms | 91 / 9 kbps | %8 |
| 150 ms, 20 ms, %3, tick 20 | 2–3 cm / 9–12 cm / 1,2–1,9 m | %4–7 | 0,71–0,92 m | 295–311 ms | 77 / 9 kbps | %9 |

Notlar:

- Onay süresi = girdinin gönderilmesinden sunucunun "uyguladım" bildiriminin gelmesine kadar: RTT, kuyrukta
  bekleme (ortalama 1,2–1,9 adım) ve bir fizik adımı. Oyuncu kendi hareketini bu süreyi beklemeden görür.
- Sunucuda 2 girdilik titreşim tamponu denendi (`-inputBuffer 2`): düzeltme oranı benzer, onay süresi ~12 ms
  uzadı; varsayılan 1'de kalındı.
- Aç kalan adımın kaynağı kayıp ve titreşim; ilk ölçümdeki %14'lük değer ölü geçen sürenin de sayılmasından
  kaynaklanan bir ölçüm hatasıydı.
- Sahibe giden durum mesajı aşağı bandı ~10–15 kbps artırdı (tam float konum/hız, her fizik adımında).
- Tick 20'de fizik yine 30 Hz; tick yalnız ağ gönderimini etkiler. Tahmin kalitesi iki tick'te benzer, bant
  20 Hz'de %15 düşük.

**Değerlendirme:**

1. Kendi hareketi gecikmeden bağımsız olarak anında görünüyor; tahmin hatası ortalama 2–3 cm (YGD GNL-NFR-030).
2. Düzeltmeler adımların %4–7'sinde; çoğu diğer kafalarla ve mermilerle itişmeden (tahmin bunları bilmiyor).
   150 ms'de ortalama sıçrama ~0,8 m; 100 ms yumuşatmayla görünür bir kayma olarak hissedilebilir.
3. Tick kararı için ölçülebilir fark bant genişliğinde (20 Hz %15 düşük); tahmin kalitesi aynı. Kontrol hissi
   ancak insanla test edilebilir.

## Grafik istemci (11.12.2026)

İnsanla kontrol hissi testi için: `tools/oyna.sh` (README). Kamera kendi kafayı yukarıdan sabit açıyla
izler; girdi klavye ve fareden okunur; kafalar takım renginde, gözleri bakış yönünü gösterir (kendi kafası
nişana, diğerleri hareket yönüne). Gösterge: takım, can, ağır mermi, vuruş, takım skoru, gecikme, düzeltme
oranı, FPS. Can, ağır mermi ve vuruş sayısı istemciye ağ değişkeniyle gider (skor için).

Otopilotla 60 sn'lik grafik koşu (ağ koşulu yok): tahmin hatası ort. 2,8 cm, düzeltme %5,2 (başsız
koşularla aynı); kafa paketi varış titreşimi 32 ms (başsızda ~4 ms), takılma %1,2, girdi onayı ort. 122 ms.
Pencere arka planda açıldığı için macOS'un uygulamayı yavaşlatmasından (App Nap) olabilir; öndeki
pencerede doğrulanmadı.

Bilinen eksikler: kendi atışın mermisi gecikmeyle görünür (girdi onayı + gösterim payı, yerelde ~100–150 ms);
mermi ve kafa aynı boyutta ve renksiz mermiler kalabalıkta karışabilir; ses ve vuruş efekti yok.

## İlk oyun testi geri bildirimi (11.12.2026)

Kullanıcı `tools/oyna.sh` ile oynadı. Geri bildirim ve yapılanlar:

1. **Takip kamerası:** yukarıdan görünüme ek olarak kafanın arkasından/üstünden kamera (V ile geçiş).
   Takip modunda fare yatayda döndürür, W ileri; imleç kilitlenir; ortada nişangah.
2. **Mermiler çabuk enerji kaybediyordu:** zemin teması sekme sayılıyordu (3 sekmede mermi bitiyordu) ve
   mermi sürtünmeyle yavaşlıyordu. **Karar (kullanıcı):** zemin teması sekme sayılmaz, sınır yalnız
   kafa/engel/duvar/mermi çarpmaları için. Mermi malzemesi: sürtünme 0, sekme 0,8, dönme kapalı, sönüm 0.
   Normal atış zeminde hız kaybetmeden kayar.
3. **Açılı atış:** girdiye 0–45° yükselme açısı eklendi (girdi 7 bayt); takip kamerasında fare dikey,
   yukarıdan görünümde fare tekerleği. Açı 0 ise eski hafif yukarı atış (≈ 4,6°).

Yan etkiler ve düzeltmeler:

- Sunucudaki mermi kafa ya da mermiyle temas sürerken itilince Unity yeni çarpma olayı üretmiyor; sürtünmesiz
  mermi bu itmeyi koruduğu için istemci kopyası ayrışıyordu (uç sapma 58 m). Sunucu artık çarpma olayı olmadan
  yatay hızı 1 m/sn'den fazla değişen mermi için düzeltme gönderiyor (sekme sayılmaz).
- Geç gelen düzeltmede istemci mermiyi ileri sararken zemini delip düşürüyordu (150 ms'de uç sapma 95 m);
  ileri sarmaya zemin sınırı eklendi.

| Profil (4 oyuncu + 16 bot, tick 30) | Bant | Aynı anda mermi | Mermi sapması ort. / en çok | > 5 m |
|---|---|---|---|---|
| Önce, ağ koşulu yok | 90 kbps | ~50 | 0,44 / 10–19 m | ~6 |
| Sonra, ağ koşulu yok | 98 kbps | ~76 | 0,51 / 5–11 m | 1 |
| Sonra, 150 ms, 20 ms, %3 | 98 kbps | ~75 | 0,57–0,68 / 7–13 m | 58 |

Açık kalan: mermiler daha uzun yaşadığı için bant ~98 kbps (YGD hedefi ortalama ≤ 64 kbps); 150 ms'de
düzeltmelerin ~%15'i yeniden gönderim nedeniyle geç geliyor ve > 5 m sapmaların çoğu bunlardan.

## Bant genişliği: kullanılmayacak ayar kolları (karar, 11.12.2026)

Bant hedefine (YGD GNL-NFR-070, ortalama ≤ 64 kbps) oyun ayarlarıyla inilmeyecek; yalnız ağ kodlamasıyla
inilecek. **Şimdilik kullanılmayacak kollar:** mermi ömrünü kısaltmak (4 sn), atış bekleme süresini uzatmak,
20 Hz tick'e geçmek (ölçülen kazanç ~%15). **Gerekçe (kullanıcı):** mermi ömrü ileride eklenecek özellikler
ya da yeni oyun modları yüzünden uzayabilir; bant bütçesi kısa mermi ömrüne dayanmamalı, bu kollar ileride
pay olarak kalmalı.

## Bant iyileştirmesi: tek tick paketi (11.12.2026)

Mermi olayları (atış, sekme, sürüklenme) ve sahibe giden kafa durumu ayrı RPC'ler yerine her tick'te giden
kafa paketine katıldı (istemci başına tek güvenilmez mesaj). Konum santimetre, hız cm/sn olarak 16 bit;
olay zamanı tick'e göre ms (16 bit). Olay 18 bayt (önce RPC başlığıyla ~47). Her olay art arda iki pakette
gider; garantili teslim kalktı. Ömrü dolan mermi için bitiş olayı gitmez (istemci ömrü bilir); yalnız
sekme sınırıyla biten mermi bitiş olayı alır. İki kopyası da kaybolan atış, ilk sekme olayından kurulur.

| Ölçüm (4 oyuncu + 16 bot, tick 30) | Önce | Sonra, ağ koşulu yok | Sonra, 150 ms / %3 |
|---|---|---|---|
| Toplam bant / istemci (ort. / en çok) | 98 / 113 kbps | 76 / 89 kbps | 77 / 90 kbps |
| Mermi sapması ort. / en çok | 0,51–0,68 / 7–13 m | 0,52 / 3–8 m | 0,56–0,60 / 7–19 m |
| Geç düzeltme (150 ms) | 706 | – | 61 |
| Girdi onayı ort. | 76–79 ms (yerel) | 53–67 ms | 260–273 ms |
| Tahmin düzeltmesi | %5–6 | %4–5 | %5–6 |

Paket içeriği (ölçülen, istemci başına, 67 kbps yük): kafalar 27, sekme ve sürüklenme olayları 25
(iki kopya), atış 8,4, sahip durumu 3,8, bitiş 1,8, başlık 0,7 kbps. Kalan ~9 kbps NGO/UTP başlıkları ve
ağ değişkenleri. Ortalama paket 278 bayt; bütçe aşımı (olay ertelemesi) olmadı.

"Yeniden kurulan mermi" (≈ 25–34 / koşu) çoğunlukla istemci bağlanmadan önce atılmış, hâlâ uçan mermiler.

**Değerlendirme:** ortalama 76 kbps, hedef 64'ün ~12 kbps üstünde; tepe 128 hedefinin altında.
Sıradaki kodlama adımları: kafa konumlarını son tam konuma göre fark olarak göndermek (tahmini −10 kbps),
olay zamanını 1 bayta indirmek ve sekme olayında konumu çarpma noktasına göre daha kısa kodlamak.

## Bant iyileştirmesi 2: bit düzeyinde kodlama (11.12.2026)

- **Kafa:** slot 5 bit, x ve z 13'er bit (cm, ±40,95 m), zeminde bayrağı 1 bit; zemindeki kafanın yüksekliği
  gönderilmez (4 bayt, önce 7).
- **Mermi olayı:** tür/ağır/çarpma türü 5 bit, id 16, zaman 8 bit (2 ms birim), slot ya da sıra 8, konum 3×14 bit
  (cm, ±81,9 m), hız 3×11 bit (5 cm/sn, ±51 m/sn) → 14 bayt (önce 18).
- **Sahip durumu:** aynı konum/hız kodlaması.

| Ölçüm (4 oyuncu + 16 bot, tick 30) | Önce (tek paket) | Sonra, ağ koşulu yok | Sonra, 150 ms / %3 |
|---|---|---|---|
| Toplam bant / istemci (ort. / en çok) | 76 / 89 kbps | **57 / 63 kbps** | **57 / 64 kbps** |
| Yük: kafalar / sekme / atış / sahip | 27 / 25 / 8,4 / 3,8 | 16,6 / 19,2 / 6,5 / 3,1 | 16,7 / 19,9 / 6,7 / 3,1 |
| Ortalama paket | 278 B | 198 B | 202 B |
| Mermi sapması ort. / en çok | 0,52 / 3–8 m | 0,51 / 3–8 m | 0,54–0,59 / 8–42 m |
| Tahmin hatası ort. / düzeltme | 2–3 cm / %4–5 | 2–4 cm / %4–5 | 2–3 cm / %5–7 |

**Sonuç:** YGD GNL-NFR-070 (ortalama ≤ 64, tepe ≤ 128 kbps) 30 Hz'de, oyun ayarlarına dokunmadan karşılandı.
Kodlama hassasiyeti ölçülebilir bir kayıp getirmedi. 150 ms / %3'te bir istemcide tek 42 m'lik uç sapma:
olayın iki kopyasının birden kaybolduğu durum (≈ %0,1); önceki koşuda da 19 m görülmüştü. İzlenecek; gerekirse
sekme olaylarına üçüncü kopya ya da onay tabanlı yeniden gönderim (girdi paketine ack eklenerek).

## Şarjör (YGD MHM-FR-050…070, 11.12.2026)

Mühimmat türü başına şarjör kapasitesi, ardışık atışlar arası en kısa süre ve doldurma süresi (`AmmoConfig`;
ilk değerler AK-015 önerisi: temel 6 / 250 ms / 1,5 sn, ağır 1 / – / 2 sn). Kurallar sunucuda uygulanır; şarjör
boşalınca doldurma kendiliğinden başlar, yeniden doğan kafa dolu şarjörle başlar. Ağır istenip maç hakkı
bittiyse temel atılır; ağır doldurulurken atış yapılmaz. Şarjör durumu yalnız sahibine, yalnız değişince
gider (sahip okumalı ağ değişkeni; botlarınki hiç gitmez). Göstergede dolu/boş kutucuklar ve doldurma çubuğu.
Değerler sunucuya `-ammo0` / `-ammo1` ile verilebilir; ileride Nakama'dan sürümlü okunacak.

Oyun testi (11.12.2026): temel mühimmatta 8 atış / 200 ms uygun bulundu, varsayılan bu oldu (doldurma 2 sn,
testte kullanılan değer). Gösterge kutucuklardan halkaya çevrildi: mühimmat başına halka, dolu dilimler kalan
atışları gösterir, ortada kalan sayı yazar; doldurulurken sarı yay dolar ve ortada kalan saniye yazar.
Şarjör kuralı botlar dahil tüm kafalara sunucuda uygulanır. 20 kafayla oyuncu çok fazla mermiye maruz kaldığı
için `-teamSize` eklendi; `tools/oyna.sh` varsayılanı takım başına 4 (ölçümler 10 ile). Doldurma süresi ve
ağır mühimmat değerleri henüz oyunla denenmedi (AK-015 açık).

Silah seçimi (11.12.2026): girdi bayrağının 1–3. bitleri seçili mühimmat indeksini taşır (en çok 8 tür; eski
"ağır" biti 1 numaralı türle aynı, paket boyu değişmedi). Sunucu yalnız seçili türle ateş eder; seçili tür boşsa,
dolduruluyorsa ya da ağır hakkı bittiyse atış olmaz, başka türe kendiliğinden geçilmez. Seçim istemcide:
1/2, Q, sağ tık, takip kamerasında tekerlek, göstergedeki mühimmat düğmesine tık (oradaki tık ateş sayılmaz). Takip
kamerasında nişangahın altında seçili tür ve kalan atış yazar. 4 istemcili koşu: bant yükü 52 kbps, hata yok.
Oyun testinden sonra gösterge sadeleştirildi: yalnız seçili mühimmatın şarjörü tek halkada görünür, seçim
değişince halka o mühimmata geçer; solunda tıklanabilir mühimmat düğmeleri (seçili sarı, ağırda kalan hak).

Kaydırmalı seçici (11.12.2026): 3. ve 4. mühimmat olarak Orta (6 / 300 ms / 2,2 sn) ve Gelişmiş (4 / 450 ms /
2,6 sn) eklendi; Ağır 4. sıraya geçti. İkisi yer tutucu: mermi davranışı temelle aynı, YGD'de tanımlanınca
ayrışacak. Düğmeler yerine kaydırmalı seçici: ortada seçili şarjör, yanlarda önceki/sonraki küçük ve soluk,
altta sıra noktaları; sürükleyince (mobilde parmakla) kısa kayma animasyonuyla geçer. Şarjör durumu 4 türe
genişledi (yalnız sahibine, değişince; 40 bayt). 4 istemcili koşu: yük 52 kbps, hata yok.

Mermi davranışı türe bağlandı (11.12.2026, Orta/Gelişmiş değerleri uydurma, ayrıntılı mühimmat çalışması
yapılacak): `AmmoType` hız çarpanı, hasar, kütle çarpanı, en çok sekme ve renk taşır.

| Tür | Şarjör | Aralık | Doldurma | Hız | Hasar | Kütle | Sekme | Renk |
|---|---|---|---|---|---|---|---|---|
| Temel | 8 | 200 ms | 2 sn | ×1 | 20 | ×1 | 3 | beyaz |
| Orta | 6 | 300 ms | 2,2 sn | ×1,15 | 26 | ×1,5 | 3 | yeşil |
| Gelişmiş | 4 | 450 ms | 2,6 sn | ×1,3 | 30 | ×2 | 4 | mavi |
| Ağır | 1 | – | 2 sn | ×0,7 | 35 | ×3 | 3 | turuncu |

Mermi olaylarında 1 bitlik "ağır" yerine 2 bitlik mühimmat türü gider (istemci kütleyi ve rengi bilir);
olay 113 bit. 4 istemci Gelişmiş atarken: yük 54 kbps, mermi sapması ort. 0,4–0,7 m (önceki koşuyla aynı),
5 m üstü sapma 2 kez (en çok 8,8 m; 0 gecikmede daha önce de 3–8 m görülüyordu), hata yok.

Ölçüm (4 oyuncu + 16 bot, 30 Hz, ağ koşulu yok): bant ort. 60 / en çok 76 kbps (önce 57 / 63). Artış şarjörün
kendisinden değil atış hızından: 6 × 250 ms + 1,5 sn doldurma ≈ 2,2 atış/sn (eski 0,5 sn bekleme = 2 atış/sn);
aynı anda en çok 87 mermi. 2.357 atış yapıldı, şarjör kuralı ~28.000 isteği reddetti (basılı tutulan ateş her
adımda istek sayılır). Mermi sapması değişmedi (ort. 0,51 m).

## Mobil kontroller (11.12.2026)

`TouchControls`: her parmağa dokunduğu yere göre görev verilir — sol kısım yüzen sanal çubuk (yarıçap 70),
ATEŞ düğmesi (basılıyken sürükleme nişanı da döndürür), mühimmat seçicisi (36 px kaydırma = bir tür; yandaki
halkaya dokunma o tür), kamera düğmesi, sağ kısmın geri kalanı bakış (0,35°/px) ve atış açısı (0,2°/px).
Dokunuşların fare tıkı sayılması kapatıldı (ateş yalnız düğmeden). Gösterge çentikli ekranlar için güvenli alanın
içine çizilir. Telefonda takip kamerası ve 60 FPS; bağlantı ekranı büyütüldü, son sunucu adresi hatırlanır.
iOS: `PrototypeBuilder.BuildIOS` (yalnız yatay, iOS 15+, yerel ağ izni açıklaması), `tools/sunucu.sh`.
Doğrulama: masaüstünde `-touch` ile gösterge ekran görüntüsü; yerel ağ adresinden (Wi-Fi IP) bağlantı ve
oyun koşusu (bağlantı 0,4 sn, tahmin hatası ort. 1,8 cm).

iOS Simülatöründe deneme (14.12.2026, Xcode 26.5, iPhone 17 / iOS 26.5): uygulama yatay açıldı, bağlantı
ekranından Mac'teki sunucuya bağlandı. Dokunuşlar simülatör aracıyla verildi:
- ATEŞ düğmesi basılı 1,1 sn → Gelişmiş şarjörü 4'ten 1'e (450 ms aralıkla 3 atış).
- Seçicide kaydırma → tür değişti; kısa kaydırma iki tür atladığı için ilk geçiş 30, sonrakiler +90 gösterge
  pikseline çıkarıldı.
- Sağ tarafta sürükleme → görüş döndü. Kamera düğmesi → yukarıdan görünüm.
- Hareket çubuğu 7 sn ileri → sunucuda kafa z 9,8 → 29,5 m (öncesinde yerinde).
Bulunan hata: halka göstergesi ekran yüksekliği 720 değilken dağılıyordu (`GUIUtility.RotateAroundPivot` ölçekli
matriste merkezi ölçeksiz alıyor); döndürme matrisi elle kuruldu, 1600×900 masaüstünde ve simülatörde doğrulandı.
Bilinen: oyuncu, bottan devraldığı kafanın vuruş sayısını, ağır hakkını ve şarjörünü de devralıyor.

Sakin botlar (14.12.2026): telefonda çok fazla mermiye maruz kalındığı için `BotBrain.Level` eklendi. Kolay:
hedef değişince 0,5–1 sn tepki, 0,5–1 sn seriler ve aralarında 1,5–3 sn ara, menzil 14 m (zorda 18), nişan
sapması 0,15–0,35 (zorda 0,05–0,2), ağır olasılığı %2. Takım başına 4 kafa, yalnız botlar, 50 sn: zor 684 atış,
sahada ort. 31 / en çok 50 mermi; kolay 319 atış, ort. 17 / en çok 23 mermi. Oyun betikleri kolayı, ölçüm
betikleri zoru kullanır. Mermi boyu (1 m çap) ve alan (60 m; konum kodlaması ±41 m) şimdilik değişmedi.

## Savaş alanları, hızlanma ve dürbün (YGD v0.10, 14.12.2026)

Telefon testinde alan dar ve mermi yoğun bulundu; kullanıcı daha büyük alan, sabit yerleşimli harita seçimi,
ileri tutunca hızlanma ve dürbün gibi nişan istedi (YGD OYN-FR-060…080, KRK-FR-060, KNT-FR-040; AK-016…018).

- **Haritalar** (`Maps.cs`): arena artık sahnede değil, çalışma anında harita tanımından kurulur
  (`ArenaBuilder`). Küçük Meydan 60 m / 14 engel / 2 rampa, Orta Vadi 90 m / 30 / 4 (varsayılan),
  Büyük Ova 120 m / 52 / 6; her haritanın tohumu sabit, zemin bölgeleri haritaya göre döner, doğuş bölgeleri
  engelsiz. Sunucu `-map`; harita kimliği bağlanan istemciye güvenilir `kh.map` mesajıyla gider. Oyuncu bağlantı
  ekranında (ya da `-map`) seçer; istek kontrol isteğiyle gelir, sunucuda başka oyuncu yoksa maç o haritada baştan
  başlar (skorlar sıfırlanır, kafalar doğuşa).
- **Kodlama:** kafa x/z 13 → 14 bit (±81,9 m); kafa başına ≤ 50 bit.
- **Hızlanma** (`Movement.VelocityChange`, sunucu ve tahmin aynı formül): seyir 7 m/sn'ye ulaşıldıktan sonra
  aynı yönde tam basılı tutuldukça 3 m/sn² ile 12 m/sn'ye kadar; yan hız ve yön değişimi 25 m/sn² ile düzeltilir,
  ayrı sayaç yok (durum hızdan okunur). Fizik sönümü (0,5) hesapta telafi edilir.
- **Dürbün** (`Scope.cs`): sağ tık basılı / dokunmatikte düğme. Kamera kafanın gözüne geçer, görüş açısı
  yakınlaşmaya göre daralır (Gelişmiş 4×, diğerleri 2×), bakış hassasiyeti aynı oranda azalır, hareket %60.
  Nişangâh: dairesel görüş, ince artı ve kalın kenar direkleri, 30 pikselde bir mil noktası, kırmızı merkez,
  altta yakınlaşma / mesafe / şarjör; rakip kafaya nişanda kırmızı.

Ölçüm (tick 30, ağ koşulu yok, takım başına 10 zor bot + 4 otomatik istemci, Büyük Ova): 44,3 kbps/istemci,
paket ort. 185 B; kendi kafa tahmin hatası ort. 2,6 cm; mermi hatası ort. 0,55 m, en çok 6,1 m; istisna yok.
Harita isteği: sunucu Orta Vadi ile açıldı, istemci `-map kucuk` istedi → maç Küçük Meydan'da yeniden başladı,
istemci de aynı haritayı kurdu. Sunucuda en hızlı kafa 13–16 m/sn (12 m/sn sınırına mermi itmesi eklenir).

iOS Simülatöründe: bağlantı ekranında harita seçimi, Büyük Ova'ya bağlanma, dürbün düğmesi (2×, mesafe ve şarjör)
doğrulandı. Bulunan hata: arena çalışma anında kurulunca sahnede `BoxCollider` kalmadığı için iOS kod budaması
sınıfı silmiş, istemcide engellerin çarpıştırıcısı yoktu; `Assets/link.xml` ile korunuyor.

Telefon geri bildirimi: dürbünde açı verince görüş de kalkıyor, hedef görüşten çıktığı için açılı atış
yapılamıyordu. Düzeltme: dürbünde görüş düz kalır (2° aşağı), dikey sürükleme yalnız atış açısını değiştirir;
merminin ilk çarpacağı yer (aynı yön, hız ve yerçekimiyle istemcide hesaplanır, `Scope.PredictImpact`) nişangâhta
turuncu halka ve mesafeyle işaretlenir, rakip kafaya denk gelirse kırmızı. Simülatörde: açı 40°'de görüş düz
kaldı, düşüş işareti 42 m'de.

Derleme hatası (16.12.2026): `ArenaBuilder` bileşeni `Maps.cs` içindeydi; Unity bileşen dosyasının adını sınıf
adıyla eşleştirir. Önbellek sıcakken çalıştı, yeniden başlatmadan sonra sahnede betik "kayıp" göründü ve `level0`
bozuk çıktı (Mac ve iOS uygulaması açılışta kapanıyordu). Sınıf `ArenaBuilder.cs`'e taşındı.

## Karakter yüzü, tavuk teması ve reklam panoları (YGD v0.11, 16.12.2026)

Kullanıcı karakterlerin seçilebilir, esprili yüzleri olmasını; oyunun bir de tavuk sürümünü (mermiler yumurta,
çarpınca kırılıp içi saçılsın) ve engel/duvarlarda reklam alanlarını istedi (YGD KRK-FR-070/080, FZK-FR-080,
OYN-FR-090; AK-019…021).

- **Yüz** (`Appearance.cs`, `FaceBuilder.cs`, `FaceAnimator.cs`): 7 göz, 6 burun, 7 ağız, 6 aksesuar; seçim tek
  `ushort` (parça başına 4 bit) olarak `Head.Look` ağ değişkeninde. İstemci seçimini kontrol isteğiyle yollar,
  botlara sunucu rastgele verir. Parçalar istemcide basit şekillerden kurulur, çarpıştırıcıları yoktur (isabet
  küresi aynı). Oynak göz bebekleri ve antenler kafanın ivmesiyle sallanır, pervane hızla döner. Kendi kafası
  dürbündeyken yüz parçaları gizlenir. Bağlantı ekranında seçim ve dönen önizleme.
- **Tavuk teması** (`Theme`): maçın teması harita mesajında (`kh.map`, artık 2 bayt) gider. Tavuk: gaga, gıdı,
  ibik (aksesuar yoksa), kanatlar (atışta ve hızlı koşarken çırpar), kuyruk ve ayaklar; göz ve aksesuar seçimi
  korunur. Sunucuda yumurta kafa / engel / duvar / yumurta çarpmasında hemen biter (hasar ve itme uygulanır,
  sekme yok); zeminde yuvarlanır. İstemcide mermi küresi yerine uçuş yönüne dönen yumurta görünür; bitişte
  `EggSplat`: kabuk parçaları ve sarı damlalar saçılır, sarısı ve akı yere yayılıp 5 sn kalır; bir kafanın dibinde
  kırıldıysa sarısı 3 sn o kafanın üstünde aşağı akar.
- **Reklam panoları** (`ArenaBuilder.Billboard`): dış duvarların iç yüzünde 20 m arayla, geniş/yüksek engellerin
  üçte birinde; çerçeve + zemin + yazı, çarpıştırıcısız, yalnız istemcide. Yer tutucu metinler (gerçek marka yok).
  Panolar ayrı tohumla yerleşir, harita yerleşimi değişmedi.

Ölçüm (tavuk teması, Küçük Meydan, takım başına 4 zor bot + 2 otomatik istemci, 35 sn): 761 atış; istemci başına
mermi düzeltmesi 2 (yumurta sekmediği için düzeltme yalnız sürüklenmede gider); istisna yok. Tema ve harita isteği maçta
başka oyuncu varken reddedildi; yüz seçimi sunucuya ulaştı.
iOS Simülatöründe: bağlantı ekranında yüz seçimi ve dönen önizleme (kafa ve tavuk), "Tavuk" ile bağlanınca sunucu
temayı değiştirdi; oyunda tavuklar, uçan yumurtalar, kabuk parçaları, yerde sarı/ak birikintisi, kafada sarı ve
duvar/engel panolarının yazıları görüldü.

## Zıplama, ses efektleri ve uygulama simgesi (YGD v0.12, 16.12.2026)

Kullanıcı atış ve çarpma sesleri, karakter için zıplama ve uygulamanın telefonda bir simgesi olmasını istedi
(YGD GNL-FR-050/060, KRK-FR-090, KNT-FR-050; AK-022…023).

- **Zıplama:** girdi bayrağının 4. biti (`InputFrame.Jump`, paket boyu değişmedi). Sunucu, kafa bir şeyin üstündeyse
  (zemin, rampa, engel, kafa; `Movement.Grounded`: kafadan biraz küçük küre kısa mesafe aşağı süpürülür, yan duvar
  sayılmaz) ve düşey hız 1 m/sn'den küçükse 1,4 m yüksekliğe yetecek kalkış hızını verir; iki zıplama arası 0,3 sn.
  Havada yön kontrolü tam. İstemci tahmini artık yüksekliği de hesaplar (yerçekimi, zemin düzlemi, engel üstü,
  inişte sekme); sunucuyla yükseklik farkı 0,3 m'yi aşarsa da uzlaştırır ve bunu ayrı sayar. Kısa dokunuş 6 fizik
  adımı boyunca istenir (sunucu yerde gördüğü ilk adımda uygular). Dokunmatikte mühimmat seçicinin solunda
  "ZIPLA" düğmesi (basılı tutunca her inişte yeniden), klavyede boşluk. Botlar 2–5 sn'de bir (Kolay 4–9 sn) ve
  engele takılınca zıplar.
- **Sesler** (`SoundFx`): ses dosyası yok, her ses ilk kullanımda kodla üretilir. Atış "pof" (ağırda derin "gümp",
  tavukta gıdaklama), kafaya "bonk", engel/duvara "tok", mermiye "tık", yumurtada çatırtı + "şlap", zıplamada
  "boing", kendi hasarında boğuk darbe. Çarpma sesleri sunucunun zaman damgalı sekme/bitiş olaylarıyla gösterim
  saatinde, görselle aynı anda çalar. Sesler konumdan duyulur; dinleyici kendi kafasının yerinde. Menüde
  "Ses: Açık/Kapalı" (kaydedilir), masaüstünde M. Sunucu ve ölçüm istemcileri (batchmode) sessiz.
- **Simge** (`Editor/IconMaker.cs`): oyunun kendi kafa karakterlerinden 1024×1024 PNG
  (`Assets/Art/AppIcon.png`): kırmızı ve mavi kafa kafa kafaya, arkada turuncu geçiş, çarpışmada sarı yıldız.
  Grafik aygıtıyla bir kez üretilir (`-executeMethod Knockheads.EditorTools.IconMaker.Make`, `-nographics`
  olmadan); derlemeler onu varsayılan simge yapar, Unity iOS boyutlarını kendisi üretir.

Ölçüm (Küçük Meydan, takım başına 4 zor bot + 2 otomatik istemci, biri 40 ms RTT; 60 sn; otopilot ara sıra zıplar):
sunucuda 123 zıplama; istemci tahmini düzeltme %3,1 ve %3,8 (önceki ölçümler %4–5), yükseklik düzeltmesi 0
(istemcideki 7 ve 11 zıplamanın tümü sunucuyla aynı); istisna yok. iOS Simülatöründe: menüde ses düğmesi,
oyunda ZIPLA düğmesi; basılı tutunca tavuk zıplıyor (gölgesinden ayrılıyor). Simge uygulama paketinde.
Sesler simülatörde dinlenmedi; telefonda denenecek.

## Değerlendirme

1. **Sunucu CPU'su sorun değil.** 20 kafa ve 40–50 mermiyle sunucu bir çekirdeğin
   %7–11'ini kullanıyor; kare süresi 30 Hz hedefinde (33,3 ms) sabit. Tepe değerler
   tek seferlik (maç başı, makinedeki diğer süreçler). Bellek ölçülmedi.
2. **İstemci sayısı istemci başına bandı değiştirmiyor** (219 → 214 kbps). Toplam
   sunucu çıkışı istemci sayısıyla doğrusal artar.
3. **Üç optimizasyonla bant üçte bire indi:**

   | | 30 Hz | 20 Hz |
   |---|---|---|
   | Başlangıç (NetworkObject mermi + NetworkTransform) | 219 kbps | 156 kbps |
   | Mermi olay olarak | 116 | 95 |
   | + kafa paketi | 85 | 76 |
   | + zemin sekmesi atlanır | **76** | **66** |

   20 Hz'de 10 dakikalık maç istemci başına ≈ 5 MB (başlangıçta 16 MB).
4. **Kalan ≈ 65–75 kbps'nin dağılımı (tahmin):** kafa paketi ≈ 17–26 kbps; atış
   olayları (≈ 40 atış/sn) ve kalan sekme düzeltmeleri; Hp/Alive NetworkVariable
   güncellemeleri; NGO mesaj başlıkları ve zaman senkronu. Mesaj türüne göre ayrıştırma
   ölçülmedi.

**Sonuç:** NGO, özel kafa paketi ve olay tabanlı mermiyle 20 oyunculu maç için hem
sunucu yükü hem bant açısından uygun. Önerilen hedefe (ortalama ≤ 64 kbps, tepe
≤ 128 kbps) 20 Hz'de neredeyse ulaşıldı. Gecikmeli ağda kafa hareketi sağlam. TAK-012 ile
mermi sapmasının uç değerleri 13–15 m'ye indi ve bağlantı yeniden denemesi gerçek koşulda çalıştı;
~0,45 m'lik ortalama sapma kaldı. AK-004'ün kapanması için girdi gönderen istemciyle kontrol hissi
testi ve gerçek ortam (Linux, OVH, mobil ağ) ölçümü kaldı.

## Ses ayrımı ve basılı tutunca yükselen zıplama (YGD v0.13, 16.12.2026)

Telefonda deneme sonrası istek: atış, vurulma ve zıplama sesleri ayrı olsun; can kaybında tavukla ilgili bir ses;
daha yüksek zıplama, basılı tutunca daha yükseğe (sınırlı).

- Sesler: atış sapan "fiyuv" (tiz lastik tıngırtısı + hava sesi), vurulma "bonk", zıplama "boing", can kaybı tavuk
  gıdaklaması "gıt-gıt-gıdaaak" (her kafada; kendinde 0,8, başkasında 0,5 ses; elenmede daha kalın). Yumurta atışı
  gıdaklama yerine "plop". `SoundFx.Samples` örnekleri verir; `SoundExport.Export` WAV yazar.
- Zıplama: kalkış hızı 1,9 m'den (sönümsüz) hesaplanır; sönümle kısa basış ≈1,5 m (önceki "1,4 m" sönümle gerçekte
  ≈1,1 m'ydi). Basılı tutuldukça ve kafa yükseldikçe en çok 0,3 sn 11 m/sn² ek yukarı ivme: en çok ≈2,9 m.
  Bırakınca biter; havada yeniden basmak etkisiz. Sunucu ve istemci tahmini aynı `Movement.JumpStep` ve
  `JumpState` (bekleme + kalan basılı adım) kullanır; tahmin geçmişinde durum saklanır.
- Dokunuş mandalı yerel zıplama olunca bırakılır; sonrası gerçekten basılı tutmadır (kısa dokunuş alçak kalır).
- Dış duvarlar 3 m, engeller 2,8 m'ye kadar: engelden zıplayan duvarı aşabiliyordu. Duvarların üstüne 3–13 m
  görünmez sınır (katman 11) eklendi; sunucu mermisi (katman 9) ve istemci mermisi (katman 8) çarpmaz; dürbün ve
  nişan ışınları saymaz.
- Ölçüm (60 sn, küçük harita, 4'er kişi zor bot, 2 otopilot istemci biri 20 ms gecikmeli): düzeltme %2,4 ve %2,3,
  yükseklik düzeltmesi 2 ve 3 (≈1.400 durumda), sunucuda 118 zıplama, `max_abs_xz` 29,8 (alan yarısı 30: taşma yok),
  hata yok. `jump_rise_max` 5,8 m: çarpışma/itme kaynaklı en yüksek, saf zıplama değil.

## Çevre teması: şehir, köy, çiftlik (YGD v0.16, 17.12.2026)

Engellerin ve dış duvarların görünüşü haritaya göre (OYN-FR-100). Yalnız grafikli istemcide kurulur; sunucu ve ölçüm
istemcileri etkilenmez. Engelin kutu çarpıştırıcısı ve yerleşimi aynıdır; görünüş kutuya sığar (çatılı yapılarda kutu
gizlenir, duvar ayrı parça, 0,35 m'lik sığ beşik çatı mahyası kutunun üstünde). Seçimler ayrı tohumla (Seed+2).

| Harita | Yüksek engel (≥ 2 m) | Alçak engel | Dış duvar |
|---|---|---|---|
| Küçük Meydan | Bina (pencere, kapı, üst kuşak) | Konteyner (≥ 3 m) / şeritli beton blok | Beton, dikmeler, kapak |
| Orta Vadi | Kiremit çatılı ev | Taş duvar / odun yığını | Taş, alt kuşak, kapak |
| Büyük Ova | Kırmızı ahır (X kapı) | Saman yığını / sandık | Tahta çit, dikmeler |

![Şehir](img/tema_kucuk_1_engel.jpg)
![Köy](img/tema_orta_3_engel.jpg)
![Çiftlik](img/tema_buyuk_2_engel.jpg)

- Panolu yüze pencere, kapı ve süs konmaz; duvar dikmeleri panolara denk gelmez.
- Bulunan hata: pano yazısı (TextMesh) yerleşik yazı malzemesiyle derinliğe bakmadan çiziliyor, engellerin içinden ters
  görünüyordu. `Resources/Shaders/TextDepth.shader` derinlik sınar. Proje yerleşik çizim hattındadır (URP varlığı
  yok): gölgelendiriciye URP etiketi konursa hiç çizilmez.
- FaceBuilder.Mat önbelleği silinmiş malzemeyi döndürmez (sahne değişiminde pembe görünüyordu).
- Parçalar `Scenery` altında toplanıp statik birleştirilir. Telefonda başarım ölçülmeli (Büyük Ova en kalabalık).
- Görsel denetim: `ScenePreview.Capture` her harita için genel, 4 engel ve duvar resmi çeker.

## Öneriler (sıradaki tur)

1. **Kalan mermi sapması:** zemin sekmelerini de göndermek (≈ +10 kbps) ya da istemcide
   zemin sekmesini sunucuyla aynı fizik adımı anına hizalamak; düzeltmeyi anında atlamak
   yerine ~100 ms'de yumuşatmak.
2. **Bağlantı takılmasının nedeni:** yeniden deneme çalışıyor; ilk denemenin neden
   takıldığı (el sıkışma mesajı kaybı) ayrıca incelenmeli.
3. **Sunucu kare hızı = tick hızının katı** (20 Hz tick için 60 ya da 20 kare/sn).
4. **İnsanla kontrol hissi testi:** grafik istemciyle (Mac ya da Android) gerçek girdi; tick 20 / 30
   kararı (ADR-008) ve dönmesiz/sürtünmesiz hareket modelinin onayı. Sahibe giden durum mesajının
   sıkıştırılması (santimetre konum, tick hızında) ve kendi atışında merminin hemen gösterilmesi.
5. **Kafa paketinde sunucu zamanı:** ara değer şu an alış zamanını kullanıyor; test
   edilen koşullarda yeterli çıktı, gerçek mobil ağda yeniden bakılmalı.
6. **Mesaj türüne göre bant ölçümü** ve atış olayındaki vektörlerin sıkıştırılması.
7. **Gerçek ortam:** Linux Dedicated Server derlemesi, OVH'de küçük bir düğümde
   (TAK-002), istemciler gerçek mobil ağda.
8. **Hedef koymak:** YGD'ye istemci başına bant hedefi eklenmesini öneriyorum
   (öneri: ortalama ≤ 64 kbps, tepe ≤ 128 kbps).

## Bilinen sınırlar

- Girdiyi insan değil otopilot üretiyor; kontrol hissi ölçülmedi.
- Sunucu macOS'ta; üretimde Linux olacak.
- Ağ koşulu yazılımla benzetildi (aynı makinede); gerçek mobil ağda (hücresel, Wi-Fi geçişi) test edilmedi.
- Geliştirme derlemesi, sürüm derlemesinden biraz daha yavaş; CPU değerleri benzer çıktı.
- Bot zekâsı basit; zorluk seviyeleri yok.

## Yeniden çalıştırma

```bash
# Sahne, prefab ve Mac derlemesi (Intel x64)
/Applications/Unity/Hub/Editor/6000.6.12f1/Unity.app/Contents/MacOS/Unity -batchmode -nographics -quit \
  -projectPath unity -executeMethod Knockheads.EditorTools.PrototypeBuilder.BuildAll -logFile -
```

```bash
# Sunucu (ayrı terminalde)
unity/Builds/Mac/Knockheads.app/Contents/MacOS/Knockheads -batchmode -nographics -server -tick 30 -duration 75 -metrics olcum.csv -logFile sunucu.log
```

```bash
# İstemci (her biri için); tick sunucuyla aynı olmalı, yoksa NGO bağlantıyı reddeder
unity/Builds/Mac/Knockheads.app/Contents/MacOS/Knockheads -batchmode -nographics -client -tick 30 -duration 65 -logFile istemci1.log
```

Gecikmeli ağ için sunucuya ve istemcilere aynı `-latency 150 -jitter 20 -loss 3` argümanlarını ekleyin
(yalnız geliştirme derlemesinde çalışır). Görsel izlemek için istemciyi `-batchmode -nographics` olmadan başlatın.
