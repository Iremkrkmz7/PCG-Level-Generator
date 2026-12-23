using System.Collections.Generic;
using System.Diagnostics;

namespace PCG.Core
{
    /// <summary>
    /// Aşamalı zindan üreticisi:
    ///   1) PlaceRooms      – çakışmayan rastgele odalar
    ///   2) ConnectRooms    – MST (Prim) + ekstra kenarlar (döngüler)
    ///   3) Carve           – odaları ve L-koridorları grid'e işle
    ///   4) AssignRoomTypes – BFS derinliği; Start / Boss / Treasure kuralları
    ///   5) BuildWalls      – zemine komşu boş hücreler duvar olur
    ///   6) Populate        – derinliğe göre düşman bütçesi, ödüller, çıkış
    ///   7) Validate        – erişilebilirlik ve kural kontrolleri
    /// Geçersiz harita çıkarsa aynı seed'den türetilmiş yeni bir denemeyle tekrar dener.
    /// </summary>
    public class DungeonGenerator
    {
        private readonly GeneratorConfig _cfg;

        public DungeonGenerator(GeneratorConfig cfg) { _cfg = cfg; }

        public Dungeon Generate(ulong seed)
        {
            var sw = Stopwatch.StartNew();
            var root = new Rng(seed);
            Dungeon last = null;

            for (int attempt = 0; attempt < _cfg.MaxGenerationRetries; attempt++)
            {
                var attemptRng = root.Fork("attempt" + attempt);
                var d = GenerateOnce(seed, attemptRng);
                d.Validation = DungeonValidator.Validate(d, _cfg);
                last = d;
                if (d.Validation.IsValid)
                {
                    sw.Stop();
                    d.Metrics = DungeonAnalyzer.Compute(d);
                    d.Metrics.Attempts = attempt + 1;
                    d.Metrics.GenerationMs = sw.Elapsed.TotalMilliseconds;
                    return d;
                }
            }

            sw.Stop();
            last.Metrics = DungeonAnalyzer.Compute(last);
            last.Metrics.Attempts = _cfg.MaxGenerationRetries;
            last.Metrics.GenerationMs = sw.Elapsed.TotalMilliseconds;
            return last; // Validation.IsValid == false; çağıran taraf karar verir
        }

        private Dungeon GenerateOnce(ulong seed, Rng rng)
        {
            var d = new Dungeon(_cfg.Width, _cfg.Height) { Seed = seed };

            if (_cfg.Mode == GenerationMode.MissionGraph) return GenerateFromMission(d, rng);

            PlaceRooms(d, rng.Fork("rooms"));
            if (d.Rooms.Count < 2) return d;
            PickShapes(d, rng.Fork("shapes"));

            // Odalar burada kazılıyor (koridorlardan önce) ki 1. adımın anlık görüntüsünde
            // gerçek oda zeminleri olsun. Bölge görselleştirmesi ancak böyle anlam kazanıyor:
            // 12 ayrı bölge -> koridorlar açılınca 1 bölge.
            CarveRooms(d);
            Capture(d, "1. Odalar");

            ConnectRooms(d, rng.Fork("edges"));          // içinde Delaunay/MST/Döngü yakalanıyor
            Carve(d, rng.Fork("carve"));
            Capture(d, "5. Koridorlar (A*)");

            AssignRoomTypes(d, rng.Fork("types"));
            Capture(d, "6. Oda tipleri");

            BuildWalls(d);
            Capture(d, "7. Duvarlar");

            Populate(d, rng.Fork("population"));
            Capture(d, "8. Yerleşim");
            return d;
        }

        /// <summary>
        /// Aşama 2 yolu: önce görev grafı, sonra yerleşim. Classic'ten farkı ilk iki
        /// adım — odalar grafın şekline göre konuyor ve koridorlar yalnızca graf
        /// kenarları boyunca açılıyor. Delaunay ve MST burada hiç çalışmıyor:
        /// bağlantıyı yapı belirliyor, uzay değil.
        /// Fork adları Classic ile aynı; yalnızca "mission" eklendi.
        /// </summary>
        private Dungeon GenerateFromMission(Dungeon d, Rng rng)
        {
            d.Mission = MissionGraphBuilder.Build(_cfg.Mission, rng.Fork("mission"));
            if (!MissionLayout.Place(d, d.Mission, _cfg, rng.Fork("rooms"))) return d;

            // Tipler graftan belli; şekil seçimi tipe bağlı olduğu için kazımadan
            // ÖNCE işaretleniyor. Derinlik ve zorluk sonra, kenarlar kurulunca.
            TagTypesFromMission(d);
            PickShapes(d, rng.Fork("shapes"));
            CarveRooms(d);
            Capture(d, "1. Odalar (graf yerleşimi)");

            // Kenarlar doğrudan graftan: graf kenarı olmayan odalar arasında koridor yok
            var used = new HashSet<long>();
            foreach (MissionEdge e in d.Mission.Edges)
            {
                if (used.Contains(Key(e.From, e.To))) continue;      // aynı çift iki kez bağlanmasın
                AddEdge(d, new Edge(e.From, e.To,
                        Manhattan(d.Rooms[e.From].Center, d.Rooms[e.To].Center)), used);
            }
            Capture(d, "2. Graf kenarlari");

            CarveMissionCorridors(d);

            // Anahtar kapıyla AYNI adımda konsun. Önce kapı 3. adımda, anahtar 6. adımda
            // çıkıyordu; aradaki adımlarda "kapı var ama anahtar yok" görünüyor ve
            // haritanın çözülemez olduğu izlenimi veriyordu.
            PlaceKeys(d);
            Capture(d, "3. Koridorlar (A*), kapi ve anahtar");

            AssignTypesFromMission(d);
            Capture(d, "4. Oda tipleri");

            BuildWalls(d);
            Capture(d, "5. Duvarlar");

            Populate(d, rng.Fork("population"));
            Capture(d, "6. Yerlesim");
            return d;
        }

        /// <summary>
        /// Koridorları açar; kilitli graf kenarlarının üstüne kapı koyar. Kapı,
        /// yolun ortasındaki bir koridor hücresine konur — oda içine denk gelmesin.
        /// </summary>
        private void CarveMissionCorridors(Dungeon d)
        {
            var roomAt = new int[d.Width, d.Height];
            for (int x = 0; x < d.Width; x++)
                for (int y = 0; y < d.Height; y++)
                    roomAt[x, y] = -1;

            foreach (var r in d.Rooms)
                for (int x = r.X; x < r.X + r.W; x++)
                    for (int y = r.Y; y < r.Y + r.H; y++)
                        if (r.IsFloorAt(x, y)) roomAt[x, y] = r.Id;

            // İki geçiş. Kapılar ancak BÜTÜN koridorlar açıldıktan sonra konabilir:
            // tek geçişte, kapıyı test ederken haritanın geri kalanı henüz kazılmamış
            // oluyor ve anahtar odası "zaten erişilemez" görünüyordu — kontrol boşa
            // çıkıyor, 300 haritanın 25'inde anahtarın önü kesiliyordu.
            var pathfinder = new CorridorPathfinder(d, _cfg, roomAt);
            var lockedPaths = new List<KeyValuePair<MissionEdge, List<Cell>>>();

            foreach (MissionEdge e in d.Mission.Edges)
            {
                var path = new List<Cell>();
                pathfinder.Carve(d.Rooms[e.From].Center, d.Rooms[e.To].Center, e.From, e.To, path);
                if (e.Kind == EdgeKind.Locked)
                    lockedPaths.Add(new KeyValuePair<MissionEdge, List<Cell>>(e, path));
            }

            foreach (var pair in lockedPaths) PlaceDoor(d, pair.Value, pair.Key);
        }

        /// <summary>
        /// Kilitli kenarın yoluna kapı koyar. Hangi hücre olduğu önemli: A* koridorları
        /// yeniden kullandığı için anahtara giden yol kilitli yolla hücre paylaşabiliyor.
        /// Ortadaki hücreye körlemesine kapı koyunca anahtarın da önü kesiliyordu —
        /// 300 haritanın 25'inde anahtar ulaşılamaz hale geliyordu.
        ///
        /// Çözüm: adayları ortadan dışa doğru dene, kapatınca anahtar odası hâlâ
        /// erişilebilir kalan ilkini seç.
        /// </summary>
        private static void PlaceDoor(Dungeon d, List<Cell> path, MissionEdge e)
        {
            // StartRoom henüz atanmadı (AssignTypesFromMission sonra çalışıyor);
            // başlangıç odasını graftan al.
            int startIdx = d.Mission.StartId;
            bool canTest = startIdx >= 0 && startIdx < d.Rooms.Count;

            Cell keyRoom = default(Cell);
            bool hasKey = canTest && KeyRoomCenter(d, e.KeyId, out keyRoom);

            // Ortadan dışa doğru sıralı adaylar
            var order = new List<int>();
            for (int step = 0; step < path.Count; step++)
            {
                int i = path.Count / 2 + ((step % 2 == 0) ? step / 2 : -(step / 2 + 1));
                if (i >= 0 && i < path.Count) order.Add(i);
            }

            int fallback = -1;
            foreach (int i in order)
            {
                Cell c = path[i];
                if (d.Tiles[c.X, c.Y] != Tile.Corridor) continue;
                if (fallback < 0) fallback = i;
                if (!hasKey) { fallback = i; break; }

                // Burayı kapatınca anahtara hâlâ gidilebiliyor mu
                d.Tiles[c.X, c.Y] = Tile.Wall;
                bool keyStillReachable =
                    DungeonValidator.DistanceField(d, d.Rooms[startIdx].Center)[keyRoom.X, keyRoom.Y] >= 0;
                d.Tiles[c.X, c.Y] = Tile.Corridor;

                if (!keyStillReachable) continue;
                fallback = i;
                break;
            }

            if (fallback < 0) return;               // koridorsuz bitişik odalar: kapı konamaz

            Cell door = path[fallback];
            d.Tiles[door.X, door.Y] = Tile.Door;
            d.Spawns.Add(new SpawnPoint { Kind = SpawnKind.Door, Cell = door, RoomId = e.To, KeyId = e.KeyId });
        }

        /// <summary>Verilen anahtarı taşıyan düğümün odasının merkezi.</summary>
        private static bool KeyRoomCenter(Dungeon d, int keyId, out Cell center)
        {
            for (int i = 0; i < d.Rooms.Count && i < d.Mission.Nodes.Count; i++)
            {
                MissionNode node = d.Mission.Nodes[i];
                if (node.Kind != NodeKind.Key || node.KeyId != keyId) continue;
                center = d.Rooms[i].Center;
                return true;
            }
            center = default(Cell);
            return false;
        }

        /// <summary>Yalnızca tipleri işaretler; kazımadan önce şekil seçebilmek için ayrıldı.</summary>
        private static void TagTypesFromMission(Dungeon d)
        {
            for (int i = 0; i < d.Rooms.Count && i < d.Mission.Nodes.Count; i++)
            {
                switch (d.Mission.Nodes[i].Kind)
                {
                    case NodeKind.Start: d.Rooms[i].Type = RoomType.Start; d.StartRoomId = i; break;
                    case NodeKind.Boss: d.Rooms[i].Type = RoomType.Boss; d.BossRoomId = i; break;
                    case NodeKind.Treasure: d.Rooms[i].Type = RoomType.Treasure; break;
                    default: d.Rooms[i].Type = RoomType.Normal; break;
                }
            }
        }

        /// <summary>Oda tipleri graftan gelir; derinlik ve zorluk yine BFS ile hesaplanır.</summary>
        private void AssignTypesFromMission(Dungeon d)
        {
            TagTypesFromMission(d);

            if (d.StartRoomId < 0 || d.BossRoomId < 0) return;

            foreach (var r in d.Rooms) r.Depth = -1;
            var q = new Queue<int>();
            d.Rooms[d.StartRoomId].Depth = 0; q.Enqueue(d.StartRoomId);
            int maxDepth = 0;
            while (q.Count > 0)
            {
                var cur = d.Rooms[q.Dequeue()];
                foreach (int nb in cur.Neighbors)
                {
                    var r = d.Rooms[nb];
                    if (r.Depth >= 0) continue;
                    r.Depth = cur.Depth + 1;
                    if (r.Depth > maxDepth) maxDepth = r.Depth;
                    q.Enqueue(nb);
                }
            }
            foreach (var r in d.Rooms)
            {
                if (r.Depth < 0) r.Depth = 0;
                r.Difficulty = maxDepth == 0 ? 0f : (float)r.Depth / maxDepth;
            }
        }

        /// <summary>Anahtar düğümlerinin odasına anahtar spawn'ı koyar.</summary>
        private static void PlaceKeys(Dungeon d)
        {
            for (int i = 0; i < d.Rooms.Count && i < d.Mission.Nodes.Count; i++)
            {
                MissionNode node = d.Mission.Nodes[i];
                if (node.Kind != NodeKind.Key) continue;

                d.Spawns.Add(new SpawnPoint
                {
                    Kind = SpawnKind.Key, Cell = d.Rooms[i].Center, RoomId = i, KeyId = node.KeyId
                });
            }
        }

        /// <summary>
        /// Pipeline'ın o anki halini saklar. CaptureSteps kapalıysa tek bir bool
        /// kontrolü dışında hiçbir şey yapmaz — toplu testler yavaşlamasın.
        /// </summary>
        private void Capture(Dungeon d, string name)
        {
            if (!_cfg.CaptureSteps) return;
            d.Steps.Add(d.Snapshot(name));
        }

        // ---------- 1) Oda yerleştirme ----------
        private void PlaceRooms(Dungeon d, Rng rng)
        {
            for (int i = 0; i < _cfg.RoomAttempts && d.Rooms.Count < _cfg.MaxRooms; i++)
            {
                int w = rng.Range(_cfg.MinRoomSize, _cfg.MaxRoomSize + 1);
                int h = rng.Range(_cfg.MinRoomSize, _cfg.MaxRoomSize + 1);
                // kenarlarda duvar için 1 hücre boşluk bırak
                int x = rng.Range(1, d.Width - w - 1);
                int y = rng.Range(1, d.Height - h - 1);
                var r = new Room { X = x, Y = y, W = w, H = h };

                bool ok = true;
                foreach (var o in d.Rooms)
                    if (r.Overlaps(o, _cfg.RoomPadding)) { ok = false; break; }
                if (!ok) continue;

                r.Id = d.Rooms.Count;
                d.Rooms.Add(r);
            }
        }

        // ---------- 2) Bağlantı: Delaunay adayları -> MST + döngüler ----------
        private void ConnectRooms(Dungeon d, Rng rng)
        {
            int n = d.Rooms.Count;

            // Adaylar Delaunay'den: her oda yalnızca uzaysal komşularıyla eşleşir.
            // Tam graf kullanılınca MST bazen haritayı boydan boya geçen koridorlar seçiyordu.
            var centers = new List<Cell>(n);
            for (int i = 0; i < n; i++) centers.Add(d.Rooms[i].Center);

            var all = Delaunay.Edges(centers);

            // Yedek: 3'ten az oda ya da tüm merkezler aynı doğruda ise üçgen oluşmaz.
            // Bağlantısız harita üretmektense tam grafa düşeriz (doğrulayıcı zaten
            // erişilebilirliği şart koşuyor).
            if (all.Count == 0) all = CompleteGraph(d, n);

            d.CandidateEdges.AddRange(all);
            Capture(d, "2. Delaunay adayları");

            // Prim: her adımda ağaca en kısa kenarla yeni oda ekle
            var inTree = new bool[n];
            inTree[0] = true;
            var used = new HashSet<long>();
            for (int k = 1; k < n; k++)
            {
                int best = -1;
                for (int i = 0; i < all.Count; i++)
                {
                    var e = all[i];
                    if (inTree[e.A] == inTree[e.B]) continue;
                    if (best < 0 || e.Length < all[best].Length) best = i;
                }

                // Delaunay bağlı bir graf olduğu için normalde buraya düşülmez;
                // sayısal uç durumda ağaç yarım kalmasın diye tam grafa geçeriz.
                if (best < 0)
                {
                    all = CompleteGraph(d, n);
                    d.CandidateEdges.Clear();
                    d.CandidateEdges.AddRange(all);
                    k--;
                    continue;
                }

                var chosen = all[best];
                inTree[chosen.A] = inTree[chosen.B] = true;
                d.MstEdges.Add(chosen);
                AddEdge(d, chosen, used);
            }

            Capture(d, "3. MST");

            // Döngüler: MST'ye girmemiş Delaunay kenarlarından bazıları geri eklenir.
            // Adaylar zaten yerel olduğu için eski "çok uzun kenarı atla" filtresi gereksiz.
            var rest = new List<Edge>();
            foreach (var e in all) if (!used.Contains(Key(e.A, e.B))) rest.Add(e);
            rest.Sort(delegate (Edge x, Edge y)
            {
                if (x.Length != y.Length) return x.Length.CompareTo(y.Length);
                if (x.A != y.A) return x.A.CompareTo(y.A);
                return x.B.CompareTo(y.B);
            });

            foreach (var e in rest)
            {
                if (used.Contains(Key(e.A, e.B))) continue;
                if (!rng.Chance(_cfg.ExtraEdgeChance)) continue;
                d.LoopEdges.Add(e);
                AddEdge(d, e, used);
            }

            Capture(d, "4. Döngü kenarları");
        }

        /// <summary>Delaunay kullanılamadığında yedek aday kümesi: bütün oda çiftleri.</summary>
        private static List<Edge> CompleteGraph(Dungeon d, int n)
        {
            var all = new List<Edge>();
            for (int a = 0; a < n; a++)
                for (int b = a + 1; b < n; b++)
                    all.Add(new Edge(a, b, Manhattan(d.Rooms[a].Center, d.Rooms[b].Center)));
            return all;
        }

        private static long Key(int a, int b) { return a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a; }

        private static void AddEdge(Dungeon d, Edge e, HashSet<long> used)
        {
            used.Add(Key(e.A, e.B));
            d.Edges.Add(e);
            d.Rooms[e.A].Neighbors.Add(e.B);
            d.Rooms[e.B].Neighbors.Add(e.A);
        }

        /// <summary>Oda dikdörtgenlerini grid'e zemin olarak işler. Koridorlardan önce çalışır.</summary>
        private static void CarveRooms(Dungeon d)
        {
            foreach (var r in d.Rooms)
                for (int x = r.X; x < r.X + r.W; x++)
                    for (int y = r.Y; y < r.Y + r.H; y++)
                        if (r.IsFloorAt(x, y)) d.Tiles[x, y] = Tile.Floor;
        }

        /// <summary>
        /// Oda şekillerini seçer. Kazımadan önce çalışmalı; tip bilgisi varsa
        /// (MissionGraph modunda graftan geliyor) ona göre, yoksa genel seçim.
        /// </summary>
        private static void PickShapes(Dungeon d, Rng rng)
        {
            foreach (var r in d.Rooms) r.Shape = RoomShapes.Pick(r.Type, r.W, r.H, rng);
        }

        // ---------- 3) Grid'e işleme ----------
        private void Carve(Dungeon d, Rng rng)
        {
            // Hangi hücre hangi odaya ait: A* "yabancı oda"yı ayırt edebilsin diye
            var roomAt = new int[d.Width, d.Height];
            for (int x = 0; x < d.Width; x++)
                for (int y = 0; y < d.Height; y++)
                    roomAt[x, y] = -1;

            foreach (var r in d.Rooms)
                for (int x = r.X; x < r.X + r.W; x++)
                    for (int y = r.Y; y < r.Y + r.H; y++)
                        if (r.IsFloorAt(x, y)) roomAt[x, y] = r.Id;

            // Koridorlar A* ile açılır. Kenar sırası sabit olduğu için sonuç deterministik;
            // sıra önemli çünkü her yol kendinden öncekileri yeniden kullanabiliyor.
            var pathfinder = new CorridorPathfinder(d, _cfg, roomAt);
            foreach (var e in d.Edges)
                pathfinder.Carve(d.Rooms[e.A].Center, d.Rooms[e.B].Center, e.A, e.B);
        }

        private static void CarveH(Dungeon d, int x0, int x1, int y)
        {
            for (int x = System.Math.Min(x0, x1); x <= System.Math.Max(x0, x1); x++)
                if (d.Tiles[x, y] == Tile.Empty) d.Tiles[x, y] = Tile.Corridor;
        }

        private static void CarveV(Dungeon d, int y0, int y1, int x)
        {
            for (int y = System.Math.Min(y0, y1); y <= System.Math.Max(y0, y1); y++)
                if (d.Tiles[x, y] == Tile.Empty) d.Tiles[x, y] = Tile.Corridor;
        }

        // ---------- 4) Oda tipleri (kurallar) ----------
        private void AssignRoomTypes(Dungeon d, Rng rng)
        {
            // Kural: Start bir çıkmaz uç (derece 1) olsun ki geri dönüş hissi olmasın; yoksa rastgele.
            var leaves = d.Rooms.FindAll(r => r.Neighbors.Count == 1);
            var start = leaves.Count > 0 ? leaves[rng.Range(0, leaves.Count)] : d.Rooms[rng.Range(0, d.Rooms.Count)];
            start.Type = RoomType.Start;
            d.StartRoomId = start.Id;

            // BFS ile her odanın Start'a uzaklığı
            foreach (var r in d.Rooms) r.Depth = -1;
            var q = new Queue<int>();
            start.Depth = 0; q.Enqueue(start.Id);
            int maxDepth = 0;
            while (q.Count > 0)
            {
                var cur = d.Rooms[q.Dequeue()];
                foreach (int nb in cur.Neighbors)
                {
                    var r = d.Rooms[nb];
                    if (r.Depth >= 0) continue;
                    r.Depth = cur.Depth + 1;
                    if (r.Depth > maxDepth) maxDepth = r.Depth;
                    q.Enqueue(nb);
                }
            }
            foreach (var r in d.Rooms) r.Difficulty = maxDepth == 0 ? 0f : (float)r.Depth / maxDepth;

            // Kural: Boss en derin oda
            Room boss = null;
            foreach (var r in d.Rooms)
                if (r != start && (boss == null || r.Depth > boss.Depth)) boss = r;
            boss.Type = RoomType.Boss;
            d.BossRoomId = boss.Id;

            // Kural: Treasure odaları Start/Boss olmayan çıkmaz uçlar; derin olan önce
            var candidates = d.Rooms.FindAll(r => r.Type == RoomType.Normal && r.Neighbors.Count == 1);
            candidates.Sort((a, b) => b.Depth.CompareTo(a.Depth));
            foreach (var r in candidates)
                if (RoomRules.Allows(d, r, RoomType.Treasure, _cfg.RoomRules)) r.Type = RoomType.Treasure;
        }

        // ---------- 5) Duvarlar ----------
        private static void BuildWalls(Dungeon d)
        {
            for (int x = 0; x < d.Width; x++)
                for (int y = 0; y < d.Height; y++)
                {
                    if (d.Tiles[x, y] != Tile.Empty) continue;
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dy = -1; dy <= 1; dy++)
                            if (d.IsWalkable(x + dx, y + dy)) { d.Tiles[x, y] = Tile.Wall; goto next; }
                    next:;
                }
        }

        // ---------- 6) Popülasyon ----------
        private void Populate(Dungeon d, Rng rng)
        {
            var start = d.StartRoom.Center;
            foreach (var r in d.Rooms)
            {
                var taken = new HashSet<long>();
                int tier = 1 + (int)(r.Difficulty * 3f);   // 1..4

                if (r.Type == RoomType.Boss)
                {
                    d.Spawns.Add(new SpawnPoint { Kind = SpawnKind.Exit, Cell = r.Center, RoomId = r.Id });
                    taken.Add(Key(r.Center.X, r.Center.Y));
                }

                if (r.Type == RoomType.Treasure || r.Type == RoomType.Boss)
                {
                    Cell c;
                    if (TryRandomInterior(r, rng, taken, out c))
                        d.Spawns.Add(new SpawnPoint { Kind = SpawnKind.Reward, Cell = c, RoomId = r.Id, Tier = tier });
                }

                if (r.Type == RoomType.Start) continue;   // Kural: başlangıç odası güvenli

                float density = _cfg.EnemyBase + r.Difficulty * _cfg.EnemyPerDifficulty;

                // Oda ne kadar küçükse o kadar az düşman: kaçacak yer kalsın
                int cap = _cfg.CellsPerEnemy > 0 ? InteriorFloor(r) / _cfg.CellsPerEnemy : int.MaxValue;

                // Oda bütçesiyle düşman "satın alınır": pahalı gelen odada sayı azalır
                int money = (int)System.Math.Round(density * _cfg.EnemyBudgetScale);
                for (int i = 0; i < cap && money > 0; i++)
                {
                    Cell c;
                    if (!TryRandomInterior(r, rng, taken, out c)) break;

                    int type = PickEnemy(money, r.Depth, Manhattan(c, start), rng);
                    if (type < 0) continue;                       // bu hücreye uygun düşman yok
                    money -= System.Math.Max(1, _cfg.EnemyTypes[type].Cost);
                    d.Spawns.Add(new SpawnPoint { Kind = SpawnKind.Enemy, Cell = c, RoomId = r.Id, Tier = tier, TypeIndex = type });
                }
            }
        }

        /// <summary>
        /// Paranın yettiği, bu derinlikte çıkabilen ve oyuncuyu doğduğu anda göremeyecek
        /// kadar uzak tiplerden ağırlıklı rastgele seçer. Uygun tip yoksa -1.
        /// </summary>
        private int PickEnemy(int money, int depth, int distanceToStart, Rng rng)
        {
            float total = 0f;
            foreach (var t in _cfg.EnemyTypes) if (CanBuy(t, money, depth, distanceToStart)) total += t.Weight;
            if (total <= 0f) return -1;

            float roll = rng.Value() * total;
            int last = -1;
            for (int i = 0; i < _cfg.EnemyTypes.Count; i++)
            {
                if (!CanBuy(_cfg.EnemyTypes[i], money, depth, distanceToStart)) continue;
                last = i;
                roll -= _cfg.EnemyTypes[i].Weight;
                if (roll < 0f) break;
            }
            return last;
        }

        private bool CanBuy(EnemyType t, int money, int depth, int distanceToStart)
        {
            // Daha uzağı gören tip Start'tan o kadar daha uzakta doğar (Manhattan = Öklid * √2, en kötü durum)
            int minDistance = _cfg.MinEnemyDistanceFromStart + (int)System.Math.Ceiling(t.DetectionBonus * 1.4143f);
            return t.Weight > 0f && t.Cost <= money && depth >= t.MinDepth && distanceToStart >= minDistance;
        }

        /// <summary>Odanın kenara yapışık olmayan zemin hücreleri; şeklin kesik kısmı sayılmaz.</summary>
        private static int InteriorFloor(Room r)
        {
            int n = 0;
            for (int x = r.X + 1; x < r.X + r.W - 1; x++)
                for (int y = r.Y + 1; y < r.Y + r.H - 1; y++)
                    if (r.IsFloorAt(x, y)) n++;
            return n;
        }

        /// <summary>Oda içinde, kenara yapışık olmayan, boş bir hücre seçer.</summary>
        private static bool TryRandomInterior(Room r, Rng rng, HashSet<long> taken, out Cell cell)
        {
            for (int t = 0; t < 20; t++)
            {
                int x = rng.Range(r.X + 1, r.X + r.W - 1);
                int y = rng.Range(r.Y + 1, r.Y + r.H - 1);
                if (!r.IsFloorAt(x, y)) continue;                 // şekil deliği: spawn konamaz
                if (taken.Add(Key(x, y))) { cell = new Cell(x, y); return true; }
            }
            cell = default(Cell);
            return false;
        }

        internal static int Manhattan(Cell a, Cell b) { return System.Math.Abs(a.X - b.X) + System.Math.Abs(a.Y - b.Y); }
    }
}
