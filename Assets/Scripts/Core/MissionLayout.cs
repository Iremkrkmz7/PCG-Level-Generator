using System.Collections.Generic;

namespace PCG.Core
{
    /// <summary>
    /// Places the nodes of the mission graph on the map as rooms (plain C#).
    ///
    /// Classic mode scatters rooms at random first and then connects neighbours, so structure
    /// is a side effect of placement. Here the structure is known and rooms are placed to fit it.
    ///
    /// Method: BFS depth from Start gives the column, the order within the column gives the row.
    /// A spiral search finds the free spot nearest the target. The target is a suggestion:
    /// if it overlaps, the room moves outwards. Neighbouring nodes end up in neighbouring
    /// rooms and corridors stay short.
    ///
    /// Room i = node i. This holds everywhere and must stay that way.
    /// </summary>
    public static class MissionLayout
    {
        /// <summary>
        /// Writes the graph into d as rooms. Returns false if they do not all fit,
        /// and the caller moves on to a new attempt.
        /// </summary>
        public static bool Place(Dungeon d, MissionGraph g, GeneratorConfig cfg, Rng rng)
        {
            int n = g.Nodes.Count;
            int[] depth = Depths(g, n);

            int maxDepth = 0;
            for (int i = 0; i < n; i++) if (depth[i] > maxDepth) maxDepth = depth[i];

            // Rows within the column
            var rowOf = new int[n];
            var perDepth = new int[maxDepth + 1];
            int maxRow = 0;
            for (int i = 0; i < n; i++)
            {
                rowOf[i] = perDepth[depth[i]]++;
                if (rowOf[i] > maxRow) maxRow = rowOf[i];
            }

            int margin = cfg.MaxRoomSize / 2 + cfg.RoomPadding + 1;
            int usableW = d.Width - margin * 2;
            int usableH = d.Height - margin * 2;
            if (usableW <= 0 || usableH <= 0) return false;

            for (int i = 0; i < n; i++)
            {
                int tx = margin + (maxDepth > 0 ? depth[i] * usableW / maxDepth : 0);
                int ty = perDepth[depth[i]] == 1
                       ? d.Height / 2
                       : margin + rowOf[i] * usableH / maxRow;

                int w = rng.Range(cfg.MinRoomSize, cfg.MaxRoomSize + 1);
                int h = rng.Range(cfg.MinRoomSize, cfg.MaxRoomSize + 1);

                Room room = PlaceNear(d, cfg, tx, ty, w, h);
                if (room == null) return false;

                room.Id = d.Rooms.Count;
                d.Rooms.Add(room);
            }

            return true;
        }

        /// <summary>BFS depth from Start; a disconnected node counts as 0.</summary>
        static int[] Depths(MissionGraph g, int n)
        {
            var depth = new int[n];
            for (int i = 0; i < n; i++) depth[i] = -1;

            var q = new Queue<int>();
            if (g.StartId >= 0) { depth[g.StartId] = 0; q.Enqueue(g.StartId); }

            while (q.Count > 0)
            {
                int cur = q.Dequeue();
                foreach (MissionEdge e in g.Edges)
                {
                    int next = e.From == cur ? e.To : (e.To == cur ? e.From : -1);
                    if (next < 0 || depth[next] >= 0) continue;
                    depth[next] = depth[cur] + 1;
                    q.Enqueue(next);
                }
            }

            for (int i = 0; i < n; i++) if (depth[i] < 0) depth[i] = 0;
            return depth;
        }

        /// <summary>
        /// Finds the first free spot by scanning growing square rings around the target.
        /// Deterministic: ring by ring, in a fixed order within each ring.
        /// </summary>
        static Room PlaceNear(Dungeon d, GeneratorConfig cfg, int cx, int cy, int w, int h)
        {
            int maxRing = d.Width > d.Height ? d.Width : d.Height;

            for (int ring = 0; ring < maxRing; ring++)
                for (int dy = -ring; dy <= ring; dy++)
                {
                    // Only the outline of the ring. Walking the whole square and skipping the inside
                    // was O(r^3) and made generation four times slower than Classic.
                    bool edgeRow = (dy == -ring || dy == ring);
                    int stepX = (ring == 0 || edgeRow) ? 1 : 2 * ring;

                    for (int dx = -ring; dx <= ring; dx += stepX)
                    {
                        int x = cx + dx - w / 2;
                        int y = cy + dy - h / 2;
                        if (x < 1 || y < 1 || x + w >= d.Width - 1 || y + h >= d.Height - 1) continue;

                        var candidate = new Room { X = x, Y = y, W = w, H = h };
                        if (Overlaps(d, candidate, cfg.RoomPadding)) continue;

                        return candidate;
                    }
                }

            return null;
        }

        static bool Overlaps(Dungeon d, Room r, int padding)
        {
            foreach (Room other in d.Rooms) if (r.Overlaps(other, padding)) return true;
            return false;
        }
    }
}
