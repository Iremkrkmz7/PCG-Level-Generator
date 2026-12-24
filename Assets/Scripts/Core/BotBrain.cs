using System;
using System.Collections.Generic;

namespace PCG.Core
{
    /// <summary>Botun bir düşman hakkında bildiği: nerede, ne kadar görüyor, hangi alanı bekliyor (hücre birimi).</summary>
    public struct Threat
    {
        public double X, Y, Sight;
        public double MinX, MinY, MaxX, MaxY;

        /// <summary>Verilen odanın bekçisi: oda dikdörtgeni + pay (NPC.SetGuardArea ile aynı).</summary>
        public static Threat Guarding(Room r, double sight, double margin)
        {
            return new Threat
            {
                Sight = sight,
                MinX = r.X - margin, MaxX = r.X + r.W - 1 + margin,
                MinY = r.Y - margin, MaxY = r.Y + r.H - 1 + margin,
            };
        }

        /// <summary>Nokta, düşmanın beklediği alanda mı.</summary>
        public bool Guards(double x, double y) { return x >= MinX && x <= MaxX && y >= MinY && y <= MaxY; }
    }

    /// <summary>
    /// Botun karar kısmı: "şimdi nereye, hangi yoldan?". Hem BotSimulator (Unity'siz
    /// simülasyon) hem BotPlayer (oyun içi) bunu kullanır; ikisi arasındaki fark yalnızca
    /// hareket ve fiziktir, karar değil.
    /// </summary>
    public sealed class BotBrain
    {
        private const int Straight = 10, Diagonal = 14, Far = int.MaxValue;
        private static readonly int[] Dx = { 1, -1, 0, 0, 1, 1, -1, -1 }, Dy = { 0, 0, 1, -1, 1, -1, 1, -1 };

        private readonly Dungeon _d;
        private readonly float _dangerCost;
        private readonly int _w, _h;
        private readonly bool[] _open;                  // şu an geçilebilir hücreler (kilitli kapı kapalı)
        private readonly int[] _danger;
        private long[] _heap = new long[256];           // üst 32 bit maliyet, alt 32 bit hücre
        private int _heapCount;
        private readonly Dictionary<int, int> _keys = new Dictionary<int, int>();   // hücre -> anahtar

        public BotBrain(Dungeon d, float dangerCost)
        {
            _d = d; _dangerCost = dangerCost; _w = d.Width; _h = d.Height;
            _open = new bool[_w * _h];
            _danger = new int[_w * _h];
            for (int x = 0; x < _w; x++)
                for (int y = 0; y < _h; y++) _open[Id(x, y)] = d.IsWalkable(x, y);

            foreach (SpawnPoint s in d.Spawns)
            {
                if (s.Kind == SpawnKind.Door) _open[Id(s.Cell.X, s.Cell.Y)] = false;
                if (s.Kind == SpawnKind.Key) _keys[Id(s.Cell.X, s.Cell.Y)] = s.KeyId;
            }
        }

        /// <summary>Bu hücrede anahtar varsa alır ve kapılarını açar.</summary>
        public bool TakeKeyAt(Cell cell)
        {
            int id;
            return _keys.TryGetValue(Id(cell.X, cell.Y), out id) && TakeKey(id);
        }

        /// <summary>Anahtar alındı: kapıları açık say, anahtarı hedef olmaktan çıkar. Zaten alınmışsa false.</summary>
        public bool TakeKey(int keyId)
        {
            int cell = -1;
            foreach (var pair in _keys) if (pair.Value == keyId) cell = pair.Key;
            if (cell < 0) return false;
            _keys.Remove(cell);
            foreach (SpawnPoint s in _d.Spawns)
                if (s.Kind == SpawnKind.Door && s.KeyId == keyId) _open[Id(s.Cell.X, s.Cell.Y)] = true;
            return true;
        }

        /// <summary>Çıkışa yol varsa oraya, yoksa en ucuz anahtara giden yolu kurar (from hariç).</summary>
        public bool Plan(Cell from, List<Threat> threats, List<Cell> route)
        {
            route.Clear();
            MarkDanger(threats);
            int start = Id(from.X, from.Y), exit = Id(_d.BossRoom.Center.X, _d.BossRoom.Center.Y);
            int[] cost = Field(from, true);

            int goal = cost[exit] < Far ? exit : -1;
            if (goal < 0)
                foreach (int cell in _keys.Keys)
                    if (cost[cell] < Far && (goal < 0 || cost[cell] < cost[goal] || (cost[cell] == cost[goal] && cell < goal))) goal = cell;
            if (goal < 0 || goal == start) return false;

            // Hedeften geriye: maliyeti tam olarak açıklayan komşuyu izle
            for (int c = goal; c != start;)
            {
                route.Add(new Cell(c % _w, c / _w));
                int previous = -1;
                for (int i = 0; i < 8 && previous < 0; i++)
                {
                    int n = Neighbor(c, i);
                    if (n >= 0 && cost[n] < Far && cost[n] + (i < 4 ? Straight : Diagonal) + _danger[c] == cost[c]) previous = n;
                }
                c = previous;
            }
            route.Reverse();
            return true;
        }

        /// <summary>Alanda (Field) hedefe bir adım yaklaştıran komşu; hedefe bitişikse false.</summary>
        internal bool Downhill(int[] field, Cell from, out Cell next)
        {
            int here = Id(from.X, from.Y), best = -1;
            next = from;
            if (field[here] <= Diagonal) return false;
            for (int i = 0; i < 8; i++)
            {
                int n = Neighbor(here, i);
                if (n >= 0 && field[n] < field[here] && (best < 0 || field[n] < field[best])) best = n;
            }
            if (best >= 0) next = new Cell(best % _w, best / _w);
            return true;
        }

        /// <summary>Düşmanın şu an görebileceği hücreler pahalı; yaklaştıkça daha pahalı.</summary>
        private void MarkDanger(List<Threat> threats)
        {
            Array.Clear(_danger, 0, _danger.Length);
            if (_dangerCost <= 0f) return;
            foreach (Threat t in threats)
            {
                int r = (int)Math.Ceiling(t.Sight);
                for (int x = Math.Max(0, (int)t.X - r); x <= Math.Min(_w - 1, (int)t.X + r); x++)
                    for (int y = Math.Max(0, (int)t.Y - r); y <= Math.Min(_h - 1, (int)t.Y + r); y++)
                    {
                        double dx = t.X - x, dy = t.Y - y, dist = Math.Sqrt(dx * dx + dy * dy);
                        if (dist > t.Sight || !t.Guards(x, y)) continue;
                        _danger[Id(x, y)] += (int)(Straight * (double)_dangerCost * (1.0 + 2.0 * (1.0 - dist / t.Sight)));
                    }
            }
        }

        /// <summary>Bir hücreden her yere en ucuz maliyet (Dijkstra, 8 yön). Ulaşılamayan = Far.</summary>
        internal int[] Field(Cell from, bool withDanger)
        {
            var cost = new int[_w * _h];
            for (int i = 0; i < cost.Length; i++) cost[i] = Far;
            cost[Id(from.X, from.Y)] = 0;
            _heapCount = 0;
            Push(Id(from.X, from.Y));
            while (_heapCount > 0)
            {
                long top = Pop();
                int c = (int)(top & 0xFFFFFFFF);
                if ((int)(top >> 32) != cost[c]) continue;          // sonradan daha ucuzu bulunmuş, eski kayıt
                for (int i = 0; i < 8; i++)
                {
                    int n = Neighbor(c, i);
                    if (n < 0) continue;
                    int next = cost[c] + (i < 4 ? Straight : Diagonal) + (withDanger ? _danger[n] : 0);
                    if (next >= cost[n]) continue;
                    cost[n] = next;
                    Push(((long)next << 32) | (uint)n);
                }
            }
            return cost;
        }

        // İkili yığın. SortedSet her eklemede bellek ayırıyordu; maliyetler aynı olduğu için kararlar değişmez.
        private void Push(long item)
        {
            if (_heapCount == _heap.Length) Array.Resize(ref _heap, _heap.Length * 2);
            int i = _heapCount++;
            while (i > 0 && _heap[(i - 1) / 2] > item) { _heap[i] = _heap[(i - 1) / 2]; i = (i - 1) / 2; }
            _heap[i] = item;
        }

        private long Pop()
        {
            long top = _heap[0], last = _heap[--_heapCount];
            int i = 0;
            for (int child = 1; child < _heapCount; child = 2 * i + 1)
            {
                if (child + 1 < _heapCount && _heap[child + 1] < _heap[child]) child++;
                if (_heap[child] >= last) break;
                _heap[i] = _heap[child];
                i = child;
            }
            _heap[i] = last;
            return top;
        }

        /// <summary>i. yöndeki açık komşu, yoksa -1. Çapraz geçiş köşe kesemez.</summary>
        private int Neighbor(int cell, int i)
        {
            int x = cell % _w + Dx[i], y = cell / _w + Dy[i];
            if (x < 0 || y < 0 || x >= _w || y >= _h || !_open[Id(x, y)]) return -1;
            if (i >= 4 && (!_open[Id(cell % _w, y)] || !_open[Id(x, cell / _w)])) return -1;
            return Id(x, y);
        }

        private int Id(int x, int y) { return y * _w + x; }
    }
}
