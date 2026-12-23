namespace PCG.Core
{
    /// <summary>
    /// Koridorları grid üzerinde A* ile açar (saf C#, UnityEngine yok).
    ///
    /// L-koridorların iki sorunu vardı: iki oda arasındaki yol her zaman aynı iki
    /// doğru parçasıydı (mevcut koridorlar yeniden kullanılmıyordu) ve birbirine
    /// yakın iki kenar yan yana paralel koridorlar üretiyordu.
    ///
    /// Burada yol seçimini maliyet belirliyor:
    ///   - mevcut koridor hücresi ucuz  -> yollar birleşir, ağ oluşur
    ///   - koridora bitişik boş hücre pahalı -> yan yana paralel koridor oluşmaz
    ///   - yabancı odanın içi çok pahalı -> odalar delinip geçilmez, etrafından dolaşılır
    ///   - uçtaki iki odanın içi ucuz -> yol odaya kenarından girer, kapı orada oluşur
    ///
    /// Determinizm: rastgelelik yok. Eşit maliyetli yollar arasında hücre indisine
    /// göre karar verilir, böylece aynı girdi her zaman aynı yolu verir.
    /// </summary>
    internal sealed class CorridorPathfinder
    {
        private struct Node { public int Cell; public int F; }

        private readonly Dungeon _d;
        private readonly GeneratorConfig _cfg;
        private readonly int[,] _roomAt;      // hücre hangi odaya ait, yoksa -1
        private readonly int _w, _h;

        private readonly int[] _g;            // başlangıçtan bu hücreye en iyi maliyet
        private readonly int[] _from;         // yol geri sarma
        private readonly int[] _seen;         // hangi aramada dokunuldu (dizileri sıfırlamamak için)
        private readonly bool[] _closed;
        private int _search;

        // Kilit bölgeleri (yalnızca MissionGraph): hücre hangi bölgede, yoksa -1
        private int[] _zone, _roomZones;
        private int _zoneA, _zoneB;

        private Node[] _heap = new Node[256];
        private int _heapCount;

        public CorridorPathfinder(Dungeon d, GeneratorConfig cfg, int[,] roomAt)
        {
            _d = d; _cfg = cfg; _roomAt = roomAt;
            _w = d.Width; _h = d.Height;
            int n = _w * _h;
            _g = new int[n];
            _from = new int[n];
            _seen = new int[n];
            _closed = new bool[n];
        }

        /// <summary>
        /// Aynı anahtarları gerektiren odalar bir bölgedir. Verilince bir bölgenin
        /// koridoru başka bölgeye değmekten kaçınır; yoksa kapının yanından geçiliyordu.
        /// </summary>
        public void SeparateZones(int[] roomZones)
        {
            _roomZones = roomZones;
            _zone = new int[_w * _h];
            for (int x = 0; x < _w; x++)
                for (int y = 0; y < _h; y++)
                    _zone[Index(x, y)] = _roomAt[x, y] < 0 ? -1 : roomZones[_roomAt[x, y]];
        }

        /// <summary>
        /// İki oda merkezi arasında yol açar. Yol üzerindeki boş hücreler koridora
        /// dönüşür; oda zeminine dokunulmaz. Yol bulunamazsa false döner.
        /// </summary>
        public bool Carve(Cell from, Cell to, int roomA, int roomB)
        {
            int start = Index(from.X, from.Y);
            int goal = Index(to.X, to.Y);
            if (start == goal) return true;
            if (_zone != null) { _zoneA = _roomZones[roomA]; _zoneB = _roomZones[roomB]; }

            _search++;
            _heapCount = 0;

            Touch(start);
            _g[start] = 0;
            _from[start] = -1;
            Push(start, Heuristic(start, goal));

            while (_heapCount > 0)
            {
                int cur = Pop();
                if (_closed[cur]) continue;
                _closed[cur] = true;

                if (cur == goal) { Paint(cur); return true; }

                int cx = cur % _w, cy = cur / _w;
                TryStep(cur, cx + 1, cy, goal, roomA, roomB);
                TryStep(cur, cx - 1, cy, goal, roomA, roomB);
                TryStep(cur, cx, cy + 1, goal, roomA, roomB);
                TryStep(cur, cx, cy - 1, goal, roomA, roomB);
            }
            return false;
        }

        private void TryStep(int cur, int nx, int ny, int goal, int roomA, int roomB)
        {
            if (nx < 0 || ny < 0 || nx >= _w || ny >= _h) return;

            int next = Index(nx, ny);
            // Touch ÖNCE: _closed/_g önceki aramadan kalma olabilir. Sırayı ters
            // yapınca ilk kenardan sonrakiler kapalı sanılıp hiç koridor açılmıyordu.
            Touch(next);
            if (_closed[next]) return;

            int cost = _g[cur] + CostOf(nx, ny, roomA, roomB) + (TouchesOtherZone(nx, ny) ? _cfg.LockedSideCost : 0);
            if (cost >= _g[next]) return;

            _g[next] = cost;
            _from[next] = cur;
            Push(next, cost + Heuristic(next, goal));
        }

        /// <summary>Bir hücreye girmenin bedeli. Koridor ağının şeklini belirleyen asıl yer.</summary>
        private int CostOf(int x, int y, int roomA, int roomB)
        {
            Tile t = _d.Tiles[x, y];

            if (t == Tile.Corridor) return _cfg.CorridorReuseCost;

            if (t == Tile.Floor)
            {
                int r = _roomAt[x, y];
                // Uçtaki odalar serbest; diğer odaların içinden geçmek istenmiyor
                return (r == roomA || r == roomB) ? _cfg.CorridorReuseCost : _cfg.ForeignRoomCost;
            }

            // Boş hücre. Hemen yanında koridor varsa ek bedel: paralel koridor yerine
            // ya o koridora katılsın ya da uzaktan dolaşsın.
            return _cfg.EmptyCellCost + (HasCorridorNeighbor(x, y) ? _cfg.ParallelCorridorPenalty : 0);
        }

        private bool TouchesOtherZone(int x, int y)
        {
            return _zone != null && (IsOtherZone(x, y) || IsOtherZone(x + 1, y) || IsOtherZone(x - 1, y)
                                     || IsOtherZone(x, y + 1) || IsOtherZone(x, y - 1));
        }

        private bool IsOtherZone(int x, int y)
        {
            if (x < 0 || y < 0 || x >= _w || y >= _h) return false;
            int z = _zone[Index(x, y)];
            return z >= 0 && z != _zoneA && z != _zoneB;
        }

        private bool HasCorridorNeighbor(int x, int y)
        {
            return (x + 1 < _w && _d.Tiles[x + 1, y] == Tile.Corridor)
                || (x - 1 >= 0 && _d.Tiles[x - 1, y] == Tile.Corridor)
                || (y + 1 < _h && _d.Tiles[x, y + 1] == Tile.Corridor)
                || (y - 1 >= 0 && _d.Tiles[x, y - 1] == Tile.Corridor);
        }

        /// <summary>En ucuz hücre bedeli ile çarpılmış Manhattan: kabul edilebilir (yolu şişirmez).</summary>
        private int Heuristic(int cell, int goal)
        {
            int dx = (cell % _w) - (goal % _w);
            int dy = (cell / _w) - (goal / _w);
            if (dx < 0) dx = -dx;
            if (dy < 0) dy = -dy;
            return (dx + dy) * _cfg.CorridorReuseCost;
        }

        private void Paint(int cell)
        {
            while (cell >= 0)
            {
                int x = cell % _w, y = cell / _w;
                if (_d.Tiles[x, y] == Tile.Empty)
                {
                    _d.Tiles[x, y] = Tile.Corridor;
                    if (_zone != null && _zoneA == _zoneB) _zone[cell] = _zoneA;      // kilitli koridor bölge değiştirir
                }
                cell = _from[cell];
            }
        }

        private int Index(int x, int y) { return y * _w + x; }

        /// <summary>Hücreyi bu aramaya dahil eder; diziler her aramada sıfırlanmaz.</summary>
        private void Touch(int cell)
        {
            if (_seen[cell] == _search) return;
            _seen[cell] = _search;
            _g[cell] = int.MaxValue;
            _from[cell] = -1;
            _closed[cell] = false;
        }

        // ---------- ikili yığın; eşit F'de hücre indisi karar verir (determinizm) ----------

        private static bool Before(Node a, Node b)
        {
            if (a.F != b.F) return a.F < b.F;
            return a.Cell < b.Cell;
        }

        private void Push(int cell, int f)
        {
            if (_heapCount == _heap.Length)
            {
                var bigger = new Node[_heap.Length * 2];
                System.Array.Copy(_heap, bigger, _heap.Length);
                _heap = bigger;
            }

            int i = _heapCount++;
            _heap[i] = new Node { Cell = cell, F = f };
            while (i > 0)
            {
                int parent = (i - 1) / 2;
                if (!Before(_heap[i], _heap[parent])) break;
                Node tmp = _heap[i]; _heap[i] = _heap[parent]; _heap[parent] = tmp;
                i = parent;
            }
        }

        private int Pop()
        {
            int top = _heap[0].Cell;
            _heap[0] = _heap[--_heapCount];

            int i = 0;
            while (true)
            {
                int l = 2 * i + 1, r = l + 1, best = i;
                if (l < _heapCount && Before(_heap[l], _heap[best])) best = l;
                if (r < _heapCount && Before(_heap[r], _heap[best])) best = r;
                if (best == i) break;
                Node tmp = _heap[i]; _heap[i] = _heap[best]; _heap[best] = tmp;
                i = best;
            }
            return top;
        }
    }
}
