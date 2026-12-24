using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

/// <summary>
/// Sets up the scene in one click: prefabs, Dungeon, GameManager, Player, camera, UI.
/// Can be run again: it finds existing objects by name and reuses them.
///
/// Height scheme (must match DungeonBuilder):
///   floor cube (1,1,1) y=0   -> top at y=0.5, where the NavMesh lies
///   wall cube (1,2,1) y=0.5  -> top at y=1.5
///   player/enemy capsule     -> collider center (0,1,0) height 2, y 0.5..2.5 in the world
///   coin y=1.0, exit trigger y 0..3
/// </summary>
public static class PCGSceneSetup
{
    const string PrefabDir = "Assets/Prefabs";
    const string MatDir = "Assets/Materials";

    [MenuItem("Tools/PCG/Set Up Scene", false, 1)]
    public static void SetupScene()
    {
        EnsureFolder("Prefabs");
        EnsureFolder("Materials");

        // 1) Materials
        Material matFloor = Mat("M_Floor", new Color(0.62f, 0.60f, 0.56f));
        Material matWall = Mat("M_Wall", new Color(0.24f, 0.25f, 0.30f));
        Material matCoin = Mat("M_Coin", new Color(1.00f, 0.80f, 0.10f));
        Material matExit = Mat("M_Exit", new Color(0.20f, 0.90f, 0.45f));
        Material matEnemy = Mat("M_Enemy", new Color(0.85f, 0.22f, 0.22f));
        Material matPlayer = Mat("M_Player", new Color(0.25f, 0.55f, 0.95f));
        Material matKey = Mat("M_Key", new Color(0.35f, 0.67f, 0.96f));    // the blue on the map

        // 2) Prefabs
        GameObject floorPf = SavePrefab("Floor", BuildFloor(matFloor));
        GameObject wallPf = SavePrefab("Wall", BuildWall(matWall));
        GameObject coinPf = SavePrefab("Coin", BuildCoin(matCoin));
        GameObject exitPf = SavePrefab("Exit", BuildExit(matExit));
        GameObject enemyPf = SavePrefab("Enemy", BuildEnemy(matEnemy));
        GameObject keyPf = SavePrefab("Key", BuildKey(matKey));
        GameObject doorPf = SavePrefab("Door", BuildDoor(matKey));

        // 3) UI (game over / win texts, hidden at the start)
        GameObject gameOverText, winText;
        BuildUI(out gameOverText, out winText);

        // 4) Player + camera
        GameObject playerGo = BuildPlayer(matPlayer);
        NavMeshAgent playerAgent = playerGo.GetComponent<NavMeshAgent>();
        AttachCamera(playerGo);

        // 5) Dungeon object
        GameObject dungeonGo = Find("Dungeon");
        dungeonGo.transform.position = Vector3.zero;
        var surface = Need<NavMeshSurface>(dungeonGo);
        surface.collectObjects = CollectObjects.Children;   // DungeonRoot is built under this
        var builder = Need<DungeonBuilder>(dungeonGo);
        builder.floorPrefab = floorPf;
        builder.wallPrefab = wallPf;
        builder.coinPrefab = coinPf;
        builder.exitPrefab = exitPf;
        builder.keyPrefab = keyPf;
        builder.doorPrefab = doorPf;
        builder.enemyPrefab = enemyPf;
        builder.navSurface = surface;
        builder.player = playerAgent;
        builder.gameOverText = gameOverText;
        builder.cellSize = 1f;
        EditorUtility.SetDirty(builder);

        // 6) GameManager
        GameObject managerGo = Find("GameManager");
        var level = Need<LevelManager>(managerGo);
        level.builder = builder;
        level.winText = winText;
        level.levelCount = 4;
        level.baseConfig.CaptureSteps = true;              // for the step viewer in the F1 panel
        Need<DungeonDebugUI>(managerGo);                   // F1 control panel (builds itself from code)
        if (string.IsNullOrEmpty(level.seedText)) level.seedText = "ankara";  // repeatable first test
        EditorUtility.SetDirty(level);

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[PCG] Scene is ready. Save with Ctrl+S, then press Play. Seed = \""
                  + level.seedText + "\" (change it on LevelManager).");
        Selection.activeGameObject = dungeonGo;
    }

    // ---------- prefab bodies ----------

    static GameObject BuildFloor(Material m)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.transform.localScale = Vector3.one;           // top at y=+0.5
        Paint(go, m);                                    // the BoxCollider stays: the raycast in Player.cs hits it
        return go;
    }

    static GameObject BuildWall(Material m)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.transform.localScale = new Vector3(1f, 2f, 1f);
        Paint(go, m);
        return go;
    }

    static GameObject BuildCoin(Material m)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.transform.localScale = new Vector3(0.45f, 0.45f, 0.45f);
        Paint(go, m);
        go.GetComponent<SphereCollider>().isTrigger = true;
        go.AddComponent<Coin>();
        return go;
    }

    static GameObject BuildExit(Material m)
    {
        // Empty root: the trigger must be tall, or it spawns at y=0 and never touches the player
        var root = new GameObject("Exit");
        var box = root.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.center = new Vector3(0f, 1.5f, 0f);
        box.size = new Vector3(1f, 3f, 1f);
        root.AddComponent<Exit>();

        var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pad.name = "Visual";
        pad.transform.SetParent(root.transform, false);
        pad.transform.localPosition = new Vector3(0f, 0.56f, 0f);   // just above the floor
        pad.transform.localScale = new Vector3(0.9f, 0.1f, 0.9f);
        Paint(pad, m);
        StripCollider(pad);
        return root;
    }

    /// <summary>Key to pick up: small blue sphere, trigger.</summary>
    static GameObject BuildKey(Material m)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.transform.localScale = new Vector3(0.5f, 0.5f, 0.5f);
        Paint(go, m);
        go.GetComponent<SphereCollider>().isTrigger = true;
        go.AddComponent<Key>();
        return go;
    }

    /// <summary>
    /// Locked door: a blue slab that fills the corridor cell. NavMeshObstacle carving cuts
    /// the NavMesh while it is closed, so the player really cannot get through.
    /// The visual is a separate child: Door.cs hides it on opening, the obstacle stays on the root.
    /// </summary>
    static GameObject BuildDoor(Material m)
    {
        var root = new GameObject("Door");

        var obstacle = root.AddComponent<NavMeshObstacle>();
        obstacle.shape = NavMeshObstacleShape.Box;
        obstacle.center = new Vector3(0f, 1f, 0f);
        obstacle.size = new Vector3(1f, 2f, 1f);
        obstacle.carving = true;                 // carve the NavMesh: really block the way

        var vis = GameObject.CreatePrimitive(PrimitiveType.Cube);
        vis.name = "Visual";
        vis.transform.SetParent(root.transform, false);
        vis.transform.localPosition = new Vector3(0f, 1f, 0f);
        vis.transform.localScale = new Vector3(0.9f, 1.8f, 0.25f);
        Paint(vis, m);
        StripCollider(vis);                      // NavMeshObstacle does the blocking, no collider needed

        root.AddComponent<Door>().visual = vis;
        return root;
    }

    static GameObject BuildEnemy(Material m)
    {
        var root = new GameObject("Enemy");
        Capsule(root, m);
        var agent = root.AddComponent<NavMeshAgent>();
        agent.radius = 0.25f;                            // must fit a corridor 1 cell wide
        agent.height = 2f;
        agent.speed = 2.2f;                              // DungeonBuilder overrides this from the config
        root.AddComponent<NPC>();
        return root;
    }

    static GameObject BuildPlayer(Material m)
    {
        GameObject root = Find("Player");
        root.tag = "Player";                             // Unity's built-in tag
        root.transform.position = Vector3.zero;

        if (root.transform.Find("Visual") == null) Capsule(root, m);

        var agent = Need<NavMeshAgent>(root);
        agent.radius = 0.25f;                            // must fit a corridor 1 cell wide
        agent.height = 2f;
        agent.speed = 5f;
        agent.angularSpeed = 720f;
        agent.acceleration = 30f;

        // NavMeshAgent moves the transform directly. Without a Rigidbody, OnTriggerEnter never
        // runs -> coin and exit silently do nothing. Kinematic, so physics does not interfere.
        var rb = Need<Rigidbody>(root);
        rb.isKinematic = true;
        rb.useGravity = false;

        Need<Player>(root);
        return root;
    }

    /// <summary>Capsule body + collider. The collider center is (0,1,0) so the capsule stands on the floor.</summary>
    static void Capsule(GameObject root, Material m)
    {
        var cap = root.GetComponent<CapsuleCollider>();
        if (cap == null) cap = root.AddComponent<CapsuleCollider>();
        cap.center = new Vector3(0f, 1f, 0f);
        cap.height = 2f;
        cap.radius = 0.4f;

        var vis = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        vis.name = "Visual";
        vis.transform.SetParent(root.transform, false);
        vis.transform.localPosition = new Vector3(0f, 1f, 0f);
        vis.transform.localScale = new Vector3(0.8f, 1f, 0.8f);
        Paint(vis, m);
        StripCollider(vis);                              // avoid a second collider
    }

    static void AttachCamera(GameObject player)
    {
        Camera cam = Camera.main;
        if (cam == null)
        {
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            cam = camGo.AddComponent<Camera>();
        }
        cam.transform.SetParent(player.transform, false);
        cam.transform.localPosition = new Vector3(0f, 18f, -12f);
        cam.transform.localRotation = Quaternion.Euler(55f, 0f, 0f);
        cam.farClipPlane = 200f;
    }

    static void BuildUI(out GameObject gameOverText, out GameObject winText)
    {
        GameObject canvasGo = Find("UI");
        var canvas = Need<Canvas>(canvasGo);
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        Need<CanvasScaler>(canvasGo);
        Need<GraphicRaycaster>(canvasGo);

        gameOverText = Label(canvasGo, "GameOverText", "GAME OVER", new Color(1f, 0.3f, 0.3f));
        winText = Label(canvasGo, "WinText", "YOU WIN!", new Color(0.4f, 1f, 0.5f));
    }

    static GameObject Label(GameObject parent, string name, string body, Color c)
    {
        Transform t = parent.transform.Find(name);
        GameObject go = t != null ? t.gameObject : new GameObject(name);
        go.transform.SetParent(parent.transform, false);

        var txt = Need<Text>(go);
        txt.text = body;
        txt.color = c;
        txt.fontSize = 48;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.font = BuiltinFont();

        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(600f, 120f);

        go.SetActive(false);                             // shown during the game
        return go;
    }

    /// <summary>The built-in font is LegacyRuntime.ttf in Unity 2022+; it used to be Arial.ttf.</summary>
    static Font BuiltinFont()
    {
        Font f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (f == null) f = Resources.GetBuiltinResource<Font>("Arial.ttf");
        return f;
    }

    // ---------- helpers ----------

    static void EnsureFolder(string leaf)
    {
        if (!AssetDatabase.IsValidFolder("Assets/" + leaf)) AssetDatabase.CreateFolder("Assets", leaf);
    }

    static Material Mat(string name, Color c)
    {
        string path = MatDir + "/" + name + ".mat";
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null) return existing;

        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Standard");
        var m = new Material(sh);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    static void Paint(GameObject go, Material m)
    {
        var r = go.GetComponent<MeshRenderer>();
        if (r != null) r.sharedMaterial = m;
    }

    static void StripCollider(GameObject go)
    {
        var c = go.GetComponent<Collider>();
        if (c != null) Object.DestroyImmediate(c);
    }

    static GameObject SavePrefab(string name, GameObject temp)
    {
        temp.name = name;
        string path = PrefabDir + "/" + name + ".prefab";
        GameObject pf = PrefabUtility.SaveAsPrefabAsset(temp, path);
        Object.DestroyImmediate(temp);
        return pf;
    }

    /// <summary>Finds the object in the scene by name, or creates it, so the script can be run again.</summary>
    static GameObject Find(string name)
    {
        GameObject go = GameObject.Find(name);
        return go != null ? go : new GameObject(name);
    }

    static T Need<T>(GameObject go) where T : Component
    {
        T c = go.GetComponent<T>();
        return c != null ? c : go.AddComponent<T>();
    }
}
