using System.Collections.Generic;

namespace PCG.Core
{
    // Door is a passage on top of a corridor: walkable when open, blocked without the key.
    // The new value was added at the end so that ContentHash stays the same in Classic mode.
    public enum Tile : byte { Empty = 0, Floor = 1, Corridor = 2, Wall = 3, Door = 4 }

    public enum RoomType { Normal, Start, Boss, Treasure }

    public enum GenerationMode { Classic, MissionGraph }

    /// <summary>
    /// Enemy type. The room budget is money: few expensive enemies or many cheap ones.
    /// MinDepth keeps the heavy types for the deeper parts of the dungeon.
    /// [Serializable]: so it can be set in the Inspector.
    /// </summary>
    [System.Serializable]
    public class EnemyType
    {
        public string Name = "Normal";
        public int Cost = 2;              // taken from the budget
        public float Weight = 1f;         // weight when choosing
        public int MinDepth;              // never appears before this depth
        public float SizeScale = 1f;      // visual size
        public float SpeedScale = 1f;     // EnemySpeed multiplier
        public float DetectionBonus;      // added to the detection range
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
        public int X, Y, W, H;          // bottom left corner + size (grid cells)
        public RoomType Type = RoomType.Normal;
        public RoomShape Shape = RoomShape.Rect;
        public int Depth;               // BFS distance to Start on the room graph
        public float Difficulty;        // 0..1, Depth / maxDepth
        public readonly List<int> Neighbors = new List<int>();

        public Cell Center { get { return new Cell(X + W / 2, Y + H / 2); } }

        /// <summary>Is this map cell part of the room's floor, given its shape mask?</summary>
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
        public int Tier;                // enemy/reward level (rises with difficulty)
        public int KeyId;               // matching number for Key and Door (-1 = none)
        public int TypeIndex;           // for Enemy: index into GeneratorConfig.EnemyTypes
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
        public float ExtraEdgeChance = 0.15f;   // share of edges added back to the MST => loops

        // A* corridor costs (CorridorPathfinder). These shape the corridor network.
        public int CorridorReuseCost = 1;        // entering an existing corridor: cheap => routes merge
        public int EmptyCellCost = 10;           // digging an empty cell: normal cost
        public int ParallelCorridorPenalty = 8;  // empty cell next to a corridor: avoids parallel corridors
        public int ForeignRoomCost = 60;         // going through another room: go around it
        public int LockedSideCost = 300;         // touching the other side of a lock: the sides must not meet except at the door
        public int MaxGenerationRetries = 10;

        /// <summary>
        /// When on, a snapshot is kept after each pipeline step (for the step viewer).
        /// When off it costs a single bool check; keep it off in batch tests.
        /// </summary>
        public bool CaptureSteps = false;

        /// <summary>
        /// Classic: scatter rooms at random, connect them with Delaunay + MST.
        /// MissionGraph: make the mission graph first, then map its nodes to rooms.
        /// The older way is kept for comparison; both work.
        /// </summary>
        public GenerationMode Mode = GenerationMode.Classic;

        // Must NOT be readonly: Unity does not serialize readonly fields, so they did not
        // show up in the Inspector and could not be edited.
        public MissionConfig Mission = new MissionConfig();

        /// <summary>
        /// Room type rules. In MissionGraph a shortcut sometimes put Boss next to Start
        /// (101 of 500 maps); the table prevents that in both modes.
        /// </summary>
        public System.Collections.Generic.List<RoomRule> RoomRules =
            new System.Collections.Generic.List<RoomRule>
            {
                new RoomRule { Type = RoomType.Boss, MinDepth = 2, MaxCount = 1,
                               ForbiddenNeighbors = { RoomType.Start } },
                new RoomRule { Type = RoomType.Treasure, MinDepth = 2, MaxCount = 2,
                               ForbiddenNeighbors = { RoomType.Start, RoomType.Boss } },
            };

        // Difficulty / population
        public float EnemyBase = 0f;
        public float EnemyPerDifficulty = 2.5f; // deepest room ~ base + this many enemies
        public float EnemyDetectionBase = 4f;   // an enemy's detection range = this + Tier (Tier 1..4)

        // Enemy speed. The player moves at 5 units/s; staying below that gives the player a
        // chance to run. It matters because there are no lives and one touch kills.
        public float EnemySpeed = 2.2f;

        // One enemy per this many inner cells of a room. The budget only looked at depth:
        // a 5x5 room has 3x3 = 9 inner cells and could get 2-3 enemies, leaving the player
        // nowhere to run. Small rooms now get few enemies or none.
        public int CellsPerEnemy = 12;

        /// <summary>
        /// Enemy types. The room budget "buys" from these: many of the cheap ones,
        /// few of the expensive ones. No enemies appear if the list is empty.
        /// </summary>
        public System.Collections.Generic.List<EnemyType> EnemyTypes =
            new System.Collections.Generic.List<EnemyType>
            {
                new EnemyType { Name = "Small",  Cost = 1, Weight = 1.5f, MinDepth = 0,
                                SizeScale = 0.75f, SpeedScale = 1.25f, DetectionBonus = 0f },
                new EnemyType { Name = "Normal", Cost = 2, Weight = 2f, MinDepth = 1,
                                SizeScale = 1f,    SpeedScale = 1f,    DetectionBonus = 1f },
                new EnemyType { Name = "Heavy",  Cost = 4, Weight = 1f, MinDepth = 2,
                                SizeScale = 1.4f,  SpeedScale = 0.7f,  DetectionBonus = 2f },
            };

        /// <summary>Budget multiplier. At 1.5, enemies per map are closest to the count before types existed (500 seeds: 14.4 → 15.1).</summary>
        public float EnemyBudgetScale = 1.5f;
        public float EnemyGuardMargin = 2f;     // how many cells outside its room an enemy keeps chasing

        // Manhattan distance to the start cell. In the worst case the Euclidean distance is 1/√2 of it
        // and must be GREATER than the longest detection range (EnemyDetectionBase + 4), or the player
        // is seen on spawning and dies with no way out. 12 → 8.49 units > 8.
        public int MinEnemyDistanceFromStart = 12;

        /// <summary>
        /// EnemySpeed multiplier per level; the last value carries on past the end. This is what
        /// really sets difficulty: over 300 maps each, doubling the enemies barely changed the
        /// catch rate (13.3% → 13.7%), while raising speed from 2.2 to 2.8 took it to 49%.
        /// </summary>
        public System.Collections.Generic.List<float> LevelSpeedScale =
            new System.Collections.Generic.List<float> { 0.77f, 0.92f, 1.04f, 1.1f };

        /// <summary>Target share of runs where the bot is caught, per level. Does not affect generation; the report compares it with the measurement.</summary>
        public System.Collections.Generic.List<float> LevelTargetCaught =
            new System.Collections.Generic.List<float> { 0.05f, 0.10f, 0.15f, 0.20f };

        /// <summary>
        /// Difficulty curve: higher levels have more rooms, more and faster enemies, and fewer
        /// loops (fewer ways to escape). Used by both the game and the bot report; the config itself does not change.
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

        // The two ends of the difficulty slider (0 and 1). Speed does the real work, budget makes it visible.
        public float EasySpeedScale = 0.7f, HardSpeedScale = 1.2f;
        public float EasyEnemyScale = 0.6f, HardEnemyScale = 1.8f;
        public int CellsPerExtraRoom = 3;       // beyond 10 rooms, each room makes the map this much larger

        // Searching for a map of the requested difficulty (DifficultySearch). The player's speed is 5; the bots span both sides of it.
        public int SearchCandidates = 40;
        public int SearchBots = 10;
        public float FastestBot = 5.5f, SlowestBot = 3.25f;

        /// <summary>
        /// Turns a slider request into generator settings; the config itself does not change. Always
        /// uses mission graph mode: the graph sets the room count there, so the request is met exactly.
        /// </summary>
        public GeneratorConfig ForTarget(GenerationTarget t)
        {
            var c = (GeneratorConfig)MemberwiseClone();
            c.Mode = GenerationMode.MissionGraph;

            int rooms = System.Math.Max(GenerationTarget.MinRooms, System.Math.Min(GenerationTarget.MaxRooms, t.Rooms));
            int free = rooms - 2;                                   // 1 key + 1 treasure room, fixed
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

        /// <summary>Share of runs where the bot should be caught on this level; -1 if the list is empty.</summary>
        public float TargetCaught(int level) { return AtLevel(LevelTargetCaught, level, -1f); }

        private static float AtLevel(System.Collections.Generic.List<float> values, int level, float ifEmpty)
        {
            return values == null || values.Count == 0 ? ifEmpty : values[System.Math.Min(level, values.Count - 1)];
        }
    }

    /// <summary>The state of a room at one moment, as the viewer needs it (its type changes later).</summary>
    public struct RoomShot
    {
        public int X, Y, W, H;
        public RoomType Type;
        public Cell Center;
    }

    /// <summary>
    /// The map at one step of the pipeline. The step viewer draws these in order.
    /// Tiles are copied because the generator keeps changing the same array.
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
        public int CriticalPathRooms;   // number of rooms from Start to Boss
        public int CriticalPathCells;   // distance in cells from Start to Boss (BFS)
        public float DeadEndRatio;      // share of rooms with degree 1
        public float FloorCoverage;     // walkable cells / all cells
        public int Attempts;            // the attempt that produced a valid map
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
        public readonly List<Edge> Edges = new List<Edge>();          // carved corridors = MST + loops

        // Intermediate results for display (the step viewer draws them)
        public readonly List<Edge> CandidateEdges = new List<Edge>(); // Delaunay triangulation
        public readonly List<Edge> MstEdges = new List<Edge>();       // minimum spanning tree
        public readonly List<Edge> LoopEdges = new List<Edge>();      // loop edges added back to the tree
        public readonly List<SpawnPoint> Spawns = new List<SpawnPoint>();
        public int StartRoomId = -1, BossRoomId = -1;
        public readonly List<DungeonStep> Steps = new List<DungeonStep>();   // filled when CaptureSteps is on
        public MissionGraph Mission;        // set in MissionGraph mode; room i = node i
        public ValidationReport Validation;
        public DungeonMetrics Metrics;

        public Dungeon(int w, int h) { Width = w; Height = h; Tiles = new Tile[w, h]; }

        /// <summary>
        /// Takes a snapshot of the map as it is now. The generator uses it to record steps,
        /// and the exporter to get a single step out of a finished map.
        /// Tiles are copied because the generator keeps changing the same array.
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

        /// <summary>Index of the room containing the cell, or -1. Used to find
        /// which room the player is in, so its graph node can be highlighted.</summary>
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

        /// <summary>ASCII output for debugging. # wall, . floor, , corridor, S/B/T room centres, e enemy, $ reward.</summary>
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

        /// <summary>Fingerprint of the map, for the determinism test.</summary>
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
