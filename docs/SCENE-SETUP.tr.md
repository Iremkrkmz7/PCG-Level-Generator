# Sahne Kurulumu (Aşama 0)

İki yol var. **Otomatik** olan `Assets/Scripts/Editor/PCGSceneSetup.cs` ile tek tık;
**elle** olan aşağıda, aynı sonucu üretir. Elle kurulumun amacı ne olduğunu anlamak
ve script bozulursa onarabilmek.

## Yükseklik şeması

Tüm ölçüler buna bağlı — birini değiştirirsen diğerlerini de gözden geçir.

| Ne | Nerede | Not |
|---|---|---|
| Zemin küpü | `y=0`, scale `(1,1,1)` | **Üst yüzey `y=0.5`** — NavMesh buraya oturur |
| Duvar küpü | `y=0.5`, scale `(1,2,1)` | Üstü `y=1.5`, zeminden 1 birim yükselir |
| Oyuncu/düşman collider | center `(0,1,0)`, height `2` | Dünyada `y 0.5..2.5`, zeminin üstünde durur |
| Coin | `y=1.0` | Oyuncu kapsülünün tam ortası |
| Exit trigger | `y 0..3` | `pos.y=0`'da doğuyor; kısa trigger oyuncuya **değmez** |

Spawn yükseklikleri `DungeonBuilder.PlaceSpawns` içinde. `cellSize = 1`.

## Agent yarıçapı — atlanırsa oyun oynanmaz

Koridorlar **1 hücre** geniş (`DungeonGenerator.CarveH/CarveV`, ASCII çıktıda `#,#`).
NavMesh bake'i her duvar yüzeyinden `agentRadius` kadar tıraşlar, yani koridorda kalan
yürünebilir genişlik `cellSize - 2 * agentRadius`.

Unity'nin varsayılan **Humanoid** agent'ı `radius = 0.5` → `1.0 - 2(0.5) = 0`.
**Koridorlarda hiç NavMesh oluşmaz**; oyuncu Start odasında yürür ama hiçbir yere
gidemez. Unity bunun için uyarı vermez.

Bir kez ayarla:

`Window` → `AI` → `Navigation` → `Agents` sekmesi → `Humanoid` → **Radius = `0.25`**

Bu `ProjectSettings/NavMeshAreas.asset`'e yazılır, yani git'e girer ve bir daha
yapman gerekmez. `DungeonBuilder.CheckAgentRadius()` her Build'de bunu doğrular ve
bozuksa Console'a ne yapılacağını yazar.

NavMeshAgent **bileşeninin** radius'u da `0.25` (prefablarda) — bake yarıçapıyla
tutarlı olsun diye.

---

## Otomatik yol

1. Unity'yi yeniden başlat (`Active Input Handling` değişikliği için şart).
2. `Tools` → `PCG` → `Set Up Scene`
3. `Ctrl+S`
4. Play

Script tekrar çalıştırılabilir: sahnedeki objeleri isimlerinden bulup yeniden kullanır,
kopya oluşturmaz. Prefab veya bağlantı bozulursa tekrar çalıştır.

---

## Elle yol

### 1. Prefab'lar → `Assets/Prefabs/`

Her birini sahnede oluştur, `Assets/Prefabs` klasörüne sürükle, sonra sahneden sil.

**Floor** — `GameObject > 3D Object > Cube`, ad `Floor`, scale `(1,1,1)`.
BoxCollider'ı **silme**: `Player.cs` tıklama raycast'i buna çarpıyor, silersen oyuncu yürümez.

**Wall** — Cube, ad `Wall`, scale `(1,2,1)`.

**Coin** — `3D Object > Sphere`, ad `Coin`, scale `(0.45,0.45,0.45)`.
- SphereCollider → **Is Trigger ✓**
- `Add Component` → `Coin`

**Exit** — `Create Empty`, ad `Exit`.
- `Add Component` → `Box Collider`: **Is Trigger ✓**, Center `(0,1.5,0)`, Size `(1,3,1)`
- `Add Component` → `Exit`
- Child: Cube, ad `Visual`, Position `(0,0.56,0)`, Scale `(0.9,0.1,0.9)` → **BoxCollider'ını sil**

**Enemy** — `Create Empty`, ad `Enemy`.
- `Capsule Collider`: Center `(0,1,0)`, Height `2`, Radius `0.4`
- `Nav Mesh Agent`: Radius `0.25`, Height `2`, Speed `3.2`
- `Add Component` → `NPC`
- Child: Capsule, ad `Visual`, Position `(0,1,0)`, Scale `(0.8,1,0.8)` → **CapsuleCollider'ını sil**

### 2. Player

`Create Empty`, ad `Player`, Position `(0,0,0)`, Tag → **`Player`** (yerleşik tag, eklemen gerekmez).

- `Capsule Collider`: Center `(0,1,0)`, Height `2`, Radius `0.4`
- `Nav Mesh Agent`: Radius `0.25`, Height `2`, Speed `5`
- **`Rigidbody`: Is Kinematic ✓, Use Gravity ✗**
- `Add Component` → `Player`
- Child: Capsule, ad `Visual`, Position `(0,1,0)`, Scale `(0.8,1,0.8)` → collider'ını sil

> **Rigidbody'yi atlama.** NavMeshAgent transform'u doğrudan taşır. Rigidbody'si olmayan
> bir collider "static collider" sayılır ve iki static collider arasında Unity
> `OnTriggerEnter` **hiç göndermez** — coin ve exit sessizce çalışmaz, hata da vermez.
> Kinematic olmalı ki fizik NavMeshAgent ile kavga etmesin.

### 3. Kamera

Hierarchy'deki `Main Camera`'yı `Player`'ın üstüne sürükle (child yap).
Position `(0,18,-12)`, Rotation `(55,0,0)`, Far `200`.

Tag `MainCamera` kalsın — `Player.cs` `Camera.main` kullanıyor.

### 4. UI

`GameObject > UI > Legacy > Text` (Unity 6'da düz `Text` TextMeshPro'yu getirir, `Legacy` altındakini seç).
Otomatik `Canvas` oluşur — adını `UI` yap.

- Text'in adı `GameOverText`, yazı "GAME OVER", font size 48, Alignment ortalı
- Ctrl+D ile kopyala → ad `WinText`, yazı "KAZANDIN!"
- **İkisini de inactive yap** (Inspector'da isimlerinin yanındaki kutucuğu kaldır)

### 5. Dungeon

`Create Empty`, ad `Dungeon`, Position **`(0,0,0)`** (harita +X/+Z yönünde büyür).

- `Add Component` → `Dungeon Builder`
- `Add Component` → `Nav Mesh Surface` → **Collect Objects = `Children`**

DungeonBuilder alanlarını doldur:

| Alan | Değer |
|---|---|
| Floor / Wall / Enemy / Coin / Exit Prefab | `Assets/Prefabs/` içindeki 5 prefab |
| Nav Surface | **Dungeon objesinin kendisi** |
| Player | `Player` objesi |
| Game Over Text | `GameOverText` |
| Cell Size | `1` |

### 6. GameManager

`Create Empty`, ad `GameManager`, `Add Component` → `Level Manager`.

| Alan | Değer |
|---|---|
| Builder | `Dungeon` objesi |
| Win Text | `WinText` |
| Seed Text | `ankara` (boş = her Play'de rastgele) |
| Level Count | `4` |
| Base Config | Dokunma — varsayılanlar `GeneratorConfig`'ten geliyor |

---

## Doğrulama

Play'e bas, Console'da:

```
[PCG] seed=... valid=True | Rooms=12 Edges=16 Loops=5 CritPath=7 rooms/107 cells DeadEnd=17% Coverage=21.5% Attempts=1 Time=...ms
```

- [ ] Harita oluşuyor, seed + metrikler yazılıyor
- [ ] Oyuncu Start odasında (Scene view gizmo: yeşil küre)
- [ ] Sol klik → oyuncu yürüyor
- [ ] Coin'e değince yok oluyor
- [ ] Exit'e girince level 2 yükleniyor
- [ ] 4 level sonunda `WinText` çıkıyor

## Debug tuşları (Play sırasında)

| Tuş | Ne yapar |
|---|---|
| **N** | Çıkışa gitmeden sonraki level'a atlar |
| **R** | Bu level'ı aynı seed'le yeniden üretir |

`LevelManager` Inspector'ından değiştirilebilir (`Next Level Key` / `Restart Level Key`).
`Time.timeScale = 0` iken de çalışırlar, yani **Game Over ekranından da çıkabilirsin** —
`StartLevel` açık kalan GAME OVER / KAZANDIN yazılarını kapatıyor.

## Sorun giderme

| Belirti | Sebep |
|---|---|
| `InvalidOperationException: ... Input ... Input System package` | Unity restart edilmedi; `Active Input Handling` = Both ayarı aktif değil |
| Oyuncu tıklamayla yürümüyor | Floor prefab'ının BoxCollider'ı silinmiş → raycast hiçbir şeye çarpmıyor |
| Coin / exit tepki vermiyor | Player'da Rigidbody yok (bkz. adım 2) |
| `Failed to create agent because it is not close enough to the NavMesh` | Floor prefab ölçüsü farklı → NavMesh beklenen yükseklikte değil |
| Level 2'de oyuncu sıkışıyor / geçemiyor | `NavMeshSurface` Collect Objects `Children` değil |
| Exit'e basınca hiçbir şey olmuyor | Exit trigger'ı kısa; Size `(1,3,1)` ve Center `(0,1.5,0)` olmalı |
| `[PCG] DungeonBuilder Inspector alanları eksik: ...` | Mesajdaki alanları doldur |
| `Failed to create agent because there is no valid NavMesh` | Sahne yüklenirken NavMesh henüz yok — normal, `PlacePlayer` agent'ı kapat-aç ile kurtarıyor. Tek başına sorun değil. |
| `[PCG] Agent Radius ... fazla büyük` | `Window > AI > Navigation > Agents > Humanoid > Radius = 0.25` |
| `[PCG] Oyuncu NavMesh'e bağlanamadı` | Start odasında NavMesh yok; Agent Radius veya floor prefab ölçüsü bozuk |
| Düşman yakalayınca oyun donuyor | `NPC` `Time.timeScale = 0` yapıyor. **N** veya **R** ile çıkabilirsin |
| Başlar başlamaz ölüyorsun | `MinEnemyDistanceFromStart` (Manhattan), `EnemyDetectionBase + 4`'ten küçük demektir. Öklid karşılığı Manhattan/√2; `DungeonBuilder.CheckSpawnSafety()` uyarıyor |
| Odadan çıkınca hemen ölüyorsun | Can sistemi yok, tek dokunuş = Game Over (v1'den geliyor). `EnemyDetectionBase`, `EnemyBase`, `EnemyPerDifficulty` ile ayarla |

## Bilinen sınır

Her zemin ve duvar hücresi ayrı GameObject. Ölçülen (50 seed ortalaması):
level 1 (64×64) **1364** obje, level 4 (88×88) **2168** obje.
Editor'da oynanır ama level geçişinde gözle görülür bir takılma olabilir.
Aşama 5'te mesh birleştirme / autotile ile çözülecek.
