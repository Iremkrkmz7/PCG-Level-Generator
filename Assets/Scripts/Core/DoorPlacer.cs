using System.Collections.Generic;

namespace PCG.Core
{
    /// <summary>
    /// Kilitli kapıların yerini bulur: "kapıdan önceki" odaları "kapıdan sonraki"
    /// odalardan TAMAMEN ayıran en az sayıda koridor hücresi (minimum kesit).
    ///
    /// Önceden kapı, kilitli koridorun ortasındaki hücreye konuyordu. Koridorlar
    /// birleştiği için çoğu zaman yanından geçilebiliyordu; bot oyuncu 500 haritanın
    /// yalnızca 94'ünde anahtara ihtiyaç duydu.
    ///
    /// Maks akış = min kesit: her koridor hücresinden en çok bir birim akış geçebilir
    /// sayılır, iki taraf arasındaki en büyük akış aranır. Akışı durduran hücreler kapıdır.
    /// </summary>
    internal sealed class DoorPlacer
    {
        private const int Source = 0, Sink = 1, Unlimited = 1 << 20;

        private readonly Dungeon _d;
        private readonly int[,] _roomAt;
        private readonly int[,] _node;                          // koridor hücresi -> düğüm (giriş; çıkış = +1)
        private readonly List<Cell> _cells = new List<Cell>();
        private readonly List<int> _to = new List<int>(), _cap = new List<int>();
        private readonly List<List<int>> _out = new List<List<int>>();

        private DoorPlacer(Dungeon d, int[,] roomAt)
        {
            _d = d; _roomAt = roomAt;
            _node = new int[d.Width, d.Height];
        }

        /// <summary>
        /// <paramref name="beyond"/> odalarına giden bütün yolları kesen hücreler.
        /// <paramref name="maxDoors"/> kapıyla kesilemiyorsa null (harita yeniden üretilir).
        /// </summary>
        public static List<Cell> FindCut(Dungeon d, int[,] roomAt, bool[] beyond, int maxDoors)
        {
            var placer = new DoorPlacer(d, roomAt);
            placer.BuildNetwork(beyond);

            int flow = 0;
            while (placer.Augment())
                if (++flow > maxDoors) return null;
            return flow == 0 ? null : placer.CutNearestToSink();
        }

        private void BuildNetwork(bool[] beyond)
        {
            _out.Add(new List<int>()); _out.Add(new List<int>());

            for (int x = 0; x < _d.Width; x++)
                for (int y = 0; y < _d.Height; y++)
                {
                    if (!IsPassage(x, y)) continue;
                    int node = _node[x, y] = _out.Count;
                    _out.Add(new List<int>()); _out.Add(new List<int>());
                    _cells.Add(new Cell(x, y));
                    // Başka bir kilidin kapısı olan hücreye ikinci kapı konamaz
                    Link(node, node + 1, _d.Tiles[x, y] == Tile.Door ? Unlimited : 1);
                }

            int[] dx = { 1, -1, 0, 0 }, dy = { 0, 0, 1, -1 };
            foreach (Cell c in _cells)
                for (int i = 0; i < 4; i++)
                {
                    int nx = c.X + dx[i], ny = c.Y + dy[i];
                    if (!_d.IsWalkable(nx, ny)) continue;

                    int node = _node[c.X, c.Y];
                    if (IsPassage(nx, ny)) Link(node + 1, _node[nx, ny], Unlimited);
                    else if (beyond[_roomAt[nx, ny]]) Link(node + 1, Sink, Unlimited);
                    else Link(Source, node, Unlimited);
                }
        }

        /// <summary>Oda zemini olmayan yürünebilir hücre.</summary>
        private bool IsPassage(int x, int y) { return _d.IsWalkable(x, y) && _roomAt[x, y] < 0; }

        /// <summary>Kenar ve ters kenarı; ters kenarın indisi daima indis ^ 1.</summary>
        private void Link(int a, int b, int capacity)
        {
            _out[a].Add(_to.Count); _to.Add(b); _cap.Add(capacity);
            _out[b].Add(_to.Count); _to.Add(a); _cap.Add(0);
        }

        /// <summary>BFS ile bir birim daha akış geçirebiliyorsa geçirir.</summary>
        private bool Augment()
        {
            var via = new int[_out.Count];
            for (int i = 0; i < via.Length; i++) via[i] = -1;
            var q = new Queue<int>();
            q.Enqueue(Source);
            while (q.Count > 0 && via[Sink] < 0)
            {
                int cur = q.Dequeue();
                foreach (int e in _out[cur])
                {
                    int next = _to[e];
                    if (_cap[e] <= 0 || via[next] >= 0 || next == Source) continue;
                    via[next] = e;
                    q.Enqueue(next);
                }
            }
            if (via[Sink] < 0) return false;

            for (int n = Sink; n != Source; n = _to[via[n] ^ 1]) { _cap[via[n]]--; _cap[via[n] ^ 1]++; }
            return true;
        }

        /// <summary>
        /// Eşit boydaki kesitlerden hedefe en yakını: kapı, kilitli tarafın girişinde
        /// durur ve anahtar odasına giden ortak koridoru kapatmaz.
        /// </summary>
        private List<Cell> CutNearestToSink()
        {
            var reaches = new bool[_out.Count];                 // artık ağda hedefe ulaşabilenler
            var q = new Queue<int>();
            reaches[Sink] = true; q.Enqueue(Sink);
            while (q.Count > 0)
            {
                int cur = q.Dequeue();
                foreach (int e in _out[cur])
                {
                    int previous = _to[e];
                    if (reaches[previous] || _cap[e ^ 1] <= 0) continue;
                    reaches[previous] = true;
                    q.Enqueue(previous);
                }
            }

            var cut = new List<Cell>();
            foreach (Cell c in _cells)
                if (!reaches[_node[c.X, c.Y]] && reaches[_node[c.X, c.Y] + 1]) cut.Add(c);
            return cut;
        }
    }
}
