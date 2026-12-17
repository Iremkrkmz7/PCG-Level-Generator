using System.Collections.Generic;

namespace PCG.Core
{
    /// <summary>
    /// Görev grafının düğümlerini haritaya oda olarak yerleştirir (saf C#).
    ///
    /// Classic modda önce odalar rastgele atılır, sonra komşular bağlanır — yapı
    /// yerleşimin yan ürünüdür. Burada ters: yapı belli, odalar ona göre konulur.
    ///
    /// Yöntem: Start'tan BFS derinliği sütunu, sütun içindeki sıra satırı belirler.
    /// Hedef noktaya en yakın boş yer spiral aramayla bulunur — hedef bir öneri,
    /// çakışma olursa oda dışarı doğru kaydırılır. Böylece komşu düğümler komşu
    /// odalara düşer ve koridorlar kısa kalır.
    ///
    /// Oda i = düğüm i. Bu eşleme her yerde geçerli, bozulmamalı.
    /// </summary>
    public static class MissionLayout
    {
        /// <summary>
        /// Grafı d'ye oda olarak yazar. Hepsi yerleştirilemezse false döner —
        /// çağıran yeni bir denemeye geçer.
        /// </summary>
        public static bool Place(Dungeon d, MissionGraph g, GeneratorConfig cfg, Rng rng)
        {
            int n = g.Nodes.Count;
            int[] depth = Depths(g, n);

            int maxDepth = 0;
            for (int i = 0; i < n; i++) if (depth[i] > maxDepth) maxDepth = depth[i];

            // Sütun içindeki sıralar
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

            float colStep = maxDepth > 0 ? (float)usableW / maxDepth : 0f;
            float rowStep = maxRow > 0 ? (float)usableH / maxRow : 0f;

            for (int i = 0; i < n; i++)
            {
                int tx = margin + (int)(depth[i] * colStep);
                int ty = perDepth[depth[i]] == 1
                       ? d.Height / 2
                       : margin + (int)(rowOf[i] * rowStep);

                int w = rng.Range(cfg.MinRoomSize, cfg.MaxRoomSize + 1);
                int h = rng.Range(cfg.MinRoomSize, cfg.MaxRoomSize + 1);

                Room room = PlaceNear(d, cfg, tx, ty, w, h);
                if (room == null) return false;

                room.Id = d.Rooms.Count;
                d.Rooms.Add(room);
            }

            return true;
        }

        /// <summary>Start'tan BFS derinliği; kopuk düğüm olursa 0 sayılır.</summary>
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
        /// Hedefin etrafında genişleyen kare halkalar tarayarak ilk uygun yeri bulur.
        /// Deterministik: halka halka, her halkada sabit sırayla.
        /// </summary>
        static Room PlaceNear(Dungeon d, GeneratorConfig cfg, int cx, int cy, int w, int h)
        {
            int maxRing = d.Width > d.Height ? d.Width : d.Height;

            for (int ring = 0; ring < maxRing; ring++)
                for (int dy = -ring; dy <= ring; dy++)
                {
                    // Yalnızca halkanın çevresi. Kareyi gezip içini atlamak O(r^3)
                    // ediyordu ve üretimi Classic'in dört katına çıkarıyordu.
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
