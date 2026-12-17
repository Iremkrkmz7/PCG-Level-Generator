using System.Collections.Generic;

namespace PCG.Core
{
    /// <summary>Üretilen haritanın "oynanabilir" olup olmadığını algoritmik olarak kontrol eder.</summary>
    public static class DungeonValidator
    {
        public static ValidationReport Validate(Dungeon d, GeneratorConfig cfg)
        {
            var rep = new ValidationReport();

            if (d.Rooms.Count < cfg.MinRooms)
                rep.Errors.Add("Yetersiz oda: " + d.Rooms.Count + " < " + cfg.MinRooms);
            if (d.StartRoom == null || d.BossRoom == null)
            {
                rep.Errors.Add("Start veya Boss odası yok");
                return rep;
            }
            if (d.StartRoomId == d.BossRoomId)
                rep.Errors.Add("Start ve Boss aynı oda");

            // Flood fill: Start merkezinden yürünebilir tüm hücreler
            int[,] dist = DistanceField(d, d.StartRoom.Center);

            // 1) Oyuncu çıkışa ulaşabiliyor mu?
            var boss = d.BossRoom.Center;
            if (dist[boss.X, boss.Y] < 0) rep.Errors.Add("Boss/çıkış odasına yol yok");

            // 2) Erişilemeyen yürünebilir alan kaldı mı?
            int unreachable = 0;
            for (int x = 0; x < d.Width; x++)
                for (int y = 0; y < d.Height; y++)
                    if (d.IsWalkable(x, y) && dist[x, y] < 0) unreachable++;
            if (unreachable > 0) rep.Errors.Add("Erişilemeyen hücre sayısı: " + unreachable);

            // 3) Tüm spawn'lar erişilebilir mi, Start odasında düşman var mı?
            var s = d.StartRoom;
            foreach (var sp in d.Spawns)
            {
                if (dist[sp.Cell.X, sp.Cell.Y] < 0)
                    rep.Errors.Add(sp.Kind + " erişilemez konumda " + sp.Cell);
                if (sp.Kind == SpawnKind.Enemy && sp.RoomId == s.Id)
                    rep.Errors.Add("Başlangıç odasında düşman var");
            }

            // 4) Zorluk monoton mu? Boss en derin oda olmalı.
            // Bu yalnızca Classic modun kuralı: orada Boss zaten "en derin oda" diye
            // seçiliyor, ihlali bir hata demektir. MissionGraph modunda Boss'u graf
            // belirliyor ve kestirmeler BFS derinliğini değiştirdiği için yan dallar
            // Boss'tan derin kalabilir — bu tasarımın parçası, hata değil.
            if (cfg.Mode == GenerationMode.Classic)
                foreach (var r in d.Rooms)
                    if (r.Depth > d.BossRoom.Depth)
                        rep.Errors.Add("Boss'tan daha derin oda var: " + r.Id);

            return rep;
        }

        /// <summary>BFS mesafe alanı (4-yön). Erişilemeyen hücreler -1.</summary>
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

    /// <summary>Portföydeki "kalite karşılaştırması" ekranının ham verisi.</summary>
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
