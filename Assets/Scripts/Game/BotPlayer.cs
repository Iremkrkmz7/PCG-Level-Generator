using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PCG.Core;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Hands the player over to the bot (key B by default): takes the key, goes through the door, reaches the exit.
/// Decisions come from the same code as the simulated bot (BotBrain); this only drives the NavMeshAgent.
///
/// No need to add it to the scene by hand: it attaches itself to the player when the game starts.
/// </summary>
public class BotPlayer : MonoBehaviour
{
    public KeyCode toggleKey = KeyCode.B;
    public BotConfig config = new BotConfig();
    [Tooltip("How many cells ahead to aim (too small makes the bot stutter)")]
    public int lookAhead = 2;
    [Tooltip("Replans the route at least this often, in seconds")]
    public float replanInterval = 0.3f;

    public bool Playing { get; private set; }

    private readonly List<Cell> route = new List<Cell>();
    private readonly List<Threat> threats = new List<Threat>();
    private NavMeshAgent agent;
    private Player manual;
    private Dungeon dungeon;
    private BotBrain brain;
    private NPC[] enemies;
    private Cell at, target;
    private int stepsSincePlan;
    private float nextPlan;
    private string measuring;          // progress shown on screen while measuring

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AttachToPlayer()
    {
        LevelManager lm = LevelManager.Instance;
        if (lm == null || lm.builder == null || lm.builder.player == null) return;
        if (lm.builder.player.GetComponent<BotPlayer>() == null) lm.builder.player.gameObject.AddComponent<BotPlayer>();
    }

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        manual = GetComponent<Player>();
    }

    /// <summary>Gives control to the bot or takes it back.</summary>
    public void SetPlaying(bool on)
    {
        Playing = on;
        if (manual != null) manual.enabled = !on;      // clicks must not disturb the route while the bot plays
        dungeon = null;                                // read the map from scratch
        if (!on && agent.isOnNavMesh) agent.ResetPath();
    }

    void Update()
    {
        if (Input.GetKeyDown(toggleKey)) SetPlaying(!Playing);
        LevelManager lm = LevelManager.Instance;
        if (!Playing || Time.timeScale == 0f || lm.builder.Current == null || !agent.isOnNavMesh) return;

        if (lm.builder.Current != dungeon) ReadDungeon(lm.builder.Current);

        foreach (SpawnPoint s in dungeon.Spawns)
            if (s.Kind == SpawnKind.Key && lm.HasKey(s.KeyId) && brain.TakeKey(s.KeyId)) nextPlan = 0f;

        Cell now = CellAt(transform.position);
        if (dungeon.IsWalkable(now.X, now.Y) && !Same(now, at)) { at = now; stepsSincePlan++; }

        // Same rate as the simulation: every three cells. The time limit helps if it gets stuck on a wall.
        if (Time.time < nextPlan && stepsSincePlan < 3) { Follow(); return; }
        nextPlan = Time.time + replanInterval;
        stepsSincePlan = 0;
        brain.Plan(at, ReadThreats(), route);
        target = new Cell(-1, -1);
        Follow();
    }

    void ReadDungeon(Dungeon d)
    {
        dungeon = d;
        brain = new BotBrain(d, config.DangerCost);
        enemies = FindObjectsByType<NPC>(FindObjectsSortMode.None);
        at = d.StartRoom.Center;
        nextPlan = 0f;
    }

    /// <summary>Walks to a point slightly ahead on the path; with no path, to the middle of its cell (on top of the key).</summary>
    void Follow()
    {
        for (int i = route.Count - 1; i >= 0; i--)
            if (Same(route[i], at)) { route.RemoveRange(0, i + 1); break; }

        Cell next = route.Count == 0 ? at : route[Mathf.Min(lookAhead, route.Count - 1)];
        if (Same(next, target)) return;
        target = next;
        agent.SetDestination(LevelManager.Instance.builder.CellToWorld(next.X, next.Y, 0f));
    }

    List<Threat> ReadThreats()
    {
        threats.Clear();
        float size = LevelManager.Instance.builder.cellSize;
        foreach (NPC e in enemies)
        {
            if (e == null) continue;
            Vector2 p = ToGrid(e.transform.position.x, e.transform.position.z);
            Vector2 min = ToGrid(e.guardMin.x, e.guardMin.y), max = ToGrid(e.guardMax.x, e.guardMax.y);
            threats.Add(new Threat
            {
                X = p.x, Y = p.y, Sight = e.detectionRange / size,
                MinX = min.x, MinY = min.y, MaxX = max.x, MaxY = max.y,
            });
        }
        return threats;
    }

    static Vector2 ToGrid(float x, float z)
    {
        DungeonBuilder b = LevelManager.Instance.builder;
        return new Vector2(x - b.transform.position.x, z - b.transform.position.z) / b.cellSize;
    }

    static Cell CellAt(Vector3 world)
    {
        Vector2 g = ToGrid(world.x, world.z);
        return new Cell(Mathf.RoundToInt(g.x), Mathf.RoundToInt(g.y));
    }

    static bool Same(Cell a, Cell b) { return a.X == b.X && a.Y == b.Y; }

    void OnGUI()
    {
        if (!Playing && measuring == null) return;
        string text = measuring ?? "BOT IS PLAYING (" + toggleKey + ": stop)";
        GUI.Box(new Rect(Screen.width * 0.5f - 220f, 8f, 440f, 26f), text);
    }

    // ---------- Comparison with the simulation ----------

    /// <summary>
    /// Plays the same maps both in the game and in BotSimulator, and returns the result as a Markdown table.
    /// Only the FIRST level of run seeds 1..maps; the game runs speed times faster.
    /// report is called after every map (table, finished?), so an interrupted run keeps what it has.
    /// </summary>
    public IEnumerator CompareWithSimulation(int maps, float speed, System.Action<string, bool> report)
    {
        LevelManager lm = LevelManager.Instance;
        GeneratorConfig cfg = lm.baseConfig.ForLevel(0);
        var rows = new StringBuilder("| Seed | In game | In simulation | Time: game / sim | Times seen: game / sim |\n|---|---|---|---|---|\n");
        int same = 0, gameWins = 0, simWins = 0, bothWon = 0;
        float ratio = 0f;

        for (int i = 1; i <= maps; i++)
        {
            measuring = "MEASURING: map " + i + " / " + maps + " (all level 1)";
            lm.ApplySeed(i.ToString());
            Time.timeScale = speed;
            SetPlaying(true);
            Dungeon d = lm.builder.Current;
            BotResult sim = BotSimulator.Play(d, cfg, config);

            NPC[] watched = FindObjectsByType<NPC>(FindObjectsSortMode.None);
            var chasing = new bool[watched.Length];
            float seconds = 0f;
            int seen = 0;
            while (lm.builder.Current == d && Time.timeScale > 0f && seconds < config.MaxSeconds)
            {
                yield return null;
                seconds += Time.deltaTime;
                for (int e = 0; e < watched.Length; e++)
                {
                    bool now = watched[e] != null && watched[e].currentState == NPCState.Chase;
                    if (now && !chasing[e]) seen++;
                    chasing[e] = now;
                }
            }

            BotOutcome game = lm.builder.Current != d ? BotOutcome.Finished
                            : Time.timeScale == 0f ? BotOutcome.Caught : BotOutcome.TimedOut;
            if (game == sim.Outcome) same++;
            if (game == BotOutcome.Finished) gameWins++;
            if (sim.Outcome == BotOutcome.Finished) simWins++;
            if (game == BotOutcome.Finished && sim.Outcome == BotOutcome.Finished) { bothWon++; ratio += seconds / sim.Seconds; }
            rows.AppendFormat(CultureInfo.InvariantCulture, "| {0} | {1} | {2} | {3:F1} / {4:F1} s | {5} / {6} |\n",
                i, Name(game), Name(sim.Outcome), seconds, sim.Seconds, seen, sim.TimesSeen);

            string head = string.Format(CultureInfo.InvariantCulture,
                "Same outcome: {0}/{1}. Finished: {2} in game, {3} in simulation. On maps finished in both, game time is {4:F2}x the simulated time.\n\n",
                same, i, gameWins, simWins, bothWon == 0 ? 0f : ratio / bothWon);
            report(head + rows, i == maps);
        }
        measuring = null;
        SetPlaying(false);
    }

    static string Name(BotOutcome o)
    {
        return o == BotOutcome.Finished ? "finished" : o == BotOutcome.Caught ? "caught" : o == BotOutcome.Stuck ? "stuck" : "timed out";
    }
}
