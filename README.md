# PCG-Level-Generator

> **Bu repo v2'ye geçiyor.** Aşağıdaki *v1* bölümü eski sürümü anlatıyor, karşılaştırma
> için duruyor. README Aşama 5'te baştan yazılacak; bu bölüm geçicidir.

## v2 — Procedural Level Generation: Rule-Based and Constraint-Driven Environments

Kısıt tabanlı prosedürel zindan üreticisi. **Aşama 1 tamamlandı.**

v1'de düz bir zemine `Random.Range` ile coin ve düşman serpiliyordu. v2'de oda grafı,
Delaunay üçgenlemesi, minimum kapsayan ağaç, A* ile açılan koridorlar ve üretilen her
haritayı denetleyen bir doğrulayıcı var. Rastgelelik sekiz üretim adımının yalnızca
dördünde; geri kalanı kuralların sonucu.

### Üretim hattı

```
1. Odalar          çakışmayan rastgele dikdörtgenler (RoomPadding ile eleme)
2. Delaunay        oda merkezleri üzerinde Bowyer-Watson üçgenlemesi
3. MST             aday kenarlardan minimum kapsayan ağaç (Prim)
4. Döngüler        MST dışı Delaunay kenarlarından bir kısmı geri eklenir
5. Koridorlar      grid üzerinde A*; maliyet modeli yolu belirler
6. Oda tipleri     Start'tan BFS derinliği -> Boss, Treasure, zorluk eğrisi
7. Duvarlar        yürünebilir hücreye komşu boş hücreler
8. Yerleşim        derinliğe göre düşman bütçesi, ödüller, çıkış
                   -> Doğrulayıcı. Geçersizse harita atılır, yeni deneme yapılır.
```

### Ölçülen sonuçlar

| | |
|---|---|
| 1000 seed, geçersiz harita | **0** |
| Ortalama üretim süresi | **~2.6 ms** |
| Determinizm | Aynı seed → aynı `ContentHash()` |
| Geçerli haritada bağlı bölge sayısı | **her zaman 1** (30 seed) |

Önce/sonra karşılaştırmaları (500 seed, eski kod git'ten derlenip ölçüldü):

| Değişiklik | Metrik | Önce | Sonra |
|---|---|---|---|
| Delaunay aday kümesi | 40 birimden uzun kenar | %3.7 | **%1.7** |
| A* koridorlar | yan yana paralel koridor çifti | 1.6 | **0.1** |
| A* koridorlar | harita başına koridor hücresi | 130 | **97** |

### Görseller

16 seed, aynı kod ve aynı kurallar — döngü sayısı 0-6, kritik yol 65-153 hücre arasında
değişiyor, hepsi doğrulamadan geçiyor:

![16 seed galerisi](Screenshots/galeri_16_seed.png)

Doğrulayıcı ne işe yarar: tek bir koridor kapatılınca harita ikiye ayrılıyor, kopan bölge
kırmızı; doğrulayıcı bunu yakalayıp yeni deneme istiyor:

![doğrulama demosu](Screenshots/dogrulama_once_sonra.png)

### Görev grafı → harita (Aşama 2)

Önce oyuncunun ne yapacağı kurulur — Start, savaş, anahtar, kilitli kapı, boss — sonra bu
yapı haritaya yerleştirilir. Soldaki her düğüm sağda aynı numaralı oda:

![graf ve harita](Screenshots/graf_harita.png)

Böylece hazine odası, kilit-anahtar zinciri ve kritik yol **garanti** olur; tesadüfe
kalmaz. Eski yolda (Classic mod) hazine odası 16 haritanın 6'sında hiç çıkmıyordu.
Anahtarın kapıdan önce erişilebilir olduğu hem grafta hem **harita üzerinde** doğrulanır;
geçemeyen harita atılıp yeniden üretilir.

Haritalardaki işaretler — **şekil kategoriyi, renk kimliği** söyler:

| Şekil | Anlamı | |
|---|---|---|
| **Kare** | oda işareti | 🟩 başlangıç · 🟥 boss · 🟨 hazine |
| **Daire** | alınabilir | 🔵 anahtar · 🟡 ödül |
| **Üçgen** | düşman | 🔺 |
| **Çubuk** | yolu kesen kapı | 🟦 |
| **Halka** | çıkış | 🟩 |
| **Nokta** | oyuncu | ⚪ |

Anahtar ve kapı aynı renktir çünkü bir çifttir: mavi daireyi al, mavi çubuk açılır.

### Mimari

- `Assets/Scripts/Core/` — **saf C#**, `UnityEngine` kullanmaz. Unity açmadan derlenir ve test edilir.
- `Assets/Scripts/Game/` — Core çıktısını sahneye döker. Üretim mantığı buraya girmez.
- Bu kural `PCG.Core.asmdef` içinde `noEngineReferences: true` ile **derleyici tarafından zorlanır**;
  Core'a `using UnityEngine` yazılırsa proje derlenmez.
- Rastgelelik yalnızca `PCG.Core.Rng` (SplitMix64) üzerinden. Her aşama `rng.Fork("ad")` ile
  kendi bağımsız akışını alır — yerleştirme kodunu değiştirmek oda düzenini bozmaz.

### Çalıştırma

```
Unity 6000.3.25f1 · URP · com.unity.ai.navigation
Tools > PCG > Sahneyi Kur   ->   Ctrl+S   ->   Play
```

| | |
|---|---|
| **F1** | Kontrol paneli: seed girişi, metrikler, doğrulama, aşama görselleştirici |
| **N** / **R** | Sonraki level / aynı seed'le yeniden üret |
| Test Runner | `Window > General > Test Runner > EditMode` — 4 test |
| `Tools > PCG > Galeri Ver` | `Screenshots/galeri_16_seed.png` |
| `Tools > PCG > Dogrulama Demosu` | `Screenshots/dogrulama_once_sonra.png` |

Seed kutusuna metin yazılırsa hash'lenir (`ankara`), sayı yazılırsa doğrudan seed olarak
kullanılır — panelde görünen run seed'i geri yazıp aynı koşuyu üretebilirsin.

**In English:** constraint-driven procedural dungeon generator in Unity. Rooms are connected
through a Delaunay triangulation and a minimum spanning tree; corridors are carved with A*
over a cost field. Every map is checked by a validator and regenerated if unplayable —
1000 seeds, 0 invalid, ~2.6 ms each, fully deterministic per seed. The generation core is
plain C# with no Unity dependency, enforced at compile time.

### Yol haritası

`docs/PLAN.md` — Aşama 0 ve 1 bitti. Sırada graf katmanı (görev grafı, kilit-anahtar),
bot oyuncu ve hedefe göre üretim var.

---

## v1 — ilk sürüm (arşiv)

# 🎮 PCG Level Generator + NPC AI

> 🇹🇷 Türkçe aşağıda / 🇬🇧 English below

---

## 🇬🇧 English

### What is this?
A Unity game that combines **Procedural Content Generation (PCG)** and **Finite State Machine (FSM)** based enemy AI. Every level is automatically generated and gets progressively harder as you collect coins.

### Systems

**1. Level Progression System**
- 4 levels total
- Each level the plane gets smaller and harder to survive on
- Collect all coins to advance to the next level

| Level | Plane Size | Coins | Enemies | Color |
|-------|-----------|-------|---------|-------|
| 1 | Large | 3 | 1 | Green |
| 2 | Medium | 4 | 2 | Blue |
| 3 | Small | 5 | 3 | Orange |
| 4 | Tiny | 6 | 4 | Red |


**2. PCG (Procedural Content Generation)**
- Enemies and coins are placed randomly on the plane every level
- Plane size shrinks algorithmically as levels progress
- No two playthroughs are the same

**3. NPC AI (FSM)**
- Enemy uses a 3-state Finite State Machine
- `Idle` → stands still, player out of range
- `Chase` → moves toward player when detected
- `Attack` → triggers Game Over when close enough

```
[ Idle ] → player enters range → [ Chase ] → player too close → [ Attack ]
              ↑                                                      
         player leaves range                                         
```

### How to Run
1. Open project in Unity
2. Open the main scene
3. Press **Play**
4. Move with mouse click (NavMesh based movement)
5. Collect coins to progress levels
6. Avoid enemies

### Tech Stack
- Unity
- C#
- NavMesh (AI Navigation)
- FSM Pattern
- PCG (Procedural Content Generation)

### Files
```
PCG-Level-Generator
 ┣ LevelGenerator.cs   ← PCG + Level system + Coin
 ┣ NPC.cs              ← FSM based enemy AI
 ┣ Player.cs           ← NavMesh player movement
 ┗ README.md
```

---

## 🇹🇷 Türkçe

### Bu ne?
**Prosedürel İçerik Üretimi (PCG)** ve **Finite State Machine (FSM)** tabanlı düşman yapay zekasını birleştiren bir Unity oyunu. Her level otomatik üretilir ve coin topladıkça zorluk artar.

### Sistemler

**1. Level İlerleme Sistemi**
- Toplam 4 level
- Her levelde zemin küçülür, hayatta kalmak zorlaşır
- Tüm coinleri topla, sonraki levele geç

| Level | Zemin Boyutu | Coin | Düşman | Renk |
|-------|-------------|------|--------|------|
| 1 | Geniş | 3 | 1 | Yeşil |
| 2 | Orta | 4 | 2 | Mavi |
| 3 | Dar | 5 | 3 | Turuncu |
| 4 | Çok dar | 6 | 4 | Kırmızı |

**2. PCG (Prosedürel İçerik Üretimi)**
- Düşmanlar ve coinler her levelde rastgele yerleşir
- Zemin boyutu her level algoritmik olarak küçülür
- Her oynanış farklıdır

**3. NPC Yapay Zekası (FSM)**
- Düşman 3 durumlu Finite State Machine kullanır
- `Idle` → bekler, oyuncu menzil dışında
- `Chase` → oyuncuyu algılayınca kovalar
- `Attack` → yeterince yaklaşınca Game Over tetikler

```
[ Idle ] → oyuncu yaklaşır → [ Chase ] → çok yaklaşır → [ Attack ]
              ↑                                                      
         oyuncu uzaklaşır                                         
```

### Nasıl Çalıştırılır
1. Projeyi Unity'de aç
2. Ana sahneyi aç
3. **Play**'e bas
4. Fareyle tıklayarak hareket et (NavMesh tabanlı)
5. Coinleri toplayarak level atla
6. Düşmanlardan kaç

### Kullanılan Teknolojiler
- Unity
- C#
- NavMesh (AI Navigation)
- FSM (Finite State Machine)
- PCG (Prosedürel İçerik Üretimi)

### Dosyalar
```
PCG-Level-Generator
 ┣ LevelGenerator.cs   ← PCG + Level sistemi + Coin
 ┣ NPC.cs              ← FSM tabanlı düşman AI
 ┣ Player.cs           ← NavMesh ile oyuncu hareketi
 ┗ README.md
```

---

## 🔗 Proje Serisi / Project Series

| # | Proje | Açıklama |
|---|-------|----------|
| 1 | NPC AI | FSM tabanlı düşman |
| 2 | **PCG Level Generator** ← bu repo | Prosedürel level + NPC birleşimi |


<img width="242" height="181" alt="Ekran görüntüsü 2026-04-21 002112" src="https://github.com/user-attachments/assets/21618fac-0b10-42e3-afd5-fc5940a3d33a" />
<img width="288" height="218" alt="Ekran görüntüsü 2026-04-21 002032" src="https://github.com/user-attachments/assets/5ee54560-82af-46c7-bc44-cd047c566df2" />
<img width="403" height="270" alt="Ekran görüntüsü 2026-04-21 002016" src="https://github.com/user-attachments/assets/67d1e1df-5eea-4e42-8ae8-04e4c6aa9c90" />
<img width="502" height="347" alt="Ekran görüntüsü 2026-04-21 001949" src="https://github.com/user-attachments/assets/cba64b1d-243e-4bbb-bacc-b6733404f56e" />
<img width="515" height="328" alt="Ekran görüntüsü 2026-04-21 002453" src="https://github.com/user-attachments/assets/70038696-b4c5-440a-ac4c-672c12ce578d" />
