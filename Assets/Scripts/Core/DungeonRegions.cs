using System.Collections.Generic;

namespace PCG.Core
{
    /// <summary>
    /// Splits walkable cells into connected components (regions), in plain C#.
    ///
    /// Used in two places:
    ///   - Region view: each region gets its own colour, so one look shows whether
    ///     the map is really in one piece.
    ///   - Validation demo: when a corridor is blocked, the parts cut off turn red.
    ///
    /// The validator's DistanceField only finds what can be reached from Start;
    /// here the parts not connected to Start get their own numbers too.
    /// </summary>
    public static class DungeonRegions
    {
        /// <summary>
        /// Writes a region number (from 0) for each walkable cell, and -1 for the rest.
        /// Numbers follow the scan order, so they are deterministic.
        /// </summary>
        public static int[,] Compute(Dungeon d, out int regionCount)
        {
            return Compute(d.Tiles, d.Width, d.Height, out regionCount);
        }

        /// <summary>
        /// The same on a raw tile array. The step viewer uses this one, because
        /// each step has its own tiles, not those of the finished map.
        /// </summary>
        public static int[,] Compute(Tile[,] tiles, int w, int h, out int regionCount)
        {
            var region = new int[w, h];
            for (int x = 0; x < w; x++)
                for (int y = 0; y < h; y++)
                    region[x, y] = -1;

            int next = 0;
            var q = new Queue<Cell>();
            int[] dx = { 1, -1, 0, 0 }, dy = { 0, 0, 1, -1 };

            for (int sx = 0; sx < w; sx++)
                for (int sy = 0; sy < h; sy++)
                {
                    if (!Walkable(tiles, w, h, sx, sy) || region[sx, sy] >= 0) continue;

                    int id = next++;
                    region[sx, sy] = id;
                    q.Enqueue(new Cell(sx, sy));

                    while (q.Count > 0)
                    {
                        Cell c = q.Dequeue();
                        for (int i = 0; i < 4; i++)
                        {
                            int nx = c.X + dx[i], ny = c.Y + dy[i];
                            if (!Walkable(tiles, w, h, nx, ny) || region[nx, ny] >= 0) continue;
                            region[nx, ny] = id;
                            q.Enqueue(new Cell(nx, ny));
                        }
                    }
                }

            regionCount = next;
            return region;
        }

        /// <summary>
        /// Must match Dungeon.IsWalkable. Door was forgotten at first: the validator saw one
        /// connected map while the region view split it at every door, so it looked as if there
        /// was no way through. The map was fine, the picture was wrong.
        /// </summary>
        static bool Walkable(Tile[,] t, int w, int h, int x, int y)
        {
            if (x < 0 || y < 0 || x >= w || y >= h) return false;
            Tile tile = t[x, y];
            return tile == Tile.Floor || tile == Tile.Corridor || tile == Tile.Door;
        }

        /// <summary>Region of the given cell; -1 if it is not walkable.</summary>
        public static int At(int[,] region, Cell c)
        {
            if (c.X < 0 || c.Y < 0 || c.X >= region.GetLength(0) || c.Y >= region.GetLength(1)) return -1;
            return region[c.X, c.Y];
        }
    }
}
