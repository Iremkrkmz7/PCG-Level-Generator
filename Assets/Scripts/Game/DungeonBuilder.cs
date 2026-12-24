using System.Collections.Generic;
using PCG.Core;
using Unity.AI.Navigation;          // Package Manager: "AI Navigation" (com.unity.ai.navigation)
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Turns the Dungeon data made by Core into a scene: floor and wall tiles,
/// runtime NavMesh bake, and placement of player, enemies, rewards and exit.
/// Replaces the old LevelGenerator.SpawnPlane/SpawnEnemies/SpawnCoins.
///
/// Three rules this class protects (each can break silently, at a high cost):
/// 1. Order: tiles -> NavMesh bake -> player -> spawns. With no floor before the bake the
///    NavMesh is empty; if the player is not moved after the bake, the agent cannot attach.
/// 2. The old level's geometry must not end up in the new bake (see Clear).
/// 3. Config and scene must agree: the agent radius must fit the corridors
///    (CheckAgentRadius), and the start must be outside enemy detection range
///    (CheckSpawnSafety). If either fails, the Console says what to do.
/// </summary>
public class DungeonBuilder : MonoBehaviour
{
    [Header("Prefabs")]
    public GameObject floorPrefab;      // 1x1 Quad/Plane or cube
    public GameObject wallPrefab;       // 1x2x1 cube
    public GameObject enemyPrefab;      // NPC.cs + NavMeshAgent
    public GameObject coinPrefab;       // Coin.cs (reward)
    public GameObject exitPrefab;       // Exit.cs (trigger)
    public GameObject keyPrefab;        // Key.cs (trigger)
    public GameObject doorPrefab;       // Door.cs + NavMeshObstacle (carving)

    [Header("Scene")]
    public NavMeshSurface navSurface;   // on this object, Collect Objects = Children
    public NavMeshAgent player;
    public GameObject gameOverText;
    public float cellSize = 1f;

    [Header("Debug")]
    public bool drawGraphGizmos = true;

    public Dungeon Current { get; private set; }

    // Every build gets its own container. Destroy() runs at the end of the frame, so the old
    // root is detached at once to keep it out of BuildNavMesh() in the same frame.
    private Transform _root;
    // Config passed to Build: needed later for the checks and for enemy detection range
    private GeneratorConfig _cfg;

    // Tier in Populate is 1 + (int)(Difficulty*3) => at most 4
    private const int MaxTier = 4;

    public Dungeon Build(GeneratorConfig cfg, ulong seed)
    {
        // If Inspector references are missing, give a clear error instead of a NullReference.
        if (!HasRequiredRefs()) return null;

        Clear();
        _cfg = cfg;

        Current = new DungeonGenerator(cfg).Generate(seed);
        Debug.Log("[PCG] seed=" + seed + " valid=" + Current.Validation.IsValid + " | " + Current.Metrics);
        if (!Current.Validation.IsValid)
            Debug.LogWarning("[PCG] Invalid: " + string.Join("; ", Current.Validation.Errors));

        _root = new GameObject("DungeonRoot_L" + Current.Width + "x" + Current.Height).transform;
        _root.SetParent(transform, false);

        CheckAgentRadius();
        CheckSpawnSafety();
        BuildTiles(Current);
        navSurface.BuildNavMesh();                 // AFTER the tiles exist
        PlacePlayer(Current);
        PlaceSpawns(Current);
        MeasureNearestEnemy();

        // Last: only adds visuals, so the NavMesh and the rules are not affected
        var dresser = GetComponent<DungeonDresser>();
        if (dresser == null) dresser = gameObject.AddComponent<DungeonDresser>();
        dresser.Dress(Current, this, _root);
        return Current;
    }

    /// <summary>
    /// Distance from the player to the nearest enemy at spawn; -1 if there are no enemies.
    /// Measures whether the calculated safe distance (CheckSpawnSafety) really holds in the
    /// scene. The debug UI shows it, so there is no need to log it to the Console.
    /// </summary>
    public float NearestEnemyAtSpawn { get; private set; }

    void MeasureNearestEnemy()
    {
        float best = float.MaxValue;
        foreach (NPC npc in _root.GetComponentsInChildren<NPC>())
        {
            float dist = Vector3.Distance(npc.transform.position, player.transform.position);
            if (dist < best) best = dist;
        }
        NearestEnemyAtSpawn = best < float.MaxValue ? best : -1f;
    }

    bool HasRequiredRefs()
    {
        var missing = new List<string>();
        if (navSurface == null) missing.Add("navSurface");
        if (player == null) missing.Add("player");
        if (floorPrefab == null) missing.Add("floorPrefab");
        if (wallPrefab == null) missing.Add("wallPrefab");
        if (missing.Count == 0) return true;
        Debug.LogError("[PCG] DungeonBuilder is missing Inspector fields: " + string.Join(", ", missing), this);
        return false;
    }

    void BuildTiles(Dungeon d)
    {
        for (int x = 0; x < d.Width; x++)
            for (int y = 0; y < d.Height; y++)
            {
                Tile t = d.Tiles[x, y];
                // A Door needs floor too. It used to match no branch: no floor was made in the door
                // cell, which left a hole in the corridor that the NavMesh could not bridge, so the
                // player could NOT GET THROUGH.
                // The door itself (the object that blocks without a key) is placed with the spawns.
                if (t == Tile.Floor || t == Tile.Corridor || t == Tile.Door)
                    Spawn(floorPrefab, CellToWorld(x, y, 0f));
                else if (t == Tile.Wall)
                    Spawn(wallPrefab, CellToWorld(x, y, 0.5f));
            }
    }

    void PlacePlayer(Dungeon d)
    {
        var c = d.StartRoom.Center;
        Vector3 pos = CellToWorld(c.X, c.Y, 0f);

        // A NavMeshAgent registers with the NavMesh in OnEnable. Both attempts used to fail:
        // (1) there is no NavMesh yet while the scene loads, (2) during BuildNavMesh() Unity
        // tries to attach existing agents again, but the player is still at (0,0,0), in empty
        // space. On an agent that failed to register, Warp and SetDestination silently do
        // nothing -> the player never walks.
        // Fix: after the bake, disable the agent, move it to the Start room, then enable it.
        player.enabled = false;
        player.transform.position = pos;
        player.enabled = true;

        if (!player.isOnNavMesh)
            Debug.LogError("[PCG] Could not attach the player to the NavMesh. The Start room may have " +
                           "no NavMesh; check Agent Radius.", player);

        player.ResetPath();
    }

    /// <summary>
    /// The start room is only safe if enemies do NOT SEE the player on spawning.
    /// In the worst case the nearest enemy's Euclidean distance is Manhattan/√2; if that is
    /// below the longest detection range, the player dies with no chance to run.
    /// </summary>
    void CheckSpawnSafety()
    {
        float maxDetection = _cfg.EnemyDetectionBase + MaxTier;
        float worstCase = _cfg.MinEnemyDistanceFromStart * cellSize / Mathf.Sqrt(2f);
        if (worstCase > maxDetection) return;

        Debug.LogWarning("[PCG] Start is not safe: nearest enemy " +
                         worstCase.ToString("F2") + " units, sight range " +
                         maxDetection.ToString("F2") + ". MinEnemyDistanceFromStart >= " +
                         Mathf.CeilToInt(maxDetection * Mathf.Sqrt(2f) / cellSize) + " is required.", this);
    }

    /// <summary>
    /// Corridors are 1 cell wide. The NavMesh bake trims agentRadius off every wall, so the
    /// width left in a corridor is cellSize - 2*agentRadius. At zero there is no NavMesh in
    /// corridors at all and the player cannot leave the Start room, with no error shown.
    /// </summary>
    void CheckAgentRadius()
    {
        float radius = NavMesh.GetSettingsByID(navSurface.agentTypeID).agentRadius;
        float usable = cellSize - 2f * radius;
        if (usable >= 0.1f) return;

        Debug.LogError("[PCG] Agent Radius (" + radius.ToString("F2") + ") is too large for corridors " + cellSize +
                       " units wide: width left " +
                       usable.ToString("F2") + ". Corridors will get no NavMesh. Set " +
                       "Window > AI > Navigation > Agents > Humanoid > Radius = " +
                       (cellSize * 0.25f).ToString("F2") + ".", this);
    }

    void PlaceSpawns(Dungeon d)
    {
        foreach (var s in d.Spawns)
        {
            Vector3 pos = CellToWorld(s.Cell.X, s.Cell.Y, 0f);
            switch (s.Kind)
            {
                case SpawnKind.Enemy:
                    if (enemyPrefab == null) break;
                    // Spawn at floor level: the NavMesh is 0.5 above the floor, and an agent spawned 1 unit
                    // higher may fail to attach with "not close enough to the NavMesh".
                    var e = Spawn(enemyPrefab, pos);
                    var npc = e.GetComponent<NPC>();
                    if (npc != null)
                    {
                        npc.gameOverText = gameOverText;
                        EnemyType type = _cfg.EnemyTypes[s.TypeIndex];
                        npc.detectionRange = _cfg.EnemyDetectionBase + s.Tier + type.DetectionBonus;  // deeper enemies see further
                        e.transform.localScale *= type.SizeScale;

                        // Speed comes from the config, not the prefab: it can be set in the Inspector
                        // without making the prefab again.
                        var agent = e.GetComponent<NavMeshAgent>();
                        if (agent != null)
                        {
                            agent.speed = _cfg.EnemySpeed * type.SpeedScale;
                            // The agent radius grows with size; the contact range must grow too, or a big enemy could not touch
                            npc.attackRange += agent.radius * (type.SizeScale - 1f);
                        }

                        // Each enemy guards its own room. RoomId was already in the spawn data but never
                        // reached the FSM. When the player leaves the room, the enemy goes home.
                        Room room = d.Rooms[s.RoomId];
                        Vector3 lo = CellToWorld(room.X, room.Y, 0f);
                        Vector3 hi = CellToWorld(room.X + room.W - 1, room.Y + room.H - 1, 0f);
                        npc.SetGuardArea(pos, new Vector2(lo.x, lo.z), new Vector2(hi.x, hi.z),
                                         _cfg.EnemyGuardMargin * cellSize);
                    }
                    break;
                case SpawnKind.Reward:
                    if (coinPrefab != null) Spawn(coinPrefab, pos + Vector3.up);   // floor top is 0.5; the middle of the player capsule is ~1.0
                    break;
                case SpawnKind.Exit:
                    if (exitPrefab != null) Spawn(exitPrefab, pos);
                    break;

                case SpawnKind.Key:
                    if (keyPrefab == null) break;
                    var k = Spawn(keyPrefab, pos + Vector3.up);          // middle of the player capsule
                    var key = k.GetComponent<Key>();
                    if (key != null) key.keyId = s.KeyId;
                    break;

                case SpawnKind.Door:
                    if (doorPrefab == null) break;
                    var dg = Spawn(doorPrefab, pos);
                    var door = dg.GetComponent<Door>();
                    if (door != null) door.keyId = s.KeyId;
                    break;
            }
        }
    }

    public Vector3 CellToWorld(int x, int y, float height)
    {
        return transform.position + new Vector3(x * cellSize, height, y * cellSize);
    }

    GameObject Spawn(GameObject prefab, Vector3 pos)
    {
        return Instantiate(prefab, pos, Quaternion.identity, _root);
    }

    public void Clear()
    {
        if (_root == null) return;
        // Order matters: detach first (NavMeshSurface collects "Children"), then disable,
        // then destroy. That way this frame's bake does not see the old geometry.
        _root.SetParent(null);
        _root.gameObject.SetActive(false);
        Destroy(_root.gameObject);
        _root = null;
    }

    // Room graph: Start green, Boss red, Treasure yellow; edges = MST + loops
    void OnDrawGizmos()
    {
        if (!drawGraphGizmos || Current == null) return;
        foreach (var e in Current.Edges)
        {
            var a = Current.Rooms[e.A].Center; var b = Current.Rooms[e.B].Center;
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(CellToWorld(a.X, a.Y, 2f), CellToWorld(b.X, b.Y, 2f));
        }
        foreach (var r in Current.Rooms)
        {
            Gizmos.color = r.Type == RoomType.Start ? Color.green
                         : r.Type == RoomType.Boss ? Color.red
                         : r.Type == RoomType.Treasure ? Color.yellow
                         : Color.Lerp(Color.white, Color.magenta, r.Difficulty);
            var c = r.Center;
            Gizmos.DrawSphere(CellToWorld(c.X, c.Y, 2f), 0.5f);
        }
    }
}
