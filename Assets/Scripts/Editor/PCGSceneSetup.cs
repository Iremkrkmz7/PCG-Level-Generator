using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

/// <summary>
/// Aşama 0 sahnesini tek tıkla kurar: prefablar, Dungeon, GameManager, Player, kamera, UI.
/// Tekrar çalıştırılabilir — var olan objeleri isimlerinden bulup yeniden kullanır.
///
/// Yükseklik şeması (DungeonBuilder ile uyumlu olmalı):
///   zemin küpü (1,1,1) y=0   -> üst yüzey y=0.5, NavMesh buraya oturur
///   duvar küpü (1,2,1) y=0.5 -> üst y=1.5
///   oyuncu/düşman kapsülü    -> collider center (0,1,0) height 2, dünyada y 0.5..2.5
///   coin y=1.0, exit trigger y 0..3
/// </summary>
public static class PCGSceneSetup
{
    const string PrefabDir = "Assets/Prefabs";
    const string MatDir = "Assets/Materials";

    [MenuItem("Tools/PCG/Sahneyi Kur", false, 1)]
    public static void SetupScene()
    {
        EnsureFolder("Prefabs");
        EnsureFolder("Materials");

        // 1) Materyaller
        Material matFloor = Mat("M_Floor", new Color(0.62f, 0.60f, 0.56f));
        Material matWall = Mat("M_Wall", new Color(0.24f, 0.25f, 0.30f));
        Material matCoin = Mat("M_Coin", new Color(1.00f, 0.80f, 0.10f));
        Material matExit = Mat("M_Exit", new Color(0.20f, 0.90f, 0.45f));
        Material matEnemy = Mat("M_Enemy", new Color(0.85f, 0.22f, 0.22f));
        Material matPlayer = Mat("M_Player", new Color(0.25f, 0.55f, 0.95f));
        Material matKey = Mat("M_Key", new Color(0.35f, 0.67f, 0.96f));    // haritadaki mavi

        // 2) Prefablar
        GameObject floorPf = SavePrefab("Floor", BuildFloor(matFloor));
        GameObject wallPf = SavePrefab("Wall", BuildWall(matWall));
        GameObject coinPf = SavePrefab("Coin", BuildCoin(matCoin));
        GameObject exitPf = SavePrefab("Exit", BuildExit(matExit));
        GameObject enemyPf = SavePrefab("Enemy", BuildEnemy(matEnemy));
        GameObject keyPf = SavePrefab("Key", BuildKey(matKey));
        GameObject doorPf = SavePrefab("Door", BuildDoor(matKey));

        // 3) UI (gameOver / win yazıları, başlangıçta kapalı)
        GameObject gameOverText, winText;
        BuildUI(out gameOverText, out winText);

        // 4) Player + kamera
        GameObject playerGo = BuildPlayer(matPlayer);
        NavMeshAgent playerAgent = playerGo.GetComponent<NavMeshAgent>();
        AttachCamera(playerGo);

        // 5) Dungeon objesi
        GameObject dungeonGo = Find("Dungeon");
        dungeonGo.transform.position = Vector3.zero;
        var surface = Need<NavMeshSurface>(dungeonGo);
        surface.collectObjects = CollectObjects.Children;   // DungeonRoot bunun altında kuruluyor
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
        level.baseConfig.CaptureSteps = true;              // F1 panelindeki aşama görselleştirici için
        Need<DungeonDebugUI>(managerGo);                   // F1 kontrol paneli (kendini koddan kurar)
        if (string.IsNullOrEmpty(level.seedText)) level.seedText = "ankara";  // tekrarlanabilir ilk test
        EditorUtility.SetDirty(level);

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[PCG] Sahne kuruldu. Ctrl+S ile kaydet, sonra Play'e bas. Seed = \""
                  + level.seedText + "\" (LevelManager'da degistirilebilir).");
        Selection.activeGameObject = dungeonGo;
    }

    // ---------- prefab gövdeleri ----------

    static GameObject BuildFloor(Material m)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.transform.localScale = Vector3.one;           // üst yüzey y=+0.5
        Paint(go, m);                                    // BoxCollider kalıyor: Player.cs raycast'i buna çarpıyor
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
        // Kök boş: trigger yüksek olmalı, yoksa y=0'da doğup oyuncuya hiç değmez
        var root = new GameObject("Exit");
        var box = root.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.center = new Vector3(0f, 1.5f, 0f);
        box.size = new Vector3(1f, 3f, 1f);
        root.AddComponent<Exit>();

        var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pad.name = "Visual";
        pad.transform.SetParent(root.transform, false);
        pad.transform.localPosition = new Vector3(0f, 0.56f, 0f);   // zemin üstünün hemen üstü
        pad.transform.localScale = new Vector3(0.9f, 0.1f, 0.9f);
        Paint(pad, m);
        StripCollider(pad);
        return root;
    }

    /// <summary>Alınabilir anahtar: küçük mavi küre, trigger.</summary>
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
    /// Kilitli kapı: koridor hücresini dolduran mavi levha. NavMeshObstacle carving
    /// ile kapalıyken NavMesh'i oyar — oyuncu gerçekten geçemez, sadece görsel değil.
    /// Görsel ayrı çocukta: Door.cs açılınca onu kapatıyor, obstacle kökte kalıyor.
    /// </summary>
    static GameObject BuildDoor(Material m)
    {
        var root = new GameObject("Door");

        var obstacle = root.AddComponent<NavMeshObstacle>();
        obstacle.shape = NavMeshObstacleShape.Box;
        obstacle.center = new Vector3(0f, 1f, 0f);
        obstacle.size = new Vector3(1f, 2f, 1f);
        obstacle.carving = true;                 // NavMesh'i oy: yol gerçekten kesilsin

        var vis = GameObject.CreatePrimitive(PrimitiveType.Cube);
        vis.name = "Visual";
        vis.transform.SetParent(root.transform, false);
        vis.transform.localPosition = new Vector3(0f, 1f, 0f);
        vis.transform.localScale = new Vector3(0.9f, 1.8f, 0.25f);
        Paint(vis, m);
        StripCollider(vis);                      // engel NavMeshObstacle, collider gerekmez

        root.AddComponent<Door>().visual = vis;
        return root;
    }

    static GameObject BuildEnemy(Material m)
    {
        var root = new GameObject("Enemy");
        Capsule(root, m);
        var agent = root.AddComponent<NavMeshAgent>();
        agent.radius = 0.25f;                            // 1 hucrelik koridora sigmali
        agent.height = 2f;
        agent.speed = 2.2f;                              // DungeonBuilder config'ten eziyor
        root.AddComponent<NPC>();
        return root;
    }

    static GameObject BuildPlayer(Material m)
    {
        GameObject root = Find("Player");
        root.tag = "Player";                             // Unity'nin yerleşik tag'i
        root.transform.position = Vector3.zero;

        if (root.transform.Find("Visual") == null) Capsule(root, m);

        var agent = Need<NavMeshAgent>(root);
        agent.radius = 0.25f;                            // 1 hucrelik koridora sigmali
        agent.height = 2f;
        agent.speed = 5f;
        agent.angularSpeed = 720f;
        agent.acceleration = 30f;

        // NavMeshAgent transform'u doğrudan taşır. Rigidbody olmadan OnTriggerEnter
        // hiç çalışmaz -> coin ve exit sessizce ölü kalır. Kinematic ki fizik çakışmasın.
        var rb = Need<Rigidbody>(root);
        rb.isKinematic = true;
        rb.useGravity = false;

        Need<Player>(root);
        return root;
    }

    /// <summary>Kapsül gövde + collider. Collider center (0,1,0) ki kapsül zeminin üstünde dursun.</summary>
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
        StripCollider(vis);                              // çift collider olmasın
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
        winText = Label(canvasGo, "WinText", "KAZANDIN!", new Color(0.4f, 1f, 0.5f));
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

        go.SetActive(false);                             // oyun içinde açılıyor
        return go;
    }

    /// <summary>Unity 2022+ yerleşik font adı LegacyRuntime.ttf; eski adı Arial.ttf.</summary>
    static Font BuiltinFont()
    {
        Font f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (f == null) f = Resources.GetBuiltinResource<Font>("Arial.ttf");
        return f;
    }

    // ---------- yardımcılar ----------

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

    /// <summary>Sahnedeki objeyi isminden bulur, yoksa oluşturur. Script tekrar çalışabilsin diye.</summary>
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
