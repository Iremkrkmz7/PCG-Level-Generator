using System;
using System.Collections.Generic;

namespace PCG.Core
{
    /// <summary>Botun ve düşmanların oyundaki karşılıkları (Player agent, NPC.cs, Enemy.prefab).</summary>
    [Serializable]
    public class BotConfig
    {
        public float PlayerSpeed = 5f;
        public float AttackRange = 1.2f;
        public float AttackDelay = 0.9f;    // menzilde bu kadar kesintisiz kalınca yakalanır
        public float EnemyRadius = 0.25f;
        public float DangerCost = 8f;       // düşmanın gördüğü hücreden geçmenin ek bedeli (adım); 0 = aldırmaz
        public float TimeStep = 0.05f;
        public float MaxSeconds = 300f;
    }

    public enum BotOutcome { Finished, Caught, Stuck, TimedOut }

    /// <summary>Tek bir oynayışın ölçümleri.</summary>
    public sealed class BotResult
    {
        public BotOutcome Outcome;
        public float Seconds;
        public int TimesSeen;               // bir düşmanın kovalamaya başlama sayısı
        public float ChasedSeconds;         // en az bir düşman kovalarken geçen süre
        public int KeysCollected;
        public float Explored;              // girilen oda / toplam oda
        public readonly List<Cell> Path = new List<Cell>();
    }

    /// <summary>
    /// Haritayı Unity olmadan oynar: en yakın anahtarı al, açılan kapıdan geç, çıkışa git.
    /// Düşmanlar NPC.cs ile aynı kurallara uyar (kendi odasının bekçisi, menzile gireni
    /// kovalar, oyuncu odadan çıkınca eve döner).
    ///
    /// Bot haritanın tamamını biliyor; ölçtüğü şey "yolu bulmak" değil, yolun ne kadar
    /// tehlikeli olduğu. Rastgelelik yok: aynı harita her zaman aynı sonucu verir.
    /// </summary>
    public sealed class BotSimulator
    {
        private sealed class Enemy
        {
            public float X, Y, Speed, Sight, Reach, InReach;
            public Cell Home;
            public Room Room;
            public bool Chasing;
            public int[] HomeField;
        }

        private const int Straight = 10, Diagonal = 14, Far = int.MaxValue;
        private static readonly int[] Dx = { 1, -1, 0, 0, 1, 1, -1, -1 }, Dy = { 0, 0, 1, -1, 1, -1, 1, -1 };

        private readonly Dungeon _d;
        private readonly GeneratorConfig _gen;
        private readonly BotConfig _cfg;
        private readonly int _w, _h;
        private readonly bool[] _open;                  // şu an geçilebilir hücreler (kilitli kapı kapalı)
        private readonly int[] _danger;
        private readonly SortedSet<long> _queue = new SortedSet<long>();
        private readonly List<Enemy> _enemies = new List<Enemy>();
        private readonly Dictionary<int, int> _keys = new Dictionary<int, int>();   // hücre -> anahtar

        private BotSimulator(Dungeon d, GeneratorConfig gen, BotConfig cfg)
        {
            _d = d; _gen = gen; _cfg = cfg; _w = d.Width; _h = d.Height;
            _open = new bool[_w * _h];
            _danger = new int[_w * _h];
            for (int x = 0; x < _w; x++)
                for (int y = 0; y < _h; y++) _open[Id(x, y)] = d.IsWalkable(x, y);

            foreach (SpawnPoint s in d.Spawns)
            {
                if (s.Kind == SpawnKind.Door) _open[Id(s.Cell.X, s.Cell.Y)] = false;
                if (s.Kind == SpawnKind.Key) _keys[Id(s.Cell.X, s.Cell.Y)] = s.KeyId;
                if (s.Kind != SpawnKind.Enemy) continue;

                EnemyType type = gen.EnemyTypes[s.TypeIndex];
                _enemies.Add(new Enemy
                {
                    X = s.Cell.X, Y = s.Cell.Y, Home = s.Cell, Room = d.Rooms[s.RoomId],
                    Speed = gen.EnemySpeed * type.SpeedScale,
                    Sight = gen.EnemyDetectionBase + s.Tier + type.DetectionBonus,
                    Reach = cfg.AttackRange + cfg.EnemyRadius * (type.SizeScale - 1f),
                });
            }
        }

        /// <summary>Haritayı baştan sona oynar. <paramref name="gen"/> haritayı üreten ayar olmalı.</summary>
        public static BotResult Play(Dungeon d, GeneratorConfig gen, BotConfig cfg)
        {
            return new BotSimulator(d, gen, cfg).Run();
        }

        private BotResult Run()
        {
            var result = new BotResult { Outcome = BotOutcome.TimedOut };
            var visited = new HashSet<int>();
            var route = new List<int>();
            Cell at = _d.StartRoom.Center;
            int exit = Id(_d.BossRoom.Center.X, _d.BossRoom.Center.Y);
            float x = at.X, y = at.Y;
            int[] playerField = null;
            result.Path.Add(at);
            Visit(at, visited);

            for (int tick = 1; tick * _cfg.TimeStep <= _cfg.MaxSeconds; tick++)
            {
                result.Seconds = tick * _cfg.TimeStep;

                float walk = _cfg.PlayerSpeed * _cfg.TimeStep;
                while (walk > 0f)
                {
                    if (route.Count == 0 && !Plan(at, exit, route)) { result.Outcome = BotOutcome.Stuck; return Finish(result, visited); }

                    int next = route[0];
                    if (!StepTowards(ref x, ref y, next % _w, next / _w, ref walk)) break;

                    at = new Cell(next % _w, next / _w);
                    route.RemoveAt(0);
                    playerField = null;
                    result.Path.Add(at);
                    Visit(at, visited);

                    if (TakeKey(next)) { result.KeysCollected++; route.Clear(); }
                    if (next == exit) { result.Outcome = BotOutcome.Finished; return Finish(result, visited); }

                    // Düşmanlar yer değiştirdi: yolu birkaç adımda bir yeniden düşün
                    if (result.Path.Count % 3 == 0) route.Clear();
                }

                bool chased = false;
                foreach (Enemy e in _enemies)
                {
                    float dist = Distance(e.X, e.Y, x, y);
                    e.InReach = dist <= e.Reach ? e.InReach + _cfg.TimeStep : 0f;
                    if (e.InReach >= _cfg.AttackDelay) { result.Outcome = BotOutcome.Caught; return Finish(result, visited); }

                    bool sees = dist <= e.Sight && InGuardArea(e.Room, x, y);
                    if (sees && !e.Chasing) result.TimesSeen++;
                    e.Chasing = sees;
                    chased |= sees;

                    if (sees)
                    {
                        if (playerField == null) playerField = Field(Id(at.X, at.Y), false);
                        MoveEnemy(e, playerField, x, y);
                    }
                    else if (Distance(e.X, e.Y, e.Home.X, e.Home.Y) > 0.3f)
                    {
                        if (e.HomeField == null) e.HomeField = Field(Id(e.Home.X, e.Home.Y), false);
                        MoveEnemy(e, e.HomeField, e.Home.X, e.Home.Y);
                    }
                }
                if (chased) result.ChasedSeconds += _cfg.TimeStep;
            }
            return Finish(result, visited);
        }

        private BotResult Finish(BotResult r, HashSet<int> visited)
        {
            r.Explored = (float)visited.Count / _d.Rooms.Count;
            return r;
        }

        private void Visit(Cell c, HashSet<int> visited)
        {
            foreach (Room r in _d.Rooms) if (r.IsFloorAt(c.X, c.Y)) visited.Add(r.Id);
        }

        private bool TakeKey(int cell)
        {
            int id;
            if (!_keys.TryGetValue(cell, out id)) return false;
            _keys.Remove(cell);
            foreach (SpawnPoint s in _d.Spawns)
                if (s.Kind == SpawnKind.Door && s.KeyId == id) _open[Id(s.Cell.X, s.Cell.Y)] = true;
            foreach (Enemy e in _enemies) e.HomeField = null;       // yeni yol açılmış olabilir
            return true;
        }

        // ---------- Karar ----------

        /// <summary>Çıkışa yol varsa oraya, yoksa en ucuz anahtara giden yolu kurar.</summary>
        private bool Plan(Cell from, int exit, List<int> route)
        {
            MarkDanger();
            int start = Id(from.X, from.Y);
            int[] cost = Field(start, true);

            int goal = cost[exit] < Far ? exit : -1;
            if (goal < 0)
                foreach (int cell in _keys.Keys)
                    if (cost[cell] < Far && (goal < 0 || cost[cell] < cost[goal] || (cost[cell] == cost[goal] && cell < goal))) goal = cell;
            if (goal < 0 || goal == start) return false;

            // Hedeften geriye: maliyeti tam olarak açıklayan komşuyu izle
            for (int c = goal; c != start;)
            {
                route.Add(c);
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

        /// <summary>Düşmanın şu an görebileceği hücreler pahalı; yaklaştıkça daha pahalı.</summary>
        private void MarkDanger()
        {
            Array.Clear(_danger, 0, _danger.Length);
            if (_cfg.DangerCost <= 0f) return;
            foreach (Enemy e in _enemies)
            {
                int r = (int)Math.Ceiling(e.Sight);
                for (int x = Math.Max(0, (int)e.X - r); x <= Math.Min(_w - 1, (int)e.X + r); x++)
                    for (int y = Math.Max(0, (int)e.Y - r); y <= Math.Min(_h - 1, (int)e.Y + r); y++)
                    {
                        float dist = Distance(e.X, e.Y, x, y);
                        if (dist > e.Sight || !InGuardArea(e.Room, x, y)) continue;
                        _danger[Id(x, y)] += (int)(Straight * _cfg.DangerCost * (1f + 2f * (1f - dist / e.Sight)));
                    }
            }
        }

        // ---------- Hareket ----------

        private void MoveEnemy(Enemy e, int[] field, float targetX, float targetY)
        {
            float walk = e.Speed * _cfg.TimeStep;
            int here = Id((int)Math.Round(e.X), (int)Math.Round(e.Y));
            if (field[here] <= Diagonal) { StepTowards(ref e.X, ref e.Y, targetX, targetY, ref walk); return; }

            int best = -1;
            for (int i = 0; i < 8; i++)
            {
                int n = Neighbor(here, i);
                if (n >= 0 && field[n] < field[here] && (best < 0 || field[n] < field[best])) best = n;
            }
            if (best >= 0) StepTowards(ref e.X, ref e.Y, best % _w, best / _w, ref walk);
        }

        /// <summary>Hedefe doğru en çok <paramref name="walk"/> kadar gider; vardıysa true ve kalan yolu bırakır.</summary>
        private static bool StepTowards(ref float x, ref float y, float tx, float ty, ref float walk)
        {
            float dist = Distance(x, y, tx, ty);
            if (dist <= walk) { x = tx; y = ty; walk -= dist; return true; }
            x += (tx - x) / dist * walk;
            y += (ty - y) / dist * walk;
            walk = 0f;
            return false;
        }

        /// <summary>NPC.PlayerInGuardArea: odanın dikdörtgeni + pay.</summary>
        private bool InGuardArea(Room r, float x, float y)
        {
            float m = _gen.EnemyGuardMargin;
            return x >= r.X - m && x <= r.X + r.W - 1 + m && y >= r.Y - m && y <= r.Y + r.H - 1 + m;
        }

        // ---------- Izgara ----------

        /// <summary>Bir hücreden her yere en ucuz maliyet (Dijkstra, 8 yön). Ulaşılamayan = Far.</summary>
        private int[] Field(int from, bool withDanger)
        {
            var cost = new int[_w * _h];
            for (int i = 0; i < cost.Length; i++) cost[i] = Far;
            cost[from] = 0;
            _queue.Clear();
            _queue.Add(from);
            while (_queue.Count > 0)
            {
                long top = _queue.Min;
                _queue.Remove(top);
                int c = (int)(top & 0xFFFFFFFF);
                for (int i = 0; i < 8; i++)
                {
                    int n = Neighbor(c, i);
                    if (n < 0) continue;
                    int next = cost[c] + (i < 4 ? Straight : Diagonal) + (withDanger ? _danger[n] : 0);
                    if (next >= cost[n]) continue;
                    if (cost[n] < Far) _queue.Remove(((long)cost[n] << 32) | (uint)n);
                    cost[n] = next;
                    _queue.Add(((long)next << 32) | (uint)n);
                }
            }
            return cost;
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

        private static float Distance(float ax, float ay, float bx, float by)
        {
            float dx = ax - bx, dy = ay - by;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }
    }
}
