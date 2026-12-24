using System.Collections.Generic;
using System.Diagnostics;

namespace PCG.Core
{
    /// <summary>
    /// Dungeon generator that works in stages:
    ///   1) PlaceRooms      - random rooms that do not overlap
    ///   2) ConnectRooms    - MST (Prim) + extra edges (loops)
    ///   3) Carve           - write rooms and A* corridors to the grid
    ///   4) AssignRoomTypes - BFS depth; Start / Boss / Treasure rules
    ///   5) BuildWalls      - empty cells next to floor become walls
    ///   6) Populate        - enemy budget by depth, rewards, exit
    ///   7) Validate        - reachability and rule checks
    /// If the map is invalid, it tries again with a new attempt derived from the same seed.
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
            return last; // Validation.IsValid == false; the caller decides what to do
        }

        private Dungeon GenerateOnce(ulong seed, Rng rng)
        {
            var d = new Dungeon(_cfg.Width, _cfg.Height) { Seed = seed };

            if (_cfg.Mode == GenerationMode.MissionGraph) return GenerateFromMission(d, rng);

            PlaceRooms(d, rng.Fork("rooms"));
            if (d.Rooms.Count < 2) return d;
            PickShapes(d, rng.Fork("shapes"));

            // Rooms are carved here, before corridors, so that the snapshot of step 1 has real
            // room floors. Only then does the region view make sense:
            // 12 separate regions -> 1 region once the corridors are open.
            CarveRooms(d);
            Capture(d, "1. Rooms");

            ConnectRooms(d, rng.Fork("edges"));          // Delaunay/MST/loop steps are captured inside
            Carve(d, rng.Fork("carve"));
            Capture(d, "5. Corridors (A*)");

            AssignRoomTypes(d, rng.Fork("types"));
            Capture(d, "6. Room types");

            BuildWalls(d);
            Capture(d, "7. Walls");

            Populate(d, rng.Fork("population"));
            Capture(d, "8. Placement");
            return d;
        }

        /// <summary>
        /// The mission graph way: graph first, layout second. Only the first two steps differ from
        /// Classic: rooms are placed to fit the graph, and corridors are carved only along its
        /// edges. Delaunay and MST are not used here:
        /// structure decides the connections, not space.
        /// Fork names are the same as in Classic; only "mission" was added.
        /// </summary>
        private Dungeon GenerateFromMission(Dungeon d, Rng rng)
        {
            d.Mission = MissionGraphBuilder.Build(_cfg.Mission, rng.Fork("mission"));
            if (!MissionLayout.Place(d, d.Mission, _cfg, rng.Fork("rooms"))) return d;

            // Types are known from the graph. Shape depends on type, so types are marked
            // BEFORE carving. Depth and difficulty come later, once the edges exist.
            TagTypesFromMission(d);
            PickShapes(d, rng.Fork("shapes"));
            CarveRooms(d);
            Capture(d, "1. Rooms (graph layout)");

            // Edges come straight from the graph: no corridor between rooms without a graph edge
            var used = new HashSet<long>();
            foreach (MissionEdge e in d.Mission.Edges)
            {
                if (used.Contains(Key(e.From, e.To))) continue;      // do not connect the same pair twice
                AddEdge(d, new Edge(e.From, e.To,
                        Manhattan(d.Rooms[e.From].Center, d.Rooms[e.To].Center)), used);
            }
            Capture(d, "2. Graph edges");

            CarveMissionCorridors(d);

            // Place the key in the SAME step as the door. The door used to appear in step 3 and the
            // key in step 6, so the steps between showed a door without a key and the map
            // looked unsolvable.
            PlaceKeys(d);
            Capture(d, "3. Corridors (A*), door and key");

            AssignTypesFromMission(d);
            Capture(d, "4. Room types");

            BuildWalls(d);
            Capture(d, "5. Walls");

            Populate(d, rng.Fork("population"));
            Capture(d, "6. Placement");
            return d;
        }

        /// <summary>
        /// Carves corridors, then puts doors on the locked graph edges. A door goes on a
        /// corridor cell, never inside a room.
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

            var pathfinder = new CorridorPathfinder(d, _cfg, roomAt);
            pathfinder.SeparateZones(LockZones(d));

            // First each zone's own corridors, then the locked ones that join zones
            for (int pass = 0; pass < 2; pass++)
                foreach (MissionEdge e in d.Mission.Edges)
                    if ((e.Kind == EdgeKind.Locked) == (pass == 1))
                        pathfinder.Carve(d.Rooms[e.From].Center, d.Rooms[e.To].Center, e.From, e.To);

            // Doors only after ALL corridors are carved: which cell really cuts the way
            // depends on where corridors merge.
            PlaceDoors(d, roomAt);
        }

        /// <summary>Zone of each room: bit mask of the keys needed to get there.</summary>
        private static int[] LockZones(Dungeon d)
        {
            var zones = new int[d.Rooms.Count];
            foreach (int key in LockCounts(d).Keys)
            {
                bool[] beyond = BeyondLock(d, key);
                for (int i = 0; i < zones.Length; i++) if (beyond[i]) zones[i] |= 1 << key;
            }
            return zones;
        }

        /// <summary>Key number -> how many edges it opens.</summary>
        private static SortedDictionary<int, int> LockCounts(Dungeon d)
        {
            var counts = new SortedDictionary<int, int>();
            foreach (MissionEdge e in d.Mission.Edges)
            {
                if (e.Kind != EdgeKind.Locked) continue;
                int n;
                counts.TryGetValue(e.KeyId, out n);
                counts[e.KeyId] = n + 1;
            }
            return counts;
        }

        /// <summary>Rooms that cannot be reached without this key, even with all the others in hand.</summary>
        private static bool[] BeyondLock(Dungeon d, int key)
        {
            var others = new HashSet<int>(LockCounts(d).Keys);
            others.Remove(key);
            bool[] beyond = d.Mission.Reachable(others);
            for (int i = 0; i < beyond.Length; i++) beyond[i] = !beyond[i];
            return beyond;
        }

        /// <summary>
        /// For each key: separates, on the map too, the rooms the graph says cannot be reached
        /// without it. If that is not possible, no door is placed and the validator rejects the map.
        /// </summary>
        private static void PlaceDoors(Dungeon d, int[,] roomAt)
        {
            foreach (var pair in LockCounts(d))
            {
                bool[] beyond = BeyondLock(d, pair.Key);
                List<Cell> cut = DoorPlacer.FindCut(d, roomAt, beyond, pair.Value);
                if (cut == null) continue;

                int room = System.Array.IndexOf(beyond, true);
                foreach (Cell c in cut)
                {
                    d.Tiles[c.X, c.Y] = Tile.Door;
                    d.Spawns.Add(new SpawnPoint { Kind = SpawnKind.Door, Cell = c, RoomId = room, KeyId = pair.Key });
                }
            }
        }

        /// <summary>Only marks the types; kept separate so shapes can be chosen before carving.</summary>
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

        /// <summary>Room types come from the graph; depth and difficulty still come from BFS.</summary>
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

        /// <summary>Puts a key spawn in the room of each key node.</summary>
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
        /// Stores the current state of the pipeline. With CaptureSteps off it does nothing
        /// beyond one bool check, so batch tests are not slowed down.
        /// </summary>
        private void Capture(Dungeon d, string name)
        {
            if (!_cfg.CaptureSteps) return;
            d.Steps.Add(d.Snapshot(name));
        }

        // ---------- 1) Room placement ----------
        private void PlaceRooms(Dungeon d, Rng rng)
        {
            for (int i = 0; i < _cfg.RoomAttempts && d.Rooms.Count < _cfg.MaxRooms; i++)
            {
                int w = rng.Range(_cfg.MinRoomSize, _cfg.MaxRoomSize + 1);
                int h = rng.Range(_cfg.MinRoomSize, _cfg.MaxRoomSize + 1);
                // leave 1 cell at the edges for walls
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

        // ---------- 2) Connections: Delaunay candidates -> MST + loops ----------
        private void ConnectRooms(Dungeon d, Rng rng)
        {
            int n = d.Rooms.Count;

            // Candidates come from Delaunay: each room is paired only with its spatial neighbours.
            // With the complete graph, the MST sometimes chose corridors right across the map.
            var centers = new List<Cell>(n);
            for (int i = 0; i < n; i++) centers.Add(d.Rooms[i].Center);

            var all = Delaunay.Edges(centers);

            // Fallback: with fewer than 3 rooms, or all centres on one line, there are no triangles.
            // The complete graph is better than a disconnected map (the validator requires
            // everything to be reachable anyway).
            if (all.Count == 0) all = CompleteGraph(d, n);

            d.CandidateEdges.AddRange(all);
            Capture(d, "2. Delaunay candidates");

            // Prim: at each step, add the new room with the shortest edge to the tree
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

                // Delaunay is connected, so this is not normally reached; in a numerical edge case,
                // switch to the complete graph so the tree is not left unfinished.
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

            // Loops: some Delaunay edges that are not in the MST are added back.
            // Candidates are already local, so the old "skip very long edges" filter is not needed.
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

            Capture(d, "4. Loop edges");
        }

        /// <summary>Fallback candidates when Delaunay cannot be used: every pair of rooms.</summary>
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

        /// <summary>Writes the rooms to the grid as floor. Runs before corridors.</summary>
        private static void CarveRooms(Dungeon d)
        {
            foreach (var r in d.Rooms)
                for (int x = r.X; x < r.X + r.W; x++)
                    for (int y = r.Y; y < r.Y + r.H; y++)
                        if (r.IsFloorAt(x, y)) d.Tiles[x, y] = Tile.Floor;
        }

        /// <summary>
        /// Chooses room shapes. Must run before carving. Uses the room type if it is known
        /// (it comes from the graph in MissionGraph mode), otherwise a general choice.
        /// </summary>
        private static void PickShapes(Dungeon d, Rng rng)
        {
            foreach (var r in d.Rooms) r.Shape = RoomShapes.Pick(r.Type, r.W, r.H, rng);
        }

        // ---------- 3) Writing to the grid ----------
        private void Carve(Dungeon d, Rng rng)
        {
            // Which cell belongs to which room, so A* can tell "another room" apart
            var roomAt = new int[d.Width, d.Height];
            for (int x = 0; x < d.Width; x++)
                for (int y = 0; y < d.Height; y++)
                    roomAt[x, y] = -1;

            foreach (var r in d.Rooms)
                for (int x = r.X; x < r.X + r.W; x++)
                    for (int y = r.Y; y < r.Y + r.H; y++)
                        if (r.IsFloorAt(x, y)) roomAt[x, y] = r.Id;

            // Corridors are carved with A*. The edge order is fixed, so the result is deterministic;
            // order matters because each route can reuse the ones before it.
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

        // ---------- 4) Room types (rules) ----------
        private void AssignRoomTypes(Dungeon d, Rng rng)
        {
            // Rule: Start is a dead end (degree 1), so it does not feel like backtracking; otherwise random.
            var leaves = d.Rooms.FindAll(r => r.Neighbors.Count == 1);
            var start = leaves.Count > 0 ? leaves[rng.Range(0, leaves.Count)] : d.Rooms[rng.Range(0, d.Rooms.Count)];
            start.Type = RoomType.Start;
            d.StartRoomId = start.Id;

            // Distance of every room to Start, with BFS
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

            // Rule: Boss is the deepest room
            Room boss = null;
            foreach (var r in d.Rooms)
                if (r != start && (boss == null || r.Depth > boss.Depth)) boss = r;
            boss.Type = RoomType.Boss;
            d.BossRoomId = boss.Id;

            // Rule: Treasure rooms are dead ends other than Start/Boss; deeper ones first
            var candidates = d.Rooms.FindAll(r => r.Type == RoomType.Normal && r.Neighbors.Count == 1);
            candidates.Sort((a, b) => b.Depth != a.Depth ? b.Depth.CompareTo(a.Depth) : a.Id.CompareTo(b.Id));
            foreach (var r in candidates)
                if (RoomRules.Allows(d, r, RoomType.Treasure, _cfg.RoomRules)) r.Type = RoomType.Treasure;
        }

        // ---------- 5) Walls ----------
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

        // ---------- 6) Population ----------
        // The (float) casts here look redundant but are required: Unity's Mono keeps the
        // intermediate float result as double, .NET does not. Without them, 87 of 400 maps
        // came out different inside and outside Unity for the same seed.
        private void Populate(Dungeon d, Rng rng)
        {
            var start = d.StartRoom.Center;
            foreach (var r in d.Rooms)
            {
                var taken = new HashSet<long>();
                int tier = 1 + (int)(float)(r.Difficulty * 3f);   // 1..4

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

                if (r.Type == RoomType.Start) continue;   // Rule: the start room is safe

                float density = (float)(_cfg.EnemyBase + (float)(r.Difficulty * _cfg.EnemyPerDifficulty));

                // The smaller the room, the fewer the enemies: leave space to escape
                int cap = _cfg.CellsPerEnemy > 0 ? InteriorFloor(r) / _cfg.CellsPerEnemy : int.MaxValue;

                // Enemies are "bought" with the room budget: more expensive ones mean fewer of them
                int money = (int)System.Math.Round((float)(density * _cfg.EnemyBudgetScale));
                for (int i = 0; i < cap && money > 0; i++)
                {
                    Cell c;
                    if (!TryRandomInterior(r, rng, taken, out c)) break;

                    int type = PickEnemy(money, r.Depth, Manhattan(c, start), rng);
                    if (type < 0) continue;                       // no enemy fits this cell
                    money -= System.Math.Max(1, _cfg.EnemyTypes[type].Cost);
                    d.Spawns.Add(new SpawnPoint { Kind = SpawnKind.Enemy, Cell = c, RoomId = r.Id, Tier = tier, TypeIndex = type });
                }
            }
        }

        /// <summary>
        /// Weighted random choice among types that are affordable, allowed at this depth, and far
        /// enough away not to see the player on spawning. -1 if no type fits.
        /// </summary>
        private int PickEnemy(int money, int depth, int distanceToStart, Rng rng)
        {
            float total = 0f;
            foreach (var t in _cfg.EnemyTypes) if (CanBuy(t, money, depth, distanceToStart)) total = (float)(total + t.Weight);
            if (total <= 0f) return -1;

            float roll = (float)(rng.Value() * total);
            int last = -1;
            for (int i = 0; i < _cfg.EnemyTypes.Count; i++)
            {
                if (!CanBuy(_cfg.EnemyTypes[i], money, depth, distanceToStart)) continue;
                last = i;
                roll = (float)(roll - _cfg.EnemyTypes[i].Weight);
                if (roll < 0f) break;
            }
            return last;
        }

        private bool CanBuy(EnemyType t, int money, int depth, int distanceToStart)
        {
            // A type that sees further spawns that much further from Start (Manhattan = Euclidean * √2, worst case)
            int minDistance = _cfg.MinEnemyDistanceFromStart + (int)System.Math.Ceiling((float)(t.DetectionBonus * 1.4143f));
            return t.Weight > 0f && t.Cost <= money && depth >= t.MinDepth && distanceToStart >= minDistance;
        }

        /// <summary>Floor cells of the room not touching its edge; the parts cut out by the shape do not count.</summary>
        private static int InteriorFloor(Room r)
        {
            int n = 0;
            for (int x = r.X + 1; x < r.X + r.W - 1; x++)
                for (int y = r.Y + 1; y < r.Y + r.H - 1; y++)
                    if (r.IsFloorAt(x, y)) n++;
            return n;
        }

        /// <summary>Picks an empty cell inside the room that does not touch its edge.</summary>
        private static bool TryRandomInterior(Room r, Rng rng, HashSet<long> taken, out Cell cell)
        {
            for (int t = 0; t < 20; t++)
            {
                int x = rng.Range(r.X + 1, r.X + r.W - 1);
                int y = rng.Range(r.Y + 1, r.Y + r.H - 1);
                if (!r.IsFloorAt(x, y)) continue;                 // hole in the shape: nothing can spawn here
                if (taken.Add(Key(x, y))) { cell = new Cell(x, y); return true; }
            }
            cell = default(Cell);
            return false;
        }

        internal static int Manhattan(Cell a, Cell b) { return System.Math.Abs(a.X - b.X) + System.Math.Abs(a.Y - b.Y); }
    }
}
