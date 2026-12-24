namespace PCG.Core
{
    /// <summary>
    /// Carves corridors on the grid with A* (plain C#, no UnityEngine).
    ///
    /// L-shaped corridors had two problems: the way between two rooms was always the same
    /// two straight lines (existing corridors were not reused), and two edges close to each
    /// other produced parallel corridors side by side.
    ///
    /// Here cost decides the route:
    ///   - an existing corridor cell is cheap  -> routes merge into a network
    ///   - an empty cell next to a corridor is expensive -> no parallel corridors
    ///   - the inside of another room is very expensive -> routes go around rooms, not through them
    ///   - the inside of the two end rooms is cheap -> the route enters at the edge, where a door forms
    ///
    /// Determinism: no randomness. Ties between routes of equal cost are broken by cell
    /// index, so the same input always gives the same route.
    /// </summary>
    internal sealed class CorridorPathfinder
    {
        private struct Node { public int Cell; public int F; }

        private readonly Dungeon _d;
        private readonly GeneratorConfig _cfg;
        private readonly int[,] _roomAt;      // which room the cell belongs to, or -1
        private readonly int _w, _h;

        private readonly int[] _g;            // best cost from the start to this cell
        private readonly int[] _from;         // for walking the path back
        private readonly int[] _seen;         // which search last touched the cell (avoids clearing the arrays)
        private readonly bool[] _closed;
        private int _search;

        // Lock zones (MissionGraph only): which zone the cell is in, or -1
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
        /// Rooms that need the same keys form a zone. When zones are given, a zone's corridor
        /// avoids touching another zone; otherwise players could walk past the door.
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
        /// Opens a route between two room centres. Empty cells on the way become corridor;
        /// room floor is left alone. Returns false if there is no route.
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
            // Touch comes FIRST: _closed/_g may be left over from an earlier search. The other way
            // round, every edge after the first looked closed and no corridor was carved.
            Touch(next);
            if (_closed[next]) return;

            int cost = _g[cur] + CostOf(nx, ny, roomA, roomB) + (TouchesOtherZone(nx, ny) ? _cfg.LockedSideCost : 0);
            if (cost >= _g[next]) return;

            _g[next] = cost;
            _from[next] = cur;
            Push(next, cost + Heuristic(next, goal));
        }

        /// <summary>Cost of entering a cell. This is what really shapes the corridor network.</summary>
        private int CostOf(int x, int y, int roomA, int roomB)
        {
            Tile t = _d.Tiles[x, y];

            if (t == Tile.Corridor) return _cfg.CorridorReuseCost;

            if (t == Tile.Floor)
            {
                int r = _roomAt[x, y];
                // The two end rooms are free; going through any other room is unwanted
                return (r == roomA || r == roomB) ? _cfg.CorridorReuseCost : _cfg.ForeignRoomCost;
            }

            // Empty cell. Extra cost if a corridor is right next to it: join that corridor
            // or keep well away, rather than run parallel to it.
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

        /// <summary>Manhattan distance times the cheapest cell cost: admissible, so it never overestimates.</summary>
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
                    if (_zone != null && _zoneA == _zoneB) _zone[cell] = _zoneA;      // a locked corridor changes zone
                }
                cell = _from[cell];
            }
        }

        private int Index(int x, int y) { return y * _w + x; }

        /// <summary>Brings the cell into this search; the arrays are not cleared for every search.</summary>
        private void Touch(int cell)
        {
            if (_seen[cell] == _search) return;
            _seen[cell] = _search;
            _g[cell] = int.MaxValue;
            _from[cell] = -1;
            _closed[cell] = false;
        }

        // ---------- binary heap; equal F is decided by cell index (determinism) ----------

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
