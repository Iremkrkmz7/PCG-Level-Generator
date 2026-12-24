using System.Text;
using PCG.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// F1 ile açılıp kapanan çalışma anı kontrol paneli (docs/PLAN.md, Aşama 1).
/// Seed girişi, metrikler, doğrulama sonucu ve doğuş güvenliği ölçümü.
///
/// Tamamı koddan kurulur: sahnede hiçbir prefab/bağlantı gerektirmez, kendi
/// Canvas'ını ve (yoksa) EventSystem'ini oluşturur. Böylece sahne yeniden
/// kurulduğunda ya da başka bir sahneye taşındığında bozulmaz.
///
/// Üretim mantığına dokunmaz: yalnızca LevelManager'ın açık API'sini çağırır.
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

    // Aşama görselleştirici
    private GameObject mapPanel;
    private RawImage mapImage;
    private Text stepLabel;
    private Texture2D mapTexture;
    private int stepIndex;
    private int shownStep = -1;
    private Dungeon shownMap;          // seed değil harita: aynı seed farklı ayarla yeniden üretilebiliyor
    private bool showRegions;
    private int viewMode;              // 0 harita, 1 graf, 2 ikisi birden
    private MissionGraph mission;
    private RectTransform playerDot;   // haritada oyuncunun yeri
    private RawImage legendImage;
    private Texture2D legendTexture;
    private int shownRoom = -2;        // grafta vurgulanan dugum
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
        // Sahnede bu bileşen iki kez ekliydi; paneller üst üste biniyordu. Yalnızca ilki çalışsın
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

    /// <summary>Aşama görselleştirici: adım seçimi, oynatma ve dokunun yeniden çizimi.</summary>
    void RefreshMap()
    {
        if (viewMode == 1)
        {
            if (playerDot != null) playerDot.gameObject.SetActive(false);
            if (legendImage != null) legendImage.enabled = false;   // graf renkleri farkli
            RefreshMissionGraph(); return;
        }
        if (legendImage != null) legendImage.enabled = true;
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

        // Generate new mapilince baştan başla
        if (d != shownMap) { shownMap = d; mission = MissionOf(d); stepIndex = 0; shownStep = -1; }

        int count = d.Steps.Count;
        stepIndex = ((stepIndex % count) + count) % count;      // iki yönde de dönsün

        if (stepIndex == shownStep) return;
        shownStep = stepIndex;

        if (mapTexture != null) Destroy(mapTexture);            // önceki dokuyu sızdırma
        DungeonStep step = d.Steps[stepIndex];
        int[,] regions = null;
        int regionCount = 0;
        if (showRegions) regions = DungeonRegions.Compute(step.Tiles, d.Width, d.Height, out regionCount);
        
        // focusRegion -1: her bolge ayri renk (kopuk parca vurgusu disa aktarimda kullaniliyor)
        if (viewMode == 2)
        {
            // Yan yana karsilastirma: graf ustte, harita altta. Oda numaralari
            // acik, boylece hangi dugumun hangi oda oldugu gorunuyor.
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

        UpdatePlayerDot(lm, d);

        stepLabel.text = step.Name + "   (" + (stepIndex + 1) + "/" + count + ")"
                         + (showRegions ? "   regions: " + regionCount : "");
    }

    /// <summary>
    /// Görev grafı görünümü: oynanan haritanın kendi grafı.
    /// </summary>
    void RefreshMissionGraph()
    {
        LevelManager lm = Level;
        Dungeon d = (lm != null && lm.builder != null) ? lm.builder.Current : null;
        if (d == null) { stepLabel.text = "No LevelManager"; return; }

        if (d != shownMap) { shownMap = d; mission = MissionOf(d); stepIndex = 0; shownStep = -1; }

        int room = PlayerRoom(lm);
        if (room != shownRoom) { shownRoom = room; shownStep = -1; }

        if (shownStep == -2) return;        // zaten cizildi
        shownStep = -2;

        if (mapTexture != null) Destroy(mapTexture);
        mapTexture = MissionGraphTexture.Render(mission, 380, 380, shownRoom);
        mapImage.texture = mapTexture;
        mapImage.enabled = true;

        stepLabel.text = "Mission graph   nodes " + mission.Nodes.Count
                       + "   treasure " + mission.CountOf(NodeKind.Treasure)
                       + "   solvable " + (mission.IsSolvable() ? "YES" : "NO");
    }


    /// <summary>Haritanın grafı. Classic haritada graf yok; orada aynı seed'den örnek bir graf çizilir.</summary>
    static MissionGraph MissionOf(Dungeon d)
    {
        return d.Mission ?? MissionGraphBuilder.Build(new MissionConfig(), new Rng(d.Seed).Fork("mission"));
    }

    /// <summary>İki dokuyu üst üste birleştirir (graf üstte, harita altta).</summary>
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


    /// <summary>Oyuncunun bulundugu odanin indeksi; odada degilse -1.</summary>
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
        return new Cell(Mathf.FloorToInt(local.x / size), Mathf.FloorToInt(local.z / size));
    }

    /// <summary>Haritadaki beyaz noktayi oyuncunun hucresine tasir.</summary>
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

        // Doku panelde gerilerek gosteriliyor; hucreyi oransal konuma cevir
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

    // ---------- her karede tazelenen kısım ----------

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

        // Doğuş güvenliği: "hemen ölüyorum" sorununu Console'a log basmadan görmek için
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

    // ---------- arayüzü koddan kur ----------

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

        // Image + RawImage ayni objede olamaz: Graphic [DisallowMultipleComponent]
        // tasiyor, ikincisi sessizce eklenmez. Harita bu yuzden yalniz RawImage tasiyan ayri obje.
        GameObject view = new GameObject("Map", typeof(RawImage));
        view.transform.SetParent(mapPanel.transform, false);
        RectTransform vrt = view.GetComponent<RectTransform>();
        vrt.anchorMin = vrt.anchorMax = new Vector2(0f, 1f);
        vrt.pivot = new Vector2(0f, 1f);
        vrt.anchoredPosition = new Vector2(12f, -38f);
        vrt.sizeDelta = new Vector2(380f, 380f);
        mapImage = view.GetComponent<RawImage>();
        mapImage.enabled = false;              // doku gelene kadar beyaz kutu gorunmesin

        // Oyuncu izi: dokuyu her karede yeniden cizmek pahali olurdu, bunun yerine
        // ustune kucuk bir UI noktasi koyup konumunu guncelliyoruz.
        GameObject dot = new GameObject("PlayerDot", typeof(Image));
        dot.transform.SetParent(view.transform, false);
        dot.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.95f);
        playerDot = dot.GetComponent<RectTransform>();
        playerDot.anchorMin = playerDot.anchorMax = new Vector2(0f, 0f);
        playerDot.pivot = new Vector2(0.5f, 0.5f);
        playerDot.sizeDelta = new Vector2(9f, 9f);
        playerDot.gameObject.SetActive(false);

        // Renk aciklamasi: harita tek basina okunabilsin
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

    /// <summary>Kaydırıcıların şu anki hâli.</summary>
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
        // Üretilen sayıyı kutuya yaz: beğenilen rastgele harita böylece tekrar üretilebilir
        seedField.text = Level.RunSeed.ToString();
    }

    Canvas MakeCanvas()
    {
        // ScreenSpaceOverlay canvas KÖK obje olmalı: başka bir objenin altına
        // konursa ebeveynin ölçeği tüm panele sinip yazıyı bulanıklaştırır.
        GameObject go = new GameObject("PCG_DebugCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasObject = go;

        Canvas c = go.GetComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay;
        c.sortingOrder = 100;             // oyun UI'ının üstünde kalsın

        // pixelPerfect: UI elemanlarını tam piksel sınırına oturtur. Kapalıyken legacy
        // Text yarım piksele denk gelip bulanık görünür — uGUI'de bulanıklığın bir numaralı sebebi.
        c.pixelPerfect = true;

        // ConstantPixelSize: yazı ekran çözünürlüğünden bağımsız, piksel birebir çizilir.
        // ScaleWithScreenSize'da Game view referanstan küçükse metin küçültülüp bulanıyordu.
        CanvasScaler s = go.GetComponent<CanvasScaler>();
        s.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
        s.scaleFactor = Mathf.Max(0.5f, uiScale);
        return c;
    }

    void OnDestroy()
    {
        // Canvas kök objede duruyor; bu bileşen giderse o da gitsin
        if (canvasObject != null) Destroy(canvasObject);
        if (mapTexture != null) Destroy(mapTexture);
        if (legendTexture != null) Destroy(legendTexture);
    }

    /// <summary>uGUI butonları ve giriş kutusu EventSystem olmadan hiç tepki vermez.</summary>
    void EnsureEventSystem()
    {
        if (FindFirstObjectByType<EventSystem>() != null) return;
        new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
    }

    // ---------- küçük uGUI yardımcıları ----------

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
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);   // sol üst köşeye sabitle
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return go;
    }

    /// <summary>Sağ üst köşeye sabitlenen kutu (harita paneli için).</summary>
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

    /// <summary>Solda ad ve değer, sağda tam sayı adımlı kaydırıcı.</summary>
    static Slider AddSlider(Transform parent, ref float y, string label, float min, float max, float value, string unit)
    {
        Text name = MakeText(parent, y, 22f, 15, Dim, "");
        name.GetComponent<RectTransform>().sizeDelta = new Vector2(170f, 22f);

        // Saydam zemin: ince çizginin üstüne altına tıklamak da kaydırıcıyı tutsun
        GameObject box = MakeBox(parent, new Vector2(188f, y), new Vector2(180f, 22f), Color.clear);
        box.name = label;
        Bar(box.transform, "Track", 0f, 1f, 6f, new Color(1f, 1f, 1f, 0.18f));

        // Slider dolgunun ve tutamağın dikey sınırlarını ebeveyne eşitliyor: kalınlığı ebeveyn belirler
        RectTransform fillArea = Bar(box.transform, "FillArea", 0f, 1f, 6f, Color.clear);
        RectTransform fill = Bar(fillArea, "Fill", 0f, 1f, 0f, new Color(0.36f, 0.62f, 0.92f, 1f));

        // Tutamağın ortası uçlara tam gelsin ama kutudan taşmasın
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

    /// <summary>Yalnızca fareyle oynar; ok tuşları seçili kalan kaydırıcıyı değiştirmesin.</summary>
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
