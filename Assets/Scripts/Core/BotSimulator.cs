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
    ///
    /// Hesap bilerek double: Unity'nin Mono'su float ara sonuçları farklı hassasiyette
    /// tutuyor, aynı harita Unity'de "yakalandı", .NET'te "bitirdi" çıkabiliyordu.
    /// </summary>
    public sealed class BotSimulator
    {
        private sealed class Enemy
        {
            public double X, Y, Speed, Reach, InReach;
            public Cell Home;
            public Threat Threat;
            public bool Chasing;
            public int[] HomeField;
        }

        private readonly Dungeon _d;
        private readonly BotConfig _cfg;
        private readonly BotBrain _brain;
        private readonly List<Enemy> _enemies = new List<Enemy>();
        private readonly List<Threat> _threats = new List<Threat>();

        private BotSimulator(Dungeon d, GeneratorConfig gen, BotConfig cfg)
        {
            _d = d; _cfg = cfg;
            _brain = new BotBrain(d, cfg.DangerCost);

            foreach (SpawnPoint s in d.Spawns)
            {
                if (s.Kind != SpawnKind.Enemy) continue;

                EnemyType type = gen.EnemyTypes[s.TypeIndex];
                _enemies.Add(new Enemy
                {
                    X = s.Cell.X, Y = s.Cell.Y, Home = s.Cell,
                    Threat = Threat.Guarding(d.Rooms[s.RoomId], (double)gen.EnemyDetectionBase + s.Tier + type.DetectionBonus, gen.EnemyGuardMargin),
                    Speed = (double)gen.EnemySpeed * type.SpeedScale,
                    Reach = cfg.AttackRange + (double)cfg.EnemyRadius * (type.SizeScale - 1.0),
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
            var route = new List<Cell>();
            Cell at = _d.StartRoom.Center;
            Cell exit = _d.BossRoom.Center;
            double x = at.X, y = at.Y, step = _cfg.TimeStep, chasedFor = 0.0;
            int[] playerField = null;
            result.Path.Add(at);
            Visit(at, visited);

            for (int tick = 1; tick * step <= _cfg.MaxSeconds; tick++)
            {
                result.Seconds = (float)(tick * step);

                double walk = _cfg.PlayerSpeed * step;
                while (walk > 0.0)
                {
                    if (route.Count == 0 && !_brain.Plan(at, Threats(), route)) { result.Outcome = BotOutcome.Stuck; return Finish(result, visited); }

                    Cell next = route[0];
                    if (!StepTowards(ref x, ref y, next.X, next.Y, ref walk)) break;

                    at = next;
                    route.RemoveAt(0);
                    playerField = null;
                    result.Path.Add(at);
                    Visit(at, visited);

                    if (_brain.TakeKeyAt(next))
                    {
                        result.KeysCollected++;
                        route.Clear();
                        foreach (Enemy e in _enemies) e.HomeField = null;       // yeni yol açılmış olabilir
                    }
                    if (next.X == exit.X && next.Y == exit.Y) { result.Outcome = BotOutcome.Finished; return Finish(result, visited); }

                    // Düşmanlar yer değiştirdi: yolu birkaç adımda bir yeniden düşün
                    if (result.Path.Count % 3 == 0) route.Clear();
                }

                bool chased = false;
                foreach (Enemy e in _enemies)
                {
                    double dist = Distance(e.X, e.Y, x, y);
                    e.InReach = dist <= e.Reach ? e.InReach + step : 0.0;
                    if (e.InReach >= _cfg.AttackDelay) { result.Outcome = BotOutcome.Caught; return Finish(result, visited); }

                    bool sees = dist <= e.Threat.Sight && e.Threat.Guards(x, y);
                    if (sees && !e.Chasing) result.TimesSeen++;
                    e.Chasing = sees;
                    chased |= sees;

                    if (sees)
                    {
                        if (playerField == null) playerField = _brain.Field(at, false);
                        MoveEnemy(e, playerField, x, y);
                    }
                    else if (Distance(e.X, e.Y, e.Home.X, e.Home.Y) > 0.3)
                    {
                        if (e.HomeField == null) e.HomeField = _brain.Field(e.Home, false);
                        MoveEnemy(e, e.HomeField, e.Home.X, e.Home.Y);
                    }
                }
                if (chased) chasedFor += step;
                result.ChasedSeconds = (float)chasedFor;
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

        // ---------- Hareket ----------

        private List<Threat> Threats()
        {
            _threats.Clear();
            foreach (Enemy e in _enemies)
            {
                Threat t = e.Threat;
                t.X = e.X; t.Y = e.Y;
                _threats.Add(t);
            }
            return _threats;
        }

        private void MoveEnemy(Enemy e, int[] field, double targetX, double targetY)
        {
            double walk = e.Speed * _cfg.TimeStep;
            Cell next;
            if (_brain.Downhill(field, new Cell((int)Math.Round(e.X), (int)Math.Round(e.Y)), out next))
                StepTowards(ref e.X, ref e.Y, next.X, next.Y, ref walk);
            else
                StepTowards(ref e.X, ref e.Y, targetX, targetY, ref walk);
        }

        /// <summary>Hedefe doğru en çok <paramref name="walk"/> kadar gider; vardıysa true ve kalan yolu bırakır.</summary>
        private static bool StepTowards(ref double x, ref double y, double tx, double ty, ref double walk)
        {
            double dist = Distance(x, y, tx, ty);
            if (dist <= walk) { x = tx; y = ty; walk -= dist; return true; }
            x += (tx - x) / dist * walk;
            y += (ty - y) / dist * walk;
            walk = 0.0;
            return false;
        }

        private static double Distance(double ax, double ay, double bx, double by)
        {
            double dx = ax - bx, dy = ay - by;
            return Math.Sqrt(dx * dx + dy * dy);
        }
    }
}
