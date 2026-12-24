using System;
using System.Collections.Generic;

namespace PCG.Core
{
    /// <summary>Values the bot and enemies have in the game (Player agent, NPC.cs, Enemy.prefab).</summary>
    [Serializable]
    public class BotConfig
    {
        public float PlayerSpeed = 5f;
        public float AttackRange = 1.2f;
        public float AttackDelay = 0.9f;    // caught after staying in range this long without a break
        public float EnemyRadius = 0.25f;
        public float DangerCost = 8f;       // extra cost, in steps, of crossing a cell an enemy sees; 0 = ignore
        public float TimeStep = 0.05f;
        public float MaxSeconds = 300f;
    }

    public enum BotOutcome { Finished, Caught, Stuck, TimedOut }

    /// <summary>Measurements of a single run.</summary>
    public sealed class BotResult
    {
        public BotOutcome Outcome;
        public float Seconds;
        public int TimesSeen;               // how many times an enemy started chasing
        public float ChasedSeconds;         // time spent with at least one enemy chasing
        public int KeysCollected;
        public float Explored;              // rooms entered / all rooms
        public readonly List<Cell> Path = new List<Cell>();
    }

    /// <summary>
    /// Plays the map without Unity: take the nearest key, go through the door it opens, reach the exit.
    /// Enemies follow the same rules as NPC.cs (each guards its room, chases whoever comes
    /// into range, and goes home when the player leaves the room).
    ///
    /// The bot knows the whole map, so this does not measure "finding the way" but how
    /// dangerous the way is. There is no randomness: the same map always gives the same result.
    ///
    /// The maths is double on purpose: Unity's Mono keeps intermediate float results at a
    /// different precision, so one map could end "caught" in Unity and "finished" in .NET.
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

        /// <summary>Plays the map from start to end. <paramref name="gen"/> must be the config that made the map.</summary>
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
                        foreach (Enemy e in _enemies) e.HomeField = null;       // a new route may have opened
                    }
                    if (next.X == exit.X && next.Y == exit.Y) { result.Outcome = BotOutcome.Finished; return Finish(result, visited); }

                    // Enemies moved: rethink the route every few steps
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

        // ---------- Movement ----------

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

        /// <summary>Moves up to <paramref name="walk"/> towards the target; if it arrives, returns true and leaves the unused distance.</summary>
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
