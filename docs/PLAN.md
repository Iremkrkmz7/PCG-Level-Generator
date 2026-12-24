# Yol Haritası

Hedef döngü: **iste → üret → bot ile oynat → ölç → hedefe uymuyorsa yeniden üret.**
Her aşamanın sonunda portföy için bir ekran/GIF çıkmalı.

---

## Aşama 0 — Kurulum ve v1 temizliği
- [x] Tüm Unity projesini repoya koy (Assets, Packages, ProjectSettings) + Unity `.gitignore`.
- [x] AI Navigation paketi (`com.unity.ai.navigation`) — 2.0.14 zaten kurulu.
- [x] Eski `LevelGenerator.cs` / `LevelData.cs` kaldır; `Assets/Scripts` v2 dosyalarını yerleştir. *(kök `Coin.cs`/`Player.cs` de silindi, `NPC.cs` Game/ altına taşındı)*
- [x] Sahne kurulumu: `Dungeon` objesi (DungeonBuilder + NavMeshSurface), `GameManager` (LevelManager), prefablar (floor, wall, exit, coin, enemy). *(tek tık: Tools > PCG > Sahneyi Kur; elle rehber: `docs/SAHNE-KURULUMU.md`)*
- [x] Play → harita oluşuyor, oyuncu Start odasında, 4 level sırayla yükleniyor.
      *(Console'dan doğrulandı: 4 ardışık `valid=True`. Ölçülen ilerleme —
      harita 64→72→80→88, oda 12→14→16→18, düşman 18→24→38→53.
      `LevelManager.ConfigForLevel` her level'da MaxRooms +2, Width/Height +8,
      EnemyBase +0.3, EnemyPerDifficulty +0.5 yapıyor.)*
- [ ] Oynanış doğrulaması eksik: tıkla-yürü, coin toplama, Game Over akışı
      el ile teyit edilmedi — oyuncu başlangıçta ölüyor (aşağıdaki bilinen sorun).

**Kabul:** Play'de 4 level oynanabiliyor; Console'da seed + metrikler.

**Ortam (doğrulandı 2026-12-02):** Unity 6000.3.25f1 · `com.unity.ai.navigation` 2.0.14 ·
Active Input Handling = Both (eski `Input` API'si kullanan `Player.cs` için gerekli) ·
Core testleri: determinizm OK, çeşitlilik OK, 1000 seed'de invalid=0 (avg 0.59 ms).
**Eksik:** `Player.cs` — v1 geçmişinde var: `git show db644d5:Player.cs`.

## Aşama 1 — Temeli tamamla (Seviye 1)
- [x] `Tools/CoreTests` → Unity EditMode testleri (determinizm, çeşitlilik, 1000 seed batch
      invalid=0, Start ≠ Boss). `Assets/Tests/EditMode`, Test Runner'da 4/4 yeşil.
      `Tools/CoreTests/Program.cs` Unity'siz hızlı kontrol için duruyor.
      `PCG.Core.asmdef` → `noEngineReferences: true`: Core'da `using UnityEngine`
      artık derleme hatası, sadece kural değil.
- [x] Delaunay üçgenleme (Bowyer–Watson) → MST bunun üstünden; döngü kenarları Delaunay'den.
      Ölçüm (500 seed): 40 birimden uzun kenar %3.7 → %1.7, koridor hücresi 159 → 130.
- [~] Opsiyonel: TinyKeep tarzı oda ayrıştırma — **yapılmadı, bilinçli atlandı.** Mevcut
      reddetme yöntemi (RoomPadding ile çakışan odayı ele) 1000 seed'de sorunsuz çalışıyor;
      alternatif yerleştirici portföye yeni bir şey katmıyor. Gerekirse Aşama 4'te
      `IRoomPlacer` arayüzüyle geri gelebilir.
- [x] Koridorları A* ile aç. `CorridorPathfinder`: maliyet modeli yolu belirliyor —
      mevcut koridor ucuz, koridora bitişik boş hücre pahalı, yabancı oda çok pahalı.
      Ölçüm (500 seed): paralel çift 1.6 → 0.1, koridor hücresi 130 → 97, ort. 2.49 ms (bütçe 5).
      Not: kavşak 3.9 → 0.3; MST komşu çiftleri bağladığı için yolların kesişme fırsatı az,
      yeniden kullanım Aşama 2'de görev grafı kenar sayısını artırınca anlam kazanacak.
- [x] **Aşama görselleştirici:** `GeneratorConfig.CaptureSteps` açıkken 8 adımın anlık
      görüntüsü saklanır (Odalar → Delaunay → MST → Döngüler → Koridorlar → Oda tipleri
      → Duvarlar → Yerleşim). F1 panelinde sağ üstte harita, altında Geri / Oynat / İleri.
      Çizim `DungeonMapTexture` ile Texture2D üzerine: aynı kod 1.6'daki PNG dışa
      aktarımını da besleyecek. Yakalama kapalıyken maliyet ölçüm gürültüsünün altında
      (uzun ısınma + sıra değiştirilerek kontrollü ölçüldü: ikisi de ~2.6 ms).
      Slider yerine Geri/İleri butonu: 8 ayrık adımda daha kullanışlı ve koddan kurulan
      uGUI Slider'ın sessiz hata riski yok.
- [x] **Debug UI:** F1 paneli — seed kutusu, "Kutudaki seed'i uygula" / "Rastgele seed",
      DungeonMetrics'in tamamı + üretim ms, yeşil VALID / kırmızı hata listesi,
      level + run seed, doğuşta en yakın düşman mesafesi.
      Seed kuralı: sayı yazılırsa doğrudan seed, metin yazılırsa hash'lenir —
      böylece panelde görünen run seed geri yazılıp aynı koşu üretilebiliyor.
      İki buton da koşuyu 1. level'dan başlatır (run seed tüm koşuyu belirler).
- [x] Bölge ID görselleştirmesi: `DungeonRegions` flood fill ile bağlı bileşenler,
      her bölge ayrı renk. F1 panelinde "Bölgeleri göster / gizle". Geçerli harita
      her zaman tek bölge — 30 seed'de doğrulandı.
- [x] **Galeri:** `Tools > PCG > Galeri Ver (16 seed)` → `Screenshots/galeri_16_seed.png`,
      4×4 grid, her hücrede seed numarası (geçerliyse yeşil, değilse kırmızı).
- [x] **Doğrulama demosu:** `Tools > PCG > Dogrulama Demosu` → haritayı ikiye bölen bir
      koridoru kapatır, kopan bölgeleri kırmızı çizer, doğrulayıcı hatalarını Console'a
      yazar, yeniden üretilmiş geçerli haritayı yanına koyar. Önce/sonra şeridi +
      3 ayrı PNG. Not: her haritada kesen koridor yok (döngüler yedek yol bırakıyor,
      30 seed'in ~2'si böyle) — demo uygun seed'i kendisi arıyor.

**Portföy:** algoritma aşamaları, seed arayüzü, doğrulama sonuçları.

**Aşama 1 kapandı (2026-12-15).** README'ye geçici "v2 — Aşama 1" bölümü eklendi:
üretim hattı, ölçülen sonuçlar, önce/sonra karşılaştırmaları ve iki portföy görseli.
Aşama 5.4'te README baştan yazılacak (Türkçe + İngilizce, v1 → v2 hikâyesi).

## Aşama 2 — Graf katmanı (Seviye 2, ana fark)
- [x] `MissionGraph`: görev grafı üretiliyor — omurga → kilit/anahtar → kestirme → yan dal.
      `MissionGraph.IsSolvable()` anahtar topla/kapı aç döngüsüyle çözülebilirliği denetliyor.
      500 seed: Boss'a yol var, zincir çözülebilir, anahtar kapıdan önce, determinizm OK.
      Düğüm derecesi çoğunlukla 1-3; en yüksek 6 ve bu düğümlerin %0.5'i.
      Panelde "Gorev grafi" görünümü (düğüm tipleri renkli, kilitli kenar kırmızı).
- [x] Graf düğümlerini uzaya yerleştir — `MissionLayout`: BFS derinliği sütun, sıra satır,
      hedefin etrafında spiral aramayla çakışmasız yer. `GenerationMode.MissionGraph`
      eklendi; Classic yolu dokunulmadan duruyor (hash'leri birebir aynı).
      Koridorlar **yalnızca graf kenarları** boyunca açılıyor; Delaunay/MST çalışmıyor.
      Kilitli kenarların üstüne `Tile.Door` + `SpawnKind.Door`, anahtar düğümlerine
      `SpawnKind.Key`. 300 seed'de geçersiz 0, ortalama 4.04 ms (Classic 2.32 ms).
- [x] Lock & key doğrulaması **harita üzerinde**: anahtar topla → açılan kapıdan geç →
      tekrar BFS. Grafın çözülebilir olması yetmiyordu — A* koridorları yeniden
      kullandığı için kapı anahtara giden yolu da kesebiliyor. 300 haritanın 25'inde
      anahtar, 14'ünde Boss ulaşılamazdı. İki düzeltme: kapı yerleştirme adayları
      deneyerek anahtarı erişilebilir bırakanı seçiyor (25→10), kalanları doğrulayıcı
      reddedip yeniden ürettiriyor (10→0). Bedeli ortalama 1.04 deneme.
- [x] Oyun tarafı: `Key.cs` (trigger, envantere girer), `Door.cs` (`NavMeshObstacle`
      carving ile kapalıyken NavMesh'i oyar — görsel değil gerçek engel), panelde
      toplanan anahtar sayısı. Prefablar `PCGSceneSetup` tarafından üretiliyor.
      Envanter her level başında sıfırlanıyor.
- [x] Oda tipi kural tablosu (`RoomRules`): `MinDepth`, `MaxCount`, `ForbiddenNeighbors`.
      Üretici ve doğrulayıcı aynı tabloya bakıyor. MissionGraph'ta 500 haritanın 101'inde
      Boss, 119'unda hazine Start'a komşuydu; ikisi de 0'a indi.
- [x] Oda şekilleri (`RoomShapes`): L, U, artı, sütunlu salon. ScriptableObject yerine saf C#
      maske — Core Unity'siz kalıyor. Kural: oda merkezi her şekilde zemin.
- [x] Düşman çeşitleri: oda bütçesiyle ağırlıklı "satın alma" (küçük-hızlı, normal, iri-yavaş).
      Yoğunluk korunuyor: harita başına 14.4 → 15.1 düşman. **Şekiller ve tipler yüzünden
      eski seed'ler artık farklı harita veriyor**; README görselleri yeniden üretilmeli.
- [x] Hazine odası garantisi — grafta düğüm olarak var. Classic'te 16 haritanın 6'sında
      hiç çıkmıyordu; MissionGraph modunda 500 seed'de hepsinde var.

- [x] **Ekran 4 — graf ↔ harita yan yana:** `Tools > PCG > Graf + Harita` →
      `Screenshots/graf_harita.png`. Solda görev grafı, sağda ondan üretilmiş harita.
      Odalara graftaki düğüm numarası yazılıyor; eşleşme gözle takip edilebiliyor.
      Panelde de üç durumlu görünüm (harita / graf / ikisi).
- [x] Renk-şekil sistemi: dört renk + şekil (kare = oda işareti, daire = alınabilir,
      üçgen = düşman, çubuk = kapı, halka = çıkış). Açıklama şeridi panelde (L tuşu)
      ve bütün PNG'lerde, hepsi `DungeonMapTexture.RenderLegend` tek kaynağından.

**Portföy:** görev grafı ↔ harita yan yana. ✅ `Screenshots/graf_harita.png`

## Aşama 3 — Bot oyuncu (en güçlü koz)
- [x] 3.1 `BotSimulator`: haritayı ızgara üzerinde Core'da oynar (anahtar → kapı → çıkış), düşmanlar NPC.cs kurallarıyla.
- [x] Botun bulduğu hata: 500 haritanın 406'sında anahtar gereksizdi. Kapılar artık minimum kesitle konuyor (`DoorPlacer`), doğrulayıcı gereksiz anahtarı reddediyor.
- [x] 3.2 `BotReport`: 4000 haritalık tablo (`docs/BOT-RAPORU.md`), Unity'de Tools → PCG → Bot Raporu. Bulgu: seviyeler uzuyor ama zorlaşmıyor.
- [x] 3.3 `BotPlayer`: B tuşuyla botu oyunda oynatır; karar kodu simülasyonla ortak (`BotBrain`).
- [x] Aynı seed Unity (Mono) içinde ve dışında farklı harita veriyordu (400 haritanın 87'si); düzeltildi, `CrossPlatformTests` koruyor.
- [x] Headless/hızlandırılmış simülasyon (Time.timeScale yüksek, ya da grid üzerinde soyut simülasyon Core'da).
- [x] Oynanış metrikleri: bitirildi mi, süre, yakalanma riski (düşman menziline giriş sayısı), keşif oranı.
- [x] 3.4 "Ölçülen zorluk" vs "hedef zorluk": düşman hızı seviyeyle artıyor; hedef %5/10/15/20, ölçülen %4,9/9,2/15,3/20,9 (`docs/zorluk-grafigi.png`).

**Portföy:** botun zindanı çözdüğü GIF, 1000 harita bitirilebilirlik tablosu.

## Aşama 4 — Hedefe göre üretim
- [x] 4.1 UI slider'ları: zorluk, linearity, döngü sayısı, oda sayısı (`GenerationTarget`, `GeneratorConfig.ForTarget`). Oda sayısı birebir tutuyor; zorluk aynı seed'de haritayı değiştirmiyor, yalnızca düşmanları.
- [x] 4.2 Generate-and-test: en çok 40 aday üret → 10 farklı hızda botla ölç → hedefe en yakını seç (`DifficultySearch`). 132 aramanın 129'u tam isabet, en kötü fark 10 puan.
- [ ] Opsiyonel: basit evrimsel arama (config parametreleri üzerinde mutasyon + seçim).
- [x] 4.3 Expressive Range Analysis: 1000 harita → düzlük × ölçülen zorluk ısı haritası (`ExpressiveRange`, `docs/data/*.csv`, `Tools/Charts/cesitlilik.py`). Aynı ayarda 33, kaydırıcılar gezerken 83 kutu dolu; iki kümede de 1000 haritanın 1000'i farklı.

![Çeşitlilik haritası](cesitlilik-haritasi.png)

**Portföy:** "zorluk 0.2 vs 0.9", ısı haritası, üretim süresi karşılaştırmaları.

## Aşama 5 — Sunum
- [x] Modüler 3D zindan paketi (`DungeonAssetPack`): `DungeonDresser` haritayı yalnızca görüntü olarak giydirir,
      G tuşu sade görünüme geçirir. Paket repoda YOK (lisansı bilinmiyor); yokken oyun küplerle çalışır.
- [ ] Karakter ve düşman modelleri (pakette yok, hâlâ kapsül).
- [ ] Kritik yolu ışık/renk ile vurgula; 2D debug ↔ 3D görünüm geçişi.
- [ ] Cellular automata mağara odası türü (+ opsiyonel marching squares ile yumuşak kenar).
- [ ] Opsiyonel: oda içi dekor için küçük WFC.
- [ ] README: v1 → v2 hikâyesi, GIF'ler, metrik tabloları, mimari diyagramı.

---

## Bilinen sorunlar (v2 başlangıcı)
- ~~Hazine odası her haritada çıkmıyor~~ → MissionGraph modunda çözüldü (grafta düğüm).
  Classic modda sorun duruyor; karşılaştırma için bilerek bırakıldı.
- ~~L-koridorlar bazen yan yana paralel gidiyor~~ → A* koridorlarla çözüldü (paralel çift 1.6 → 0.1).
- **Oyuncu çok çabuk ölüyor** (açık, ama iki kök neden kapatıldı):
  1. Başlangıç odası görüş menzilinin içindeydi → `MinEnemyDistanceFromStart` 6'dan 12'ye
     çıktı, `CheckSpawnSafety` her Build'de doğruluyor.
  2. Düşmanlar oda bazlı yerleştiriliyordu ama FSM odayı bilmiyordu: menzile gireni
     haritanın öbür ucuna kadar kovalayıp orada kalıyorlardı, oyuncunun üstünde
     birikiyorlardı → `NPCState.Returning` + bekçilik alanı eklendi, koridorlar güvenli.
  Geriye kalan: **can sistemi yok**, tek dokunuş Game Over (v1'den geliyor). Bu bir
  tasarım kararı. Ayar knob'ları: `Enemy Per Difficulty`, `Enemy Detection Base`,
  `Enemy Guard Margin`. Doğuş güvenliği F1 panelinde "En yakın düşman (doğuşta)" satırında.
- **Görüş hattı yok:** düşman duvarın arkasından fark ediyor. Bekçilik alanı geldikten
  sonra etkisi azaldı; gerekirse `Physics.Linecast` ile eklenir.
- Aşama 0'da eklenen doğrulamalar: `CheckAgentRadius` (koridor genişliği vs agent yarıçapı)
  ve `CheckSpawnSafety` (başlangıç mesafesi vs görüş menzili). İkisi de config ile sahne
  tutarsızlaşırsa Console'a ne yapılacağını yazıyor.
