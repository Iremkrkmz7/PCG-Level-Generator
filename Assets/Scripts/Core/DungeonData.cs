using System.Collections.Generic;

namespace PCG.Core
{
    // Door koridorun üstünde duran geçit: açıkken yürünebilir, anahtarsızken geçilmez.
    // Yeni değer sona eklendi; Classic modun ContentHash'i değişmesin.
    public enum Tile : byte { Empty = 0, Floor = 1, Corridor = 2, Wall = 3, Door = 4 }

    public enum RoomType { Normal, Start, Boss, Treasure }

    public enum GenerationMode { Classic, MissionGraph }

    /// <summary>
    /// Düşman çeşidi. Oda bütçesi bir "para": pahalı düşman az, ucuz düşman çok
    /// gelir. MinDepth sayesinde ağır tipler ancak zindanın derinlerinde çıkar.
    /// [Serializable]: Inspector'dan ayarlanabilsin.
    /// </summary>
    [System.Serializable]
    public class EnemyType
    {
        public string Name = "Normal";
        public int Cost = 2;              // bütçeden düşen miktar
        public float Weight = 1f;         // seçilme ağırlığı
        public int MinDepth;              // bu derinlikten önce hiç çıkmaz
        public float SizeScale = 1f;      // görsel boy
        public float SpeedScale = 1f;     // EnemySpeed çarpanı
        public float DetectionBonus;      // görüş menziline eklenir
    }

    public enum SpawnKind { Enemy, Reward, Exit, Key, Door }

    public struct Cell
    {
        public int X, Y;
        public Cell(int x, int y) { X = x; Y = y; }
        public override string ToString() { return "(" + X + "," + Y + ")"; }
    }

    public class Room
    {
        public int Id;
        public int X, Y, W, H;          // sol-alt köşe + boyut (grid hücresi)
        public RoomType Type = RoomType.Normal;
        public RoomShape Shape = RoomShape.Rect;
        public int Depth;               // Start odasına oda-grafı üzerinde BFS uzaklığı
        public float Difficulty;        // 0..1, Depth / maxDepth
        public readonly List<int> Neighbors = new List<int>();

        public Cell Center { get { return new Cell(X + W / 2, Y + H / 2); } }

        /// <summary>Dünya hücresi bu odanın zemini mi (şekil maskesine göre)?</summary>
        public bool IsFloorAt(int wx, int wy)
        {
            return RoomShapes.IsFloor(Shape, W, H, wx - X, wy - Y);
        }

        public bool Overlaps(Room o, int padding)
        {
            return X - padding < o.X + o.W && X + W + padding > o.X &&
                   Y - padding < o.Y + o.H && Y + H + padding > o.Y;
        }
    }

    public struct Edge
    {
        public int A, B;
        public int Length;
        public Edge(int a, int b, int len) { A = a; B = b; Length = len; }
    }

    public struct SpawnPoint
    {
        public SpawnKind Kind;
        public Cell Cell;
        public int RoomId;
        public int Tier;                // düşman/ödül seviyesi (zorlukla artar)
        public int KeyId;               // Key ve Door için eşleşme numarası (-1 = yok)
        public int TypeIndex;           // Enemy için GeneratorConfig.EnemyTypes indeksi
    }

    [System.Serializable]
    public class GeneratorConfig
    {
        public int Width = 64;
        public int Height = 64;
        public int MaxRooms = 12;
        public int MinRooms = 6;
        public int RoomAttempts = 80;
        public int MinRoomSize = 5;
        public int MaxRoomSize = 11;
        public int RoomPadding = 2;
        public float ExtraEdgeChance = 0.15f;   // MST'ye geri eklenen kenar oranı => döngüler

        // A* koridor maliyetleri (CorridorPathfinder). Koridor ağının şeklini bunlar belirler.
        public int CorridorReuseCost = 1;        // mevcut koridora girmek: ucuz => yollar birleşsin
        public int EmptyCellCost = 10;           // boş hücreyi kazmak: normal bedel
        public int ParallelCorridorPenalty = 8;  // koridora bitişik boş hücre: yan yana koridor olmasın
        public int ForeignRoomCost = 60;         // başka odanın içinden geçmek: etrafından dolaş
        public int LockedSideCost = 300;         // kilidin öbür tarafına değmek: iki taraf kapı dışında birleşmesin
        public int MaxGenerationRetries = 10;

        /// <summary>
        /// Açıkken her pipeline adımından sonra anlık görüntü saklanır (görselleştirme için).
        /// Kapalıyken tek bir bool kontrolü dışında maliyeti yok; toplu testlerde kapalı kalmalı.
        /// </summary>
        public bool CaptureSteps = false;

        /// <summary>
        /// Classic: odaları rastgele at, Delaunay+MST ile bağla (Aşama 1).
        /// MissionGraph: önce görev grafını üret, düğümleri odalara eşle (Aşama 2).
        /// Eski yol karşılaştırma için duruyor; ikisi de çalışır durumda.
        /// </summary>
        public GenerationMode Mode = GenerationMode.Classic;

        // readonly OLMAMALI: Unity readonly alanları serialize etmiyor, Inspector'da
        // görünmüyor ve ayarlanamıyordu.
        public MissionConfig Mission = new MissionConfig();

        /// <summary>
        /// Oda tipi kuralları. MissionGraph'ta kestirme bazen Boss'u Start'ın yanına
        /// getiriyordu (500 haritanın 101'i); tablo bunu her iki modda da engeller.
        /// </summary>
        public System.Collections.Generic.List<RoomRule> RoomRules =
            new System.Collections.Generic.List<RoomRule>
            {
                new RoomRule { Type = RoomType.Boss, MinDepth = 2, MaxCount = 1,
                               ForbiddenNeighbors = { RoomType.Start } },
                new RoomRule { Type = RoomType.Treasure, MinDepth = 2, MaxCount = 2,
                               ForbiddenNeighbors = { RoomType.Start, RoomType.Boss } },
            };

        // Zorluk / popülasyon
        public float EnemyBase = 0f;
        public float EnemyPerDifficulty = 2.5f; // en derin oda ~ base + bu kadar düşman
        public float EnemyDetectionBase = 4f;   // düşmanın görüş menzili = bu + Tier (Tier 1..4)

        // Düşman hızı. Oyuncu 5 birim/sn; bunun altında kalması oyuncuya kaçma şansı
        // verir. Can sistemi olmadığı ve tek dokunuş öldürdüğü için fark önemli.
        public float EnemySpeed = 2.2f;

        // Odanın iç alanında kaç hücreye bir düşman düşebilir. Bütçe yalnızca derinliğe
        // bakıyordu; 5x5 bir odanın içi 3x3 = 9 hücre ve oraya 2-3 düşman düşebiliyordu,
        // oyuncunun kaçacak yeri kalmıyordu. Küçük oda artık az düşman alır ya da hiç almaz.
        public int CellsPerEnemy = 12;

        /// <summary>
        /// Düşman çeşitleri. Oda bütçesi bunlardan "satın alıyor": ucuz olandan
        /// çok, pahalı olandan az. Liste boşsa düşman çıkmaz.
        /// </summary>
        public System.Collections.Generic.List<EnemyType> EnemyTypes =
            new System.Collections.Generic.List<EnemyType>
            {
                new EnemyType { Name = "Kucuk",  Cost = 1, Weight = 1.5f, MinDepth = 0,
                                SizeScale = 0.75f, SpeedScale = 1.25f, DetectionBonus = 0f },
                new EnemyType { Name = "Normal", Cost = 2, Weight = 2f, MinDepth = 1,
                                SizeScale = 1f,    SpeedScale = 1f,    DetectionBonus = 1f },
                new EnemyType { Name = "Agir",   Cost = 4, Weight = 1f, MinDepth = 2,
                                SizeScale = 1.4f,  SpeedScale = 0.7f,  DetectionBonus = 2f },
            };

        /// <summary>Bütçe çarpanı. 1.5: harita başına düşman, tiplerden önceki sayıya en yakın (500 seed: 14.4 → 15.1).</summary>
        public float EnemyBudgetScale = 1.5f;
        public float EnemyGuardMargin = 2f;     // düşman odasının kaç hücre dışına kadar kovalar

        // Başlangıç hücresine Manhattan uzaklık. Öklid karşılığı en kötü durumda bunun 1/√2'si;
        // en büyük görüş menzilinden (EnemyDetectionBase + 4) BÜYÜK olmalı, yoksa oyuncu
        // doğduğu anda görülür ve kaçamadan ölür. 12 → 8.49 birim > 8.
        public int MinEnemyDistanceFromStart = 12;

        /// <summary>
        /// Seviyeye göre EnemySpeed çarpanı; liste biterse son değer sürer. Zorluğu asıl
        /// belirleyen bu: 300'er haritada düşmanı ikiye katlamak yakalanmayı neredeyse
        /// değiştirmedi (%13.3 → %13.7), hızı 2.2'den 2.8'e çıkarmak %49'a taşıdı.
        /// </summary>
        public System.Collections.Generic.List<float> LevelSpeedScale =
            new System.Collections.Generic.List<float> { 0.77f, 0.92f, 1.04f, 1.1f };

        /// <summary>Seviye başına hedeflenen yakalanma oranı (bot). Üretimi etkilemez; rapor ölçümle karşılaştırır.</summary>
        public System.Collections.Generic.List<float> LevelTargetCaught =
            new System.Collections.Generic.List<float> { 0.05f, 0.10f, 0.15f, 0.20f };

        /// <summary>
        /// Zorluk eğrisi: seviye arttıkça daha çok oda, daha çok ve daha hızlı düşman, daha az
        /// döngü (daha az kaçış yolu). Oyun da bot raporu da bunu kullanır; ayarın kendisi değişmez.
        /// </summary>
        public GeneratorConfig ForLevel(int level)
        {
            var c = (GeneratorConfig)MemberwiseClone();
            c.MaxRooms += level * 2;
            c.MinRooms += level;
            c.Width += level * 8;
            c.Height += level * 8;
            c.EnemyBase = (float)(c.EnemyBase + (float)(level * 0.3f));
            c.EnemyPerDifficulty = (float)(c.EnemyPerDifficulty + (float)(level * 0.5f));
            c.EnemySpeed = (float)(c.EnemySpeed * AtLevel(LevelSpeedScale, level, 1f));
            c.ExtraEdgeChance = System.Math.Max(0.05f, (float)(c.ExtraEdgeChance - (float)(level * 0.03f)));
            return c;
        }

        // Kaydırıcıdaki zorluğun uçları (0 ve 1). Hız asıl belirleyici, bütçe görünen farkı veriyor.
        public float EasySpeedScale = 0.7f, HardSpeedScale = 1.2f;
        public float EasyEnemyScale = 0.6f, HardEnemyScale = 1.8f;
        public int CellsPerExtraRoom = 3;       // 10 odadan sonra her oda haritayı bu kadar büyütür

        // İstenen zorlukta harita arama (DifficultySearch). Oyuncunun hızı 5; botlar bunun iki yanında.
        public int SearchCandidates = 40;
        public int SearchBots = 10;
        public float FastestBot = 5.5f, SlowestBot = 3.25f;

        /// <summary>
        /// Kaydırıcıdaki isteği üretim ayarına çevirir; ayarın kendisi değişmez. Hep görev grafı
        /// modunu kullanır: oda sayısını orada graf belirler, istenen sayı birebir tutar.
        /// </summary>
        public GeneratorConfig ForTarget(GenerationTarget t)
        {
            var c = (GeneratorConfig)MemberwiseClone();
            c.Mode = GenerationMode.MissionGraph;

            int rooms = System.Math.Max(GenerationTarget.MinRooms, System.Math.Min(GenerationTarget.MaxRooms, t.Rooms));
            int free = rooms - 2;                                   // 1 anahtar + 1 hazine odası sabit
            float linear = System.Math.Max(0f, System.Math.Min(1f, t.Linearity));
            int spine = 4 + (int)System.Math.Round((float)((free - 4) * linear));
            c.Mission = new MissionConfig
            {
                MinCriticalPath = spine, MaxCriticalPath = spine,
                LockKeyPairs = 1, TreasureCount = 1,
                SideBranches = free - spine,
                Cycles = System.Math.Max(0, System.Math.Min(GenerationTarget.MaxLoops, t.Loops)),
            };
            c.MinRooms = c.MaxRooms = rooms;

            int extra = System.Math.Max(0, rooms - 10) * CellsPerExtraRoom;
            c.Width += extra;
            c.Height += extra;

            float hard = System.Math.Max(0f, System.Math.Min(1f, t.Difficulty));
            c.EnemySpeed = (float)(EnemySpeed * (float)(EasySpeedScale + (float)((HardSpeedScale - EasySpeedScale) * hard)));
            c.EnemyPerDifficulty = (float)(EnemyPerDifficulty * (float)(EasyEnemyScale + (float)((HardEnemyScale - EasyEnemyScale) * hard)));
            return c;
        }

        /// <summary>Bu seviyede botun yakalanması istenen oran; liste boşsa -1.</summary>
        public float TargetCaught(int level) { return AtLevel(LevelTargetCaught, level, -1f); }

        private static float AtLevel(System.Collections.Generic.List<float> values, int level, float ifEmpty)
        {
            return values == null || values.Count == 0 ? ifEmpty : values[System.Math.Min(level, values.Count - 1)];
        }
    }

    /// <summary>Bir odanın görselleştirme için gereken anlık hali (tip sonradan değişiyor).</summary>
    public struct RoomShot
    {
        public int X, Y, W, H;
        public RoomType Type;
        public Cell Center;
    }

    /// <summary>
    /// Pipeline'ın bir adımındaki harita durumu. Aşama görselleştirici bunları sırayla çizer.
    /// Tiles kopyalanır çünkü üretici aynı diziyi değiştirmeye devam ediyor.
    /// </summary>
    public sealed class DungeonStep
    {
        public string Name;
        public Tile[,] Tiles;
        public readonly List<RoomShot> Rooms = new List<RoomShot>();
        public readonly List<Edge> Candidate = new List<Edge>();
        public readonly List<Edge> Mst = new List<Edge>();
        public readonly List<Edge> Loop = new List<Edge>();
        public readonly List<SpawnPoint> Spawns = new List<SpawnPoint>();
    }

    public class ValidationReport
    {
        public bool IsValid { get { return Errors.Count == 0; } }
        public readonly List<string> Errors = new List<string>();
    }

    public class DungeonMetrics
    {
        public int RoomCount;
        public int EdgeCount;
        public int LoopCount;           // Edge - (Room - 1)
        public int CriticalPathRooms;   // Start -> Boss oda sayısı
        public int CriticalPathCells;   // Start -> Boss hücre mesafesi (BFS)
        public float DeadEndRatio;      // derecesi 1 olan odaların oranı
        public float FloorCoverage;     // yürünebilir hücre / toplam hücre
        public int Attempts;            // kaçıncı denemede geçerli harita bulundu
        public double GenerationMs;

        public override string ToString()
        {
            return string.Format(
                "Rooms={0} Edges={1} Loops={2} CritPath={3} rooms/{4} cells DeadEnd={5:P0} Coverage={6:P1} Attempts={7} Time={8:F2}ms",
                RoomCount, EdgeCount, LoopCount, CriticalPathRooms, CriticalPathCells,
                DeadEndRatio, FloorCoverage, Attempts, GenerationMs);
        }
    }

    public class Dungeon
    {
        public ulong Seed;
        public int Width, Height;
        public Tile[,] Tiles;
        public readonly List<Room> Rooms = new List<Room>();
        public readonly List<Edge> Edges = new List<Edge>();          // açılan koridorlar = MST + döngüler

        // Görselleştirme için ara ürünler (Aşama 1.5 adım gösterici bunları çiziyor)
        public readonly List<Edge> CandidateEdges = new List<Edge>(); // Delaunay üçgenlemesi
        public readonly List<Edge> MstEdges = new List<Edge>();       // minimum kapsayan ağaç
        public readonly List<Edge> LoopEdges = new List<Edge>();      // ağaca geri eklenen döngü kenarları
        public readonly List<SpawnPoint> Spawns = new List<SpawnPoint>();
        public int StartRoomId = -1, BossRoomId = -1;
        public readonly List<DungeonStep> Steps = new List<DungeonStep>();   // CaptureSteps açıksa dolar
        public MissionGraph Mission;        // MissionGraph modunda dolu; oda i = düğüm i
        public ValidationReport Validation;
        public DungeonMetrics Metrics;

        public Dungeon(int w, int h) { Width = w; Height = h; Tiles = new Tile[w, h]; }

        /// <summary>
        /// Haritanın o anki halinden bir anlık görüntü üretir. Üretici aşama yakalarken
        /// kullanıyor; dışa aktarım da bitmiş haritadan tek adım çıkarmak için çağırıyor.
        /// Tiles kopyalanır çünkü üretici aynı diziyi değiştirmeye devam ediyor.
        /// </summary>
        public DungeonStep Snapshot(string name)
        {
            var step = new DungeonStep { Name = name, Tiles = (Tile[,])Tiles.Clone() };
            foreach (var r in Rooms)
                step.Rooms.Add(new RoomShot { X = r.X, Y = r.Y, W = r.W, H = r.H, Type = r.Type, Center = r.Center });
            step.Candidate.AddRange(CandidateEdges);
            step.Mst.AddRange(MstEdges);
            step.Loop.AddRange(LoopEdges);
            step.Spawns.AddRange(Spawns);
            return step;
        }

        /// <summary>Hücreyi içeren odanın indeksi; oda değilse -1. Oyuncunun
        /// hangi odada olduğunu bulmak için (grafta o düğüm vurgulanıyor).</summary>
        public int RoomIndexAt(int x, int y)
        {
            for (int i = 0; i < Rooms.Count; i++)
            {
                Room r = Rooms[i];
                if (x >= r.X && x < r.X + r.W && y >= r.Y && y < r.Y + r.H) return i;
            }
            return -1;
        }

        public bool InBounds(int x, int y) { return x >= 0 && y >= 0 && x < Width && y < Height; }

        public bool IsWalkable(int x, int y)
        {
            if (!InBounds(x, y)) return false;
            Tile t = Tiles[x, y];
            return t == Tile.Floor || t == Tile.Corridor || t == Tile.Door;
        }

        public Room StartRoom { get { return StartRoomId >= 0 ? Rooms[StartRoomId] : null; } }
        public Room BossRoom { get { return BossRoomId >= 0 ? Rooms[BossRoomId] : null; } }

        /// <summary>Debug için ASCII çıktı. # duvar, . zemin, , koridor, S/B/T oda merkezleri, e düşman, $ ödül.</summary>
        public string ToAscii()
        {
            char[,] c = new char[Width, Height];
            for (int x = 0; x < Width; x++)
                for (int y = 0; y < Height; y++)
                {
                    switch (Tiles[x, y])
                    {
                        case Tile.Floor: c[x, y] = '.'; break;
                        case Tile.Corridor: c[x, y] = ','; break;
                        case Tile.Wall: c[x, y] = '#'; break;
                        case Tile.Door: c[x, y] = '+'; break;
                        default: c[x, y] = ' '; break;
                    }
                }
            foreach (var s in Spawns)
                c[s.Cell.X, s.Cell.Y] = s.Kind == SpawnKind.Enemy ? 'e' : s.Kind == SpawnKind.Reward ? '$' : 'X';
            foreach (var r in Rooms)
            {
                var m = r.Center;
                if (r.Type == RoomType.Start) c[m.X, m.Y] = 'S';
                else if (r.Type == RoomType.Boss) c[m.X, m.Y] = 'B';
                else if (r.Type == RoomType.Treasure) c[m.X, m.Y] = 'T';
            }
            var sb = new System.Text.StringBuilder();
            for (int y = Height - 1; y >= 0; y--)
            {
                for (int x = 0; x < Width; x++) sb.Append(c[x, y]);
                sb.Append('\n');
            }
            return sb.ToString();
        }

        /// <summary>Determinizm testi için haritanın parmak izi.</summary>
        public ulong ContentHash()
        {
            ulong h = 14695981039346656037UL;
            for (int x = 0; x < Width; x++)
                for (int y = 0; y < Height; y++) { h ^= (byte)Tiles[x, y]; h *= 1099511628211UL; }
            foreach (var s in Spawns)
            {
                h ^= (ulong)(((long)s.TypeIndex << 32) | (long)((s.Cell.X << 16) | (s.Cell.Y << 4) | (int)s.Kind)); h *= 1099511628211UL;
            }
            return h;
        }
    }
}
