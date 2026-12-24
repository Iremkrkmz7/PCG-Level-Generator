using System.Collections.Generic;

namespace PCG.Core
{
    /// <summary>Checks whether a generated map is playable.</summary>
    public static class DungeonValidator
    {
        public static ValidationReport Validate(Dungeon d, GeneratorConfig cfg)
        {
            var rep = new ValidationReport();

            if (d.Rooms.Count < cfg.MinRooms)
                rep.Errors.Add("Too few rooms: " + d.Rooms.Count + " < " + cfg.MinRooms);
            if (d.StartRoom == null || d.BossRoom == null)
            {
                rep.Errors.Add("No Start or Boss room");
                return rep;
            }
            if (d.StartRoomId == d.BossRoomId)
                rep.Errors.Add("Start and Boss are the same room");

            // Flood fill: every walkable cell reachable from the centre of Start
            int[,] dist = DistanceField(d, d.StartRoom.Center);

            // 1) Can the player reach the exit?
            var boss = d.BossRoom.Center;
            if (dist[boss.X, boss.Y] < 0) rep.Errors.Add("No path to the Boss/exit room");

            // 2) Is any walkable area left unreachable?
            int unreachable = 0;
            for (int x = 0; x < d.Width; x++)
                for (int y = 0; y < d.Height; y++)
                    if (d.IsWalkable(x, y) && dist[x, y] < 0) unreachable++;
            if (unreachable > 0) rep.Errors.Add("Unreachable cells: " + unreachable);

            // 3) Can every spawn be reached, and is Start free of enemies?
            var s = d.StartRoom;
            foreach (var sp in d.Spawns)
            {
                if (dist[sp.Cell.X, sp.Cell.Y] < 0)
                    rep.Errors.Add(sp.Kind + " is unreachable at " + sp.Cell);
                if (sp.Kind == SpawnKind.Enemy && sp.RoomId == s.Id)
                    rep.Errors.Add("Enemy in the start room");
            }

            // 4) Does difficulty only rise? Boss should be the deepest room.
            // This rule is for Classic mode only: Boss is chosen there as "the deepest room",
            // so breaking it means a bug. In MissionGraph mode the graph decides where Boss is,
            // and shortcuts change the BFS depth, so side branches can end up deeper than Boss.
            // That is part of the design, not an error.
            if (cfg.Mode == GenerationMode.Classic)
                foreach (var r in d.Rooms)
                    if (r.Depth > d.BossRoom.Depth)
                        rep.Errors.Add("Room deeper than the Boss: " + r.Id);

            // Room type rules (depth, forbidden neighbour): the same table the generator uses
            RoomRules.Validate(d, cfg.RoomRules, rep);

            // 5) Can the lock and key chain be solved on the map itself?
            // A solvable graph is not enough: A* reuses corridors, so a door can also cut off
            // the way to its own key. Without this check the key was unreachable on
            // 10 of 300 maps.
            if (cfg.Mode == GenerationMode.MissionGraph) ValidateLockAndKey(d, rep);

            return rep;
        }

        /// <summary>
        /// Collect keys → go through the doors they open → search again. Done on the real cells,
        /// not on the graph. A map that fails is thrown away and a new attempt is made.
        /// </summary>
        private static void ValidateLockAndKey(Dungeon d, ValidationReport rep)
        {
            var doorKey = new Dictionary<long, int>();
            foreach (var sp in d.Spawns)
                if (sp.Kind == SpawnKind.Door) doorKey[Pack(sp.Cell)] = sp.KeyId;

            var keys = new HashSet<int>();
            bool[,] seen;
            while (true)
            {
                seen = ReachableWithKeys(d, keys, doorKey);

                int before = keys.Count;
                foreach (var sp in d.Spawns)
                    if (sp.Kind == SpawnKind.Key && seen[sp.Cell.X, sp.Cell.Y]) keys.Add(sp.KeyId);

                if (keys.Count == before) break;
            }

            foreach (var sp in d.Spawns)
                if (sp.Kind == SpawnKind.Key && !keys.Contains(sp.KeyId))
                    rep.Errors.Add("Key #" + sp.KeyId + " is unreachable while the doors are closed");

            var boss = d.BossRoom.Center;
            if (!seen[boss.X, boss.Y])
                rep.Errors.Add("Boss cannot be reached through the lock and key chain");

            // Is the key really needed? With only that key missing, Boss must be out of reach
            foreach (var sp in d.Spawns)
            {
                if (sp.Kind != SpawnKind.Key) continue;
                var others = new HashSet<int>(doorKey.Values);
                others.Remove(sp.KeyId);
                if (ReachableWithKeys(d, others, doorKey)[boss.X, boss.Y])
                    rep.Errors.Add("Key #" + sp.KeyId + " is not needed: the door can be bypassed");
            }
        }

        private static long Pack(Cell c) { return ((long)c.X << 32) | (uint)c.Y; }

        /// <summary>A door cell can be crossed only with its key.</summary>
        private static bool[,] ReachableWithKeys(Dungeon d, HashSet<int> keys, Dictionary<long, int> doorKey)
        {
            var seen = new bool[d.Width, d.Height];
            Cell start = d.StartRoom.Center;
            if (!d.IsWalkable(start.X, start.Y)) return seen;

            var q = new Queue<Cell>();
            seen[start.X, start.Y] = true; q.Enqueue(start);
            int[] dx = { 1, -1, 0, 0 }, dy = { 0, 0, 1, -1 };

            while (q.Count > 0)
            {
                Cell c = q.Dequeue();
                for (int i = 0; i < 4; i++)
                {
                    int nx = c.X + dx[i], ny = c.Y + dy[i];
                    if (!d.InBounds(nx, ny) || seen[nx, ny] || !d.IsWalkable(nx, ny)) continue;

                    if (d.Tiles[nx, ny] == Tile.Door)
                    {
                        int need;
                        if (doorKey.TryGetValue(Pack(new Cell(nx, ny)), out need) && !keys.Contains(need)) continue;
                    }

                    seen[nx, ny] = true;
                    q.Enqueue(new Cell(nx, ny));
                }
            }
            return seen;
        }

        /// <summary>BFS distance field (4 directions). Unreachable cells are -1.</summary>
        public static int[,] DistanceField(Dungeon d, Cell from)
        {
            var dist = new int[d.Width, d.Height];
            for (int x = 0; x < d.Width; x++)
                for (int y = 0; y < d.Height; y++) dist[x, y] = -1;
            if (!d.IsWalkable(from.X, from.Y)) return dist;

            var q = new Queue<Cell>();
            dist[from.X, from.Y] = 0; q.Enqueue(from);
            int[] dx = { 1, -1, 0, 0 }, dy = { 0, 0, 1, -1 };
            while (q.Count > 0)
            {
                var c = q.Dequeue();
                for (int i = 0; i < 4; i++)
                {
                    int nx = c.X + dx[i], ny = c.Y + dy[i];
                    if (!d.IsWalkable(nx, ny) || dist[nx, ny] >= 0) continue;
                    dist[nx, ny] = dist[c.X, c.Y] + 1;
                    q.Enqueue(new Cell(nx, ny));
                }
            }
            return dist;
        }
    }

    /// <summary>Raw data for comparing map quality.</summary>
    public static class DungeonAnalyzer
    {
        public static DungeonMetrics Compute(Dungeon d)
        {
            var m = new DungeonMetrics
            {
                RoomCount = d.Rooms.Count,
                EdgeCount = d.Edges.Count,
            };
            m.LoopCount = System.Math.Max(0, m.EdgeCount - (m.RoomCount - 1));

            int leaves = 0;
            foreach (var r in d.Rooms) if (r.Neighbors.Count == 1) leaves++;
            m.DeadEndRatio = m.RoomCount == 0 ? 0f : (float)leaves / m.RoomCount;

            int walk = 0;
            for (int x = 0; x < d.Width; x++)
                for (int y = 0; y < d.Height; y++) if (d.IsWalkable(x, y)) walk++;
            m.FloorCoverage = (float)walk / (d.Width * d.Height);

            if (d.BossRoom != null && d.StartRoom != null)
            {
                m.CriticalPathRooms = d.BossRoom.Depth + 1;
                var dist = DungeonValidator.DistanceField(d, d.StartRoom.Center);
                m.CriticalPathCells = dist[d.BossRoom.Center.X, d.BossRoom.Center.Y];
            }
            return m;
        }
    }
}
