using System.Collections.Generic;

namespace PCG.Core
{
    /// <summary>
    /// Yürünebilir hücreleri bağlı bileşenlere (bölgelere) ayırır — saf C#.
    ///
    /// İki yerde kullanılıyor:
    ///   - Bölge ID görselleştirmesi: her bölge ayrı renk, haritanın gerçekten tek
    ///     parça olup olmadığı tek bakışta görünür.
    ///   - Doğrulama demosu: bir koridor kapatılınca kopan parçalar kırmızıya boyanır.
    ///
    /// Doğrulayıcının DistanceField'ı yalnızca Start'tan erişilebilenleri bulur;
    /// burada Start'a bağlı olmayan parçalar da ayrı ayrı numaralanır.
    /// </summary>
    public static class DungeonRegions
    {
        /// <summary>
        /// Her yürünebilir hücreye bölge numarası (0'dan başlar) yazar; yürünemez hücre -1.
        /// Numaralar tarama sırasına göre verilir, yani deterministiktir.
        /// </summary>
        public static int[,] Compute(Dungeon d, out int regionCount)
        {
            return Compute(d.Tiles, d.Width, d.Height, out regionCount);
        }

        /// <summary>
        /// Ham tile dizisi üzerinde aynı hesap. Aşama görselleştirici bunu kullanıyor:
        /// her adımın kendi tile durumu var, bitmiş haritanınki değil.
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
        /// Dungeon.IsWalkable ile AYNI tanım olmalı. Door başta unutulmuştu: doğrulayıcı
        /// haritayı tek parça görürken bölge görünümü her kapıda ikiye bölüyordu, yani
        /// ekranda "yol yok" gibi duruyordu — harita sağlamken görselleştirme yanlıştı.
        /// </summary>
        static bool Walkable(Tile[,] t, int w, int h, int x, int y)
        {
            if (x < 0 || y < 0 || x >= w || y >= h) return false;
            Tile tile = t[x, y];
            return tile == Tile.Floor || tile == Tile.Corridor || tile == Tile.Door;
        }

        /// <summary>Verilen hücrenin bölgesi; yürünemezse -1.</summary>
        public static int At(int[,] region, Cell c)
        {
            if (c.X < 0 || c.Y < 0 || c.X >= region.GetLength(0) || c.Y >= region.GetLength(1)) return -1;
            return region[c.X, c.Y];
        }
    }
}
