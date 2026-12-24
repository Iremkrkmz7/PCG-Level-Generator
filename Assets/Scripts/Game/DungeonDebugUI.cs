using System.Text;
using PCG.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Runtime control panel, opened and closed with F1.
/// Seed input, metrics, validation result and spawn safety measurement.
///
/// Built entirely from code: needs no prefab or reference in the scene, and makes its own
/// Canvas and (if missing) EventSystem. So it survives setting the scene up again or
/// moving to another scene.
///
/// Does not touch generation: it only calls LevelManager's public API.
/// </summary>
[DisallowMultipleComponent]
public class DungeonDebugUI : MonoBehaviour
{
    [Tooltip("Key that shows or hides the panel")]
    public KeyCode toggleKey = KeyCode.F1;

    [Tooltip("Uses LevelManager.Instance if empty")]
    public LevelManager level;

    [Tooltip("Show the panel at start")]
    public bool visibleOnStart = true;

    [Tooltip("Increase if the panel is too small on a high DPI screen (1 = pixel perfect, sharpest)")]
    public float uiScale = 1f;

    [Tooltip("Steps per second in the stage viewer")]
    public float stepsPerSecond = 1.5f;

    [Tooltip("Key that shows or hides the legend under the map")]
    public KeyCode legendKey = KeyCode.L;

    private GameObject canvasObject;
    private GameObject panel;

    // Step viewer
    private GameObject mapPanel;
    private RawImage mapImage;
    private Text stepLabel;
    private Texture2D mapTexture;
    private int stepIndex;
    private int shownStep = -1;
    private Dungeon shownMap;          // the map, not the seed: the same seed can be generated again with other settings
    private bool showRegions;
    private int viewMode;              // 0 map, 1 graph, 2 both
    private MissionGraph mission;
    private RectTransform playerDot;   // where the player is on the map
    private RawImage legendImage;
    private Texture2D legendTexture;
    private int shownRoom = -2;        // node highlighted in the graph
    private bool playing;
    private float playTimer;
    private InputField seedField;
    private Slider difficulty, rooms, loops, linearity;
    private Text headerText, metricsText, validationText, searchText;

    private static readonly Color Ok = new Color(0.45f, 0.95f, 0.5f);
    private static readonly Color Bad = new Color(1f, 0.45f, 0.45f);
    private static readonly Color Dim = new Color(0.90f, 0.92f, 0.95f);

    void Start()
    {
        // This component was on the scene twice and the panels overlapped. Only the first one runs
        if (GetComponent<DungeonDebugUI>() != this) { enabled = false; Destroy(this); return; }

        EnsureEventSystem();
        Build();
        panel.SetActive(visibleOnStart);
    }

    void Update()
    {
        if (Input.GetKeyDown(legendKey) && legendImage != null)
            legendImage.gameObject.SetActive(!legendImage.gameObject.activeSelf);

        if (Input.GetKeyDown(toggleKey))
        {
            bool on = !panel.activeSelf;
            panel.SetActive(on);
            mapPanel.SetActive(on);
        }
        if (!panel.activeSelf) return;

        Refresh();
        RefreshMap();
    }

    /// <summary>Step viewer: choosing a step, playback and redrawing the texture.</summary>
    void RefreshMap()
    {
        if (viewMode == 1)
        {
            if (playerDot != null) playerDot.gameObject.SetActive(false);
            if (legendImage != null) legendImage.enabled = false;   // graph colours are different
            RefreshMissionGraph(); return;
        }
        if (legendImage != null) legendImage.enabled = true;

        LevelManager lm = Level;
        Dungeon d = (lm != null && lm.builder != null) ? lm.builder.Current : null;

        if (d == null || d.Steps.Count == 0)
        {
            stepLabel.text = "Step capture is off"
                             + System.Environment.NewLine + "(Base Config > Capture Steps)";
            mapImage.texture = null;
            mapImage.enabled = false;
            shownStep = -1;
            return;
        }

        if (playing)
        {
            playTimer += Time.unscaledDeltaTime * stepsPerSecond;
            if (playTimer >= 1f) { playTimer = 0f; stepIndex++; }
        }

        // start over when a new map is generated
        if (d != shownMap) { shownMap = d; mission = MissionOf(d); stepIndex = 0; shownStep = -1; }

        int count = d.Steps.Count;
        stepIndex = ((stepIndex % count) + count) % count;      // wrap around in both directions

        // Every frame: the player keeps moving while the texture stays the same. In the
        // "both" view the map is only part of the texture, so the dot would be misplaced.
        if (viewMode == 0) UpdatePlayerDot(lm, d);
        else playerDot.gameObject.SetActive(false);

        if (stepIndex == shownStep) return;
        shownStep = stepIndex;

        if (mapTexture != null) Destroy(mapTexture);            // do not leak the previous texture
        DungeonStep step = d.Steps[stepIndex];
        int[,] regions = null;
        int regionCount = 0;
        if (showRegions) regions = DungeonRegions.Compute(step.Tiles, d.Width, d.Height, out regionCount);
        
        // focusRegion -1: each region gets its own colour (highlighting cut-off parts is for the exporter)
        if (viewMode == 2)
        {
            // Side by side: graph on top, map below. Room numbers are shown,
            // so it is clear which node is which room.
            Texture2D g = MissionGraphTexture.Render(
                mission, 380, 186, PlayerRoom(lm));
            Texture2D m = DungeonMapTexture.Render(step, d.Width, d.Height, 186,
                                                   regions, -1, false, true, true);
            mapTexture = StackVertical(g, m, 380, 380);
            Destroy(g); Destroy(m);
        }
        else mapTexture = DungeonMapTexture.Render(step, d.Width, d.Height, 380, regions, -1);
        mapImage.texture = mapTexture;
        mapImage.enabled = true;

        stepLabel.text = step.Name + "   (" + (stepIndex + 1) + "/" + count + ")"
                         + (showRegions ? "   regions: " + regionCount : "");
    }

    /// <summary>
    /// Mission graph view: the graph of the map being played.
    /// </summary>
    void RefreshMissionGraph()
    {
        LevelManager lm = Level;
        Dungeon d = (lm != null && lm.builder != null) ? lm.builder.Current : null;
        if (d == null) { stepLabel.text = "No LevelManager"; return; }

        if (d != shownMap) { shownMap = d; mission = MissionOf(d); stepIndex = 0; shownStep = -1; }

        int room = PlayerRoom(lm);
        if (room != shownRoom) { shownRoom = room; shownStep = -1; }

        if (shownStep == -2) return;        // already drawn
        shownStep = -2;

        if (mapTexture != null) Destroy(mapTexture);
        mapTexture = MissionGraphTexture.Render(mission, 380, 380, shownRoom);
        mapImage.texture = mapTexture;
        mapImage.enabled = true;

        stepLabel.text = "Mission graph   nodes " + mission.Nodes.Count
                       + "   treasure " + mission.CountOf(NodeKind.Treasure)
                       + "   solvable " + (mission.IsSolvable() ? "YES" : "NO");
    }


    /// <summary>The map's graph. Classic maps have none, so a sample graph from the same seed is drawn.</summary>
    static MissionGraph MissionOf(Dungeon d)
    {
        return d.Mission ?? MissionGraphBuilder.Build(new MissionConfig(), new Rng(d.Seed).Fork("mission"));
    }

    /// <summary>Joins two textures (graph on top, map below).</summary>
    static Texture2D StackVertical(Texture2D top, Texture2D bottom, int w, int h)
    {
        var px = new Color32[w * h];
        for (int i = 0; i < px.Length; i++) px[i] = new Color32(18, 20, 26, 255);

        Paste(px, w, h, bottom, (w - bottom.width) / 2, 4);
        Paste(px, w, h, top, (w - top.width) / 2, h - top.height - 4);

        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Point;
        tex.SetPixels32(px);
        tex.Apply();
        return tex;
    }

    static void Paste(Color32[] dst, int dw, int dh, Texture2D src, int x0, int y0)
    {
        Color32[] s = src.GetPixels32();
        for (int y = 0; y < src.height; y++)
            for (int x = 0; x < src.width; x++)
            {
                int dx = x0 + x, dy = y0 + y;
                if (dx < 0 || dy < 0 || dx >= dw || dy >= dh) continue;
                dst[dy * dw + dx] = s[y * src.width + x];
            }
    }


    /// <summary>Index of the room the player is in; -1 if not in a room.</summary>
    int PlayerRoom(LevelManager lm)
    {
        if (lm == null || lm.builder == null || lm.builder.Current == null || lm.builder.player == null) return -1;
        Cell c = PlayerCell(lm);
        return lm.builder.Current.RoomIndexAt(c.X, c.Y);
    }

    Cell PlayerCell(LevelManager lm)
    {
        Vector3 local = lm.builder.player.transform.position - lm.builder.transform.position;
        float size = Mathf.Max(0.001f, lm.builder.cellSize);
        return new Cell(Mathf.RoundToInt(local.x / size), Mathf.RoundToInt(local.z / size));   // cells are centred on whole numbers
    }

    /// <summary>Moves the white dot on the map to the player's cell.</summary>
    void UpdatePlayerDot(LevelManager lm, Dungeon d)
    {
        if (playerDot == null) return;
        if (lm == null || lm.builder == null || lm.builder.player == null)
        {
            playerDot.gameObject.SetActive(false);
            return;
        }

        Cell c = PlayerCell(lm);
        if (c.X < 0 || c.Y < 0 || c.X >= d.Width || c.Y >= d.Height)
        {
            playerDot.gameObject.SetActive(false);
            return;
        }

        // The texture is stretched in the panel; turn the cell into a relative position
        RectTransform view = (RectTransform)playerDot.parent;
        float px = (c.X + 0.5f) / d.Width * view.rect.width;
        float py = (c.Y + 0.5f) / d.Height * view.rect.height;

        playerDot.anchoredPosition = new Vector2(px, py);
        playerDot.gameObject.SetActive(true);
    }


    LevelManager Level
    {
        get { return level != null ? level : LevelManager.Instance; }
    }

    // ---------- refreshed every frame ----------

    void Refresh()
    {
        LevelManager lm = Level;
        if (lm == null || lm.builder == null) { headerText.text = "No LevelManager"; return; }

        Dungeon d = lm.builder.Current;
        string where = lm.Custom != null ? "Your settings: map " + (lm.CurrentLevel + 1)
                                         : "Level " + (lm.CurrentLevel + 1) + " / " + lm.levelCount;
        headerText.text = where +
                          "\nRun seed: " + lm.RunSeed +
                          "\nRewards: " + lm.CoinsCollected +
                          "   keys: " + lm.KeysCollected;

        SearchResult found = lm.Found;
        searchText.text = lm.Searching ? "Searching... candidate " + lm.SearchTried + " / max " + lm.baseConfig.SearchCandidates
            : found == null ? ""
            : "Wanted " + Mathf.RoundToInt(found.Wanted * 100f) + "%   measured " + Mathf.RoundToInt(found.Measured * 100f) + "%"
              + "\n" + found.Caught + " of " + found.Bots + " bots caught, " + found.Tried + " candidates tried";

        if (d == null) { metricsText.text = "(no map)"; validationText.text = ""; return; }

        DungeonMetrics m = d.Metrics;
        StringBuilder sb = new StringBuilder();
        sb.Append("Map  ").Append(d.Width).Append(" x ").Append(d.Height).Append('\n');
        sb.Append("Rooms  ").Append(m.RoomCount).Append('\n');
        sb.Append("Edges  ").Append(m.EdgeCount).Append('\n');
        sb.Append("Loops  ").Append(m.LoopCount).Append('\n');
        sb.Append("Critical path  ").Append(m.CriticalPathRooms).Append(" rooms / ")
          .Append(m.CriticalPathCells).Append(" cells\n");
        sb.Append("Dead ends  ").Append(Num(m.DeadEndRatio * 100f, "F0")).Append('%').Append('\n');
        sb.Append("Floor coverage  ").Append(Num(m.FloorCoverage * 100f, "F1")).Append('%').Append('\n');
        sb.Append("Attempts  ").Append(m.Attempts).Append('\n');
        sb.Append("Generated in  ").Append(Num(m.GenerationMs, "F2")).Append(" ms\n");

        // Spawn safety: shows "I die right away" problems without logging to the Console
        float near = lm.builder.NearestEnemyAtSpawn;
        sb.Append("Nearest enemy at spawn  ")
          .Append(near < 0f ? "none" : Num(near, "F2") + " units");
        metricsText.text = sb.ToString();

        bool valid = d.Validation != null && d.Validation.IsValid;
        validationText.color = valid ? Ok : Bad;
        validationText.text = valid
            ? "VALID"
            : "INVALID\n" + string.Join("\n", d.Validation.Errors.ToArray());
    }

    // ---------- build the UI from code ----------

    void Build()
    {
        Canvas canvas = MakeCanvas();

        panel = MakeBox(canvas.transform, new Vector2(16f, -16f), new Vector2(380f, 742f),
                        new Color(0.06f, 0.07f, 0.10f, 0.97f));

        float y = -12f;
        y = AddTitle(panel.transform, y, "PCG — Control Panel   (" + toggleKey + ")");
        headerText = AddLabel(panel.transform, ref y, 66f, Dim);

        y -= 4f;
        seedField = AddInput(panel.transform, ref y);
        y = AddButton(panel.transform, y, "Apply this seed  (from level 1)", OnApplySeed);
        y = AddButton(panel.transform, y, "Random seed  (ignores the box)", OnRandomSeed);

        var t = new GenerationTarget();
        y -= 6f;
        y = AddTitle(panel.transform, y, "Design your own map");
        difficulty = AddSlider(panel.transform, ref y, "Difficulty", 0f, 100f, t.Difficulty * 100f, "%");
        rooms = AddSlider(panel.transform, ref y, "Rooms", GenerationTarget.MinRooms, GenerationTarget.MaxRooms, t.Rooms, "");
        loops = AddSlider(panel.transform, ref y, "Shortcuts (max)", 0f, GenerationTarget.MaxLoops, t.Loops, "");
        linearity = AddSlider(panel.transform, ref y, "Linearity", 0f, 100f, t.Linearity * 100f, "%");
        AddSmallButton(panel.transform, 12f, y, 174f, "Apply to this map", delegate { OnBuildCustom(false); });
        AddSmallButton(panel.transform, 194f, y, 174f, "Generate new map", delegate { OnBuildCustom(true); });
        y -= 34f;
        y = AddButton(panel.transform, y, "Find a map this hard  (bot tested)", delegate { if (Level != null) Level.FindCustom(Wanted()); });
        searchText = AddLabel(panel.transform, ref y, 36f, Ok);

        y -= 6f;
        metricsText = AddLabel(panel.transform, ref y, 215f, Dim);
        validationText = AddLabel(panel.transform, ref y, 60f, Ok);

        BuildMapPanel(canvas);
    }

    void BuildMapPanel(Canvas canvas)
    {
        mapPanel = MakeBoxRight(canvas.transform, new Vector2(-16f, -16f), new Vector2(404f, 582f),
                                new Color(0.06f, 0.07f, 0.10f, 0.97f));

        stepLabel = MakeText(mapPanel.transform, -10f, 24f, 15, Color.white, "");

        // Image and RawImage cannot share an object: Graphic has [DisallowMultipleComponent] and
        // the second one is silently not added. So the map is a separate object with only a RawImage.
        GameObject view = new GameObject("Map", typeof(RawImage));
        view.transform.SetParent(mapPanel.transform, false);
        RectTransform vrt = view.GetComponent<RectTransform>();
        vrt.anchorMin = vrt.anchorMax = new Vector2(0f, 1f);
        vrt.pivot = new Vector2(0f, 1f);
        vrt.anchoredPosition = new Vector2(12f, -38f);
        vrt.sizeDelta = new Vector2(380f, 380f);
        mapImage = view.GetComponent<RawImage>();
        mapImage.enabled = false;              // no white box until the texture arrives

        // Player marker: redrawing the texture every frame would be expensive, so a small
        // UI dot sits on top and only its position is updated.
        GameObject dot = new GameObject("PlayerDot", typeof(Image));
        dot.transform.SetParent(view.transform, false);
        dot.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.95f);
        playerDot = dot.GetComponent<RectTransform>();
        playerDot.anchorMin = playerDot.anchorMax = new Vector2(0f, 0f);
        playerDot.pivot = new Vector2(0.5f, 0.5f);
        playerDot.sizeDelta = new Vector2(9f, 9f);
        playerDot.gameObject.SetActive(false);

        // Legend: the map should be readable on its own
        GameObject leg = new GameObject("Legend", typeof(RawImage));
        leg.transform.SetParent(mapPanel.transform, false);
        RectTransform lrt = leg.GetComponent<RectTransform>();
        lrt.anchorMin = lrt.anchorMax = new Vector2(0f, 1f);
        lrt.pivot = new Vector2(0f, 1f);
        lrt.anchoredPosition = new Vector2(12f, -424f);
        lrt.sizeDelta = new Vector2(380f, 66f);
        legendImage = leg.GetComponent<RawImage>();
        legendTexture = DungeonMapTexture.RenderLegend(380, 66);
        legendImage.texture = legendTexture;

        float y = -500f;
        AddSmallButton(mapPanel.transform, 12f, y, 92f, "< Back", delegate { Step(-1); });
        AddSmallButton(mapPanel.transform, 110f, y, 184f, "Play / Pause", delegate { playing = !playing; });
        AddSmallButton(mapPanel.transform, 300f, y, 92f, "Next >", delegate { Step(1); });
        AddSmallButton(mapPanel.transform, 12f, y - 34f, 184f, "Regions",
                       delegate { showRegions = !showRegions; shownStep = -1; });
        AddSmallButton(mapPanel.transform, 208f, y - 34f, 184f, "View: map / graph / both",
                       delegate { viewMode = (viewMode + 1) % 3; shownStep = -1; });
    }

    void Step(int delta)
    {
        playing = false;
        stepIndex += delta;
    }

    void OnApplySeed()
    {
        if (Level != null) Level.ApplySeed(seedField.text);
    }

    void OnBuildCustom(bool newMap)
    {
        if (Level != null) Level.BuildCustom(Wanted(), newMap);
    }

    /// <summary>The current state of the sliders.</summary>
    GenerationTarget Wanted()
    {
        return new GenerationTarget
        {
            Difficulty = difficulty.value / 100f,
            Rooms = (int)rooms.value,
            Loops = (int)loops.value,
            Linearity = linearity.value / 100f,
        };
    }

    void OnRandomSeed()
    {
        if (Level == null) return;
        Level.NewRandomSeed();
        // Write the generated number into the box, so a random map you like can be made again
        seedField.text = Level.RunSeed.ToString();
    }

    Canvas MakeCanvas()
    {
        // A ScreenSpaceOverlay canvas must be a ROOT object: under another object, the parent's
        // scale affects the whole panel and blurs the text.
        GameObject go = new GameObject("PCG_DebugCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasObject = go;

        Canvas c = go.GetComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay;
        c.sortingOrder = 100;             // stay on top of the game UI

        // pixelPerfect: snaps UI elements to whole pixels. Without it, legacy Text can land on
        // half pixels and look blurry, the number one cause of blur in uGUI.
        c.pixelPerfect = true;

        // ConstantPixelSize: text does not depend on the screen resolution and is drawn 1:1.
        // With ScaleWithScreenSize, a Game view smaller than the reference shrank and blurred it.
        CanvasScaler s = go.GetComponent<CanvasScaler>();
        s.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
        s.scaleFactor = Mathf.Max(0.5f, uiScale);
        return c;
    }

    void OnDestroy()
    {
        // The Canvas is a root object; it should go when this component goes
        if (canvasObject != null) Destroy(canvasObject);
        if (mapTexture != null) Destroy(mapTexture);
        if (legendTexture != null) Destroy(legendTexture);
    }

    /// <summary>uGUI buttons and input fields do not react at all without an EventSystem.</summary>
    void EnsureEventSystem()
    {
        if (FindFirstObjectByType<EventSystem>() != null) return;
        new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
    }

    // ---------- small uGUI helpers ----------

    static Font BuiltinFont()
    {
        Font f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (f == null) f = Resources.GetBuiltinResource<Font>("Arial.ttf");
        return f;
    }

    static GameObject MakeBox(Transform parent, Vector2 pos, Vector2 size, Color color)
    {
        GameObject go = new GameObject("Panel", typeof(Image));
        go.transform.SetParent(parent, false);
        go.GetComponent<Image>().color = color;
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);   // anchor to the top left corner
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return go;
    }

    /// <summary>A box anchored to the top right corner (for the map panel).</summary>
    static GameObject MakeBoxRight(Transform parent, Vector2 pos, Vector2 size, Color color)
    {
        GameObject go = new GameObject("MapPanel", typeof(Image));
        go.transform.SetParent(parent, false);
        go.GetComponent<Image>().color = color;
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(1f, 1f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return go;
    }

    void AddSmallButton(Transform parent, float x, float y, float width, string label,
                        UnityEngine.Events.UnityAction onClick)
    {
        GameObject box = MakeBox(parent, new Vector2(x, y), new Vector2(width, 28f),
                                 new Color(0.22f, 0.40f, 0.62f, 0.95f));
        box.name = "Button";

        Text t = MakeText(box.transform, -5f, 22f, 14, Color.white, label);
        t.alignment = TextAnchor.MiddleCenter;
        RectTransform trt = t.GetComponent<RectTransform>();
        trt.anchoredPosition = new Vector2(0f, -3f);
        trt.sizeDelta = new Vector2(width, 22f);

        Button b = box.AddComponent<Button>();
        b.targetGraphic = box.GetComponent<Image>();
        b.onClick.AddListener(onClick);
    }

    static Text MakeText(Transform parent, float y, float height, int size, Color color, string body)
    {
        GameObject go = new GameObject("Text", typeof(Text));
        go.transform.SetParent(parent, false);
        Text t = go.GetComponent<Text>();
        t.font = BuiltinFont();
        t.fontSize = size;
        t.color = color;
        t.text = body;
        t.alignment = TextAnchor.UpperLeft;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(12f, y);
        rt.sizeDelta = new Vector2(356f, height);
        return t;
    }

    static float AddTitle(Transform parent, float y, string body)
    {
        MakeText(parent, y, 24f, 17, Color.white, body);
        return y - 30f;
    }

    static Text AddLabel(Transform parent, ref float y, float height, Color color)
    {
        Text t = MakeText(parent, y, height, 15, color, "");
        y -= height + 6f;
        return t;
    }

    InputField AddInput(Transform parent, ref float y)
    {
        GameObject box = MakeBox(parent, new Vector2(12f, y), new Vector2(356f, 30f),
                                 new Color(1f, 1f, 1f, 0.10f));
        box.name = "SeedInput";

        Text text = MakeText(box.transform, -5f, 22f, 15, Color.white, "");
        text.supportRichText = false;
        Text placeholder = MakeText(box.transform, -5f, 22f, 15, new Color(1f, 1f, 1f, 0.35f), "seed (e.g. ankara)");

        InputField input = box.AddComponent<InputField>();
        input.textComponent = text;
        input.placeholder = placeholder;
        input.targetGraphic = box.GetComponent<Image>();
        input.text = Level != null ? Level.seedText : "";

        y -= 36f;
        return input;
    }

    /// <summary>Name and value on the left, a slider with whole steps on the right.</summary>
    static Slider AddSlider(Transform parent, ref float y, string label, float min, float max, float value, string unit)
    {
        Text name = MakeText(parent, y, 22f, 15, Dim, "");
        name.GetComponent<RectTransform>().sizeDelta = new Vector2(170f, 22f);

        // Transparent background: clicking above or below the thin line should grab the slider too
        GameObject box = MakeBox(parent, new Vector2(188f, y), new Vector2(180f, 22f), Color.clear);
        box.name = label;
        Bar(box.transform, "Track", 0f, 1f, 6f, new Color(1f, 1f, 1f, 0.18f));

        // Slider sets the vertical bounds of fill and handle to those of the parent: the parent decides the thickness
        RectTransform fillArea = Bar(box.transform, "FillArea", 0f, 1f, 6f, Color.clear);
        RectTransform fill = Bar(fillArea, "Fill", 0f, 1f, 0f, new Color(0.36f, 0.62f, 0.92f, 1f));

        // The middle of the handle should reach both ends without leaving the box
        RectTransform area = new GameObject("HandleArea", typeof(RectTransform)).GetComponent<RectTransform>();
        area.SetParent(box.transform, false);
        area.anchorMin = Vector2.zero;
        area.anchorMax = Vector2.one;
        area.offsetMin = new Vector2(6f, 2f);
        area.offsetMax = new Vector2(-6f, -2f);
        RectTransform handle = Bar(area, "Handle", 0f, 0f, 18f, Color.white);
        handle.sizeDelta = new Vector2(12f, 0f);

        Slider s = box.AddComponent<MouseSlider>();
        s.fillRect = fill;
        s.handleRect = handle;
        s.targetGraphic = handle.GetComponent<Image>();
        s.wholeNumbers = true;
        s.minValue = min;
        s.maxValue = max;
        s.onValueChanged.AddListener(delegate(float v) { name.text = label + ": " + (int)v + unit; });
        s.SetValueWithoutNotify(value);
        name.text = label + ": " + (int)value + unit;

        y -= 26f;
        return s;
    }

    /// <summary>Same number format on every computer, whatever its language.</summary>
    static string Num(double value, string format) { return value.ToString(format, System.Globalization.CultureInfo.InvariantCulture); }

    static RectTransform Bar(Transform parent, string name, float fromX, float toX, float height, Color color)
    {
        GameObject go = new GameObject(name, typeof(Image));
        go.transform.SetParent(parent, false);
        go.GetComponent<Image>().color = color;
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(fromX, 0.5f);
        rt.anchorMax = new Vector2(toX, 0.5f);
        rt.sizeDelta = new Vector2(0f, height);
        return rt;
    }

    /// <summary>Moves with the mouse only, so the arrow keys do not change a slider that is still selected.</summary>
    class MouseSlider : Slider
    {
        public override void OnMove(AxisEventData e) { }
    }

    float AddButton(Transform parent, float y, string label, UnityEngine.Events.UnityAction onClick)
    {
        GameObject box = MakeBox(parent, new Vector2(12f, y), new Vector2(356f, 30f),
                                 new Color(0.22f, 0.40f, 0.62f, 0.95f));
        box.name = "Button";

        Text t = MakeText(box.transform, -5f, 22f, 15, Color.white, label);
        t.alignment = TextAnchor.MiddleCenter;
        RectTransform trt = t.GetComponent<RectTransform>();
        trt.anchoredPosition = new Vector2(0f, -3f);
        trt.sizeDelta = new Vector2(356f, 22f);

        Button b = box.AddComponent<Button>();
        b.targetGraphic = box.GetComponent<Image>();
        b.onClick.AddListener(onClick);

        return y - 36f;
    }
}
