# Yol Haritası

Hedef döngü: **iste → üret → bot ile oynat → ölç → hedefe uymuyorsa yeniden üret.**
Her aşamanın sonunda portföy için bir ekran/GIF çıkmalı.

---

## Aşama 0 — Kurulum ve v1 temizliği
- [x] Tüm Unity projesini repoya koy (Assets, Packages, ProjectSettings) + Unity `.gitignore`. *(commit hazır, push bekliyor)*
- [x] AI Navigation paketi (`com.unity.ai.navigation`) — 2.0.14 zaten kurulu.
- [x] Eski `LevelGenerator.cs` / `LevelData.cs` kaldır; `Assets/Scripts` v2 dosyalarını yerleştir. *(kök `Coin.cs`/`Player.cs` de silindi, `NPC.cs` Game/ altına taşındı)*
- [ ] Sahne kurulumu: `Dungeon` objesi (DungeonBuilder + NavMeshSurface), `GameManager` (LevelManager), prefablar (floor, wall, exit, coin, enemy). *(tek tik: Tools > PCG > Sahneyi Kur; elle rehber: `docs/SAHNE-KURULUMU.md`)*
- [ ] Play → harita oluşuyor, oyuncu Start odasında, çıkış Boss odasında, sonraki level'a geçiş çalışıyor.

**Kabul:** Play'de 4 level oynanabiliyor; Console'da seed + metrikler.

**Ortam (doğrulandı 2026-12-02):** Unity 6000.3.25f1 · `com.unity.ai.navigation` 2.0.14 ·
Active Input Handling = Both (eski `Input` API'si kullanan `Player.cs` için gerekli) ·
Core testleri: determinizm OK, çeşitlilik OK, 1000 seed'de invalid=0 (avg 0.59 ms).
**Eksik:** `Player.cs` — v1 geçmişinde var: `git show db644d5:Player.cs`.

## Aşama 1 — Temeli tamamla (Seviye 1)
- [ ] `Tools/CoreTests` → Unity EditMode testleri (determinizm, 1000 seed batch, invalid=0).
- [ ] Delaunay üçgenleme (Bowyer–Watson) → MST bunun üstünden; döngü kenarları Delaunay'den seçilsin.
- [ ] Opsiyonel: TinyKeep tarzı oda ayrıştırma (separation) alternatif yerleştirici olarak (`IRoomPlacer` arayüzü).
- [ ] Koridorları A* ile aç (mevcut koridorları yeniden kullansın, paralel koridor sorunu bitsin).
- [ ] **Aşama görselleştirici:** her pipeline adımının snapshot'ı; UI slider ile ileri/geri; Delaunay/MST çizgileri.
- [ ] **Debug UI:** seed giriş kutusu, "Yeni harita", metrik paneli, doğrulama sonuçları (yeşil/kırmızı).
- [ ] Bölge ID görselleştirmesi (flood fill bağlı bileşenler).

**Portföy:** algoritma aşamaları, seed arayüzü, doğrulama sonuçları.

## Aşama 2 — Graf katmanı (Seviye 2, ana fark)
- [ ] `MissionGraph`: önce görev grafı üret (Start → savaş → anahtar → kilitli kapı → boss), döngüler bilinçli (kısa yol / dönüş yolu — "cyclic generation").
- [ ] Graf düğümlerini uzaya yerleştir (mevcut oda yerleştirici + kısıtlar).
- [ ] Lock & key: anahtar, kilitli kapıdan önce erişilebilir olmalı (doğrulayıcıya ekle: kapılar kapalıyken BFS).
- [ ] Oda tipleri için kısıt tablosu (data-driven): `minDepth`, `maxCount`, `forbiddenNeighbors`.
- [ ] Oda şablonları (L, U, büyük salon, sütunlu) — ScriptableObject "chunk"lar.
- [ ] Ağırlıklı rastgele düşman tipi seçimi (bütçe ile "satın alma").
- [ ] Hazine odası garantisi (graf bunu zaten içerecek).

**Portföy:** görev grafı ↔ harita yan yana.

## Aşama 3 — Bot oyuncu (en güçlü koz)
- [ ] `BotPlayer`: NavMesh ile anahtar → kapı → çıkış planı; düşman algı alanından kaçınma.
- [ ] Headless/hızlandırılmış simülasyon (Time.timeScale yüksek, ya da grid üzerinde soyut simülasyon Core'da).
- [ ] Oynanış metrikleri: bitirildi mi, süre, yakalanma riski (düşman menziline giriş sayısı), keşif oranı.
- [ ] "Ölçülen zorluk" vs "hedef zorluk" karşılaştırması.

**Portföy:** botun zindanı çözdüğü GIF, 1000 harita bitirilebilirlik tablosu.

## Aşama 4 — Hedefe göre üretim
- [ ] UI slider'ları: zorluk, linearity, döngü sayısı, oda sayısı.
- [ ] Generate-and-test: N aday üret → metrik → hedefe en yakını seç.
- [ ] Opsiyonel: basit evrimsel arama (config parametreleri üzerinde mutasyon + seçim).
- [ ] Expressive Range Analysis: 1000 seed → linearity × leniency ısı haritası (CSV + grafik).

**Portföy:** "zorluk 0.2 vs 0.9", ısı haritası, üretim süresi karşılaştırmaları.

## Aşama 5 — Sunum
- [ ] Ücretsiz modüler 3D asset (KayKit Dungeon / Kenney) — duvar köşe/kapı varyantları (autotile kuralları).
- [ ] Kritik yolu ışık/renk ile vurgula; 2D debug ↔ 3D görünüm geçişi.
- [ ] Cellular automata mağara odası türü (+ opsiyonel marching squares ile yumuşak kenar).
- [ ] Opsiyonel: oda içi dekor için küçük WFC.
- [ ] README: v1 → v2 hikâyesi, GIF'ler, metrik tabloları, mimari diyagramı.

---

## Bilinen sorunlar (v2 başlangıcı)
- Hazine odası her haritada çıkmıyor (ortalama 0.7–1.5) → Aşama 2'de çözülecek.
- L-koridorlar bazen yan yana paralel gidiyor → Aşama 1 A* koridor.
- Unity tarafı (Game/) Unity Editor'da henüz çalıştırılmadı. Unity 6000.3.25f1 assembly'lerine karşı dotnet ile derlendi: 0 hata/0 uyarı. Sahne kurulumu + Play doğrulaması kaldı.
