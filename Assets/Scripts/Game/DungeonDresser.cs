using System.Collections.Generic;
using PCG.Core;
using UnityEngine;

/// <summary>
/// Üretilmiş zindanı modellerle giydirir. Yalnızca görüntü ekler: NavMesh bake edildikten
/// SONRA çalışır, collider koymaz. Bu yüzden harita, kapılar, düşmanlar ve bot ölçümleri
/// tema açıkken de kapalıyken de aynıdır.
/// </summary>
public class DungeonDresser : MonoBehaviour
{
    [Tooltip("Oyunda sade küp görünümü ile zindan görünümü arasında geçer")]
    public KeyCode toggleKey = KeyCode.G;

    // Paketteki parçalar 2 birimlik ızgaraya göre çizilmiş, hücremiz 1 birim
    const float PackScale = 0.5f;
    const float FloorTop = 0.5f;       // zemin küpünün üstü (bkz. PCGSceneSetup yükseklik şeması)
    const float WallHeight = 1f;       // zeminin üstünde görünen duvar
    const float WallRelief = 0.07f;    // taşların duvar hücresinden dışarı taşması
    const int TorchSpacing = 6;        // aynı duvarda iki meşale arası en az hücre

    static readonly Color KeyLight = new Color(0.3f, 0.6f, 1f);
    static readonly Color ExitLight = new Color(0.2f, 1f, 0.5f);
    static readonly Color RewardLight = new Color(1f, 0.8f, 0.3f);

    static bool themed = true;         // seviye değişince de seçim korunsun

    private DungeonTheme theme;
    private DungeonBuilder builder;
    private Dungeon dungeon;
    private Transform root;
    private readonly List<Renderer> plain = new List<Renderer>();
    private readonly List<Renderer> dressed = new List<Renderer>();
    private readonly List<Light> lights = new List<Light>();
    private readonly List<Renderer> wallCubes = new List<Renderer>();
    private Material plainWall;

    private Camera cam;
    private Light sun;
    private CameraClearFlags oldFlags;
    private Color oldBackground, oldSunColor;
    private float oldSunIntensity;

    /// <summary>Yeni kurulan haritayı giydirir. Tema yoksa hiçbir şey yapmaz.</summary>
    public void Dress(Dungeon d, DungeonBuilder owner, Transform dungeonRoot)
    {
        plain.Clear(); dressed.Clear(); lights.Clear(); wallCubes.Clear();
        if (theme == null) theme = Resources.Load<DungeonTheme>(DungeonTheme.ResourceName);
        if (theme == null || !theme.IsUsable) return;

        dungeon = d; builder = owner; root = dungeonRoot;
        RememberScene();

        // Ayrı akış: süs sayısı değişse de haritanın rastgeleliğine dokunmaz
        Rng rng = new Rng(d.Seed).Fork("dressing");

        DressObjects();
        foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
        {
            if (dressed.Contains(r) || r.GetComponentInParent<NPC>() != null) continue;
            // Duvar küpü temada da kalır: taş kaplamanın arkasını ve üstünü o kapatır
            Vector2Int c = CellOf(r.transform.position);
            if (r.transform.parent == root && TileAt(c.x, c.y) == Tile.Wall && !IsColumn(c.x, c.y))
            {
                plainWall = r.sharedMaterial;
                wallCubes.Add(r);
                continue;
            }
            plain.Add(r);
        }

        DressFloor(rng);
        DressWalls();
        DressRooms(rng);
        Apply();
    }

    void Update()
    {
        if (theme == null || !theme.IsUsable || !Input.GetKeyDown(toggleKey)) return;
        SetThemed(!themed);
    }

    public bool IsThemed { get { return themed; } }

    /// <summary>true: modelli zindan, false: sade küpler. Seçim sonraki haritalarda da sürer.</summary>
    public void SetThemed(bool on)
    {
        if (theme == null || !theme.IsUsable) return;
        themed = on;
        Apply();
    }

    void Apply()
    {
        // Toplanan anahtar ve coin'ler yok olmuş olabilir
        foreach (var r in plain) if (r != null) r.enabled = !themed;
        foreach (var r in dressed) if (r != null) r.enabled = themed;
        if (theme.wallCore != null)
            foreach (var r in wallCubes) if (r != null) r.sharedMaterial = themed ? theme.wallCore : plainWall;
        foreach (var l in lights) if (l != null) l.enabled = themed;

        if (cam != null)
        {
            cam.clearFlags = themed ? CameraClearFlags.SolidColor : oldFlags;
            cam.backgroundColor = themed ? theme.background : oldBackground;
        }
        if (sun != null)
        {
            sun.intensity = themed ? theme.sunIntensity : oldSunIntensity;
            sun.color = themed ? theme.sunColor : oldSunColor;
        }
    }

    void RememberScene()
    {
        if (cam != null || sun != null) return;      // ilk kurulumdaki değerler asıl olanlar
        cam = Camera.main;
        if (cam != null) { oldFlags = cam.clearFlags; oldBackground = cam.backgroundColor; }
        foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            if (l.type == LightType.Directional) { sun = l; break; }
        if (sun != null) { oldSunIntensity = sun.intensity; oldSunColor = sun.color; }
    }

    // ---------- Zemin ve duvar ----------

    void DressFloor(Rng rng)
    {
        for (int x = 0; x < dungeon.Width; x++)
            for (int y = 0; y < dungeon.Height; y++)
            {
                if (!Walkable(x, y)) continue;
                bool room = theme.corridorFloor == null || InRoom(x, y);
                var go = Piece("Floor", room ? theme.floor : theme.corridorFloor, root, PackScale);
                go.transform.rotation = Quaternion.Euler(0f, 90f * rng.Range(0, 4), 0f);
                // Üst yüzey zeminle aynı hizada: karakterin ayağı taşa gömülmesin
                PlaceTop(go, builder.CellToWorld(x, y, FloorTop + 0.01f));
                go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
    }

    void DressWalls()
    {
        for (int x = 0; x < dungeon.Width; x++)
            for (int y = 0; y < dungeon.Height; y++)
            {
                if (TileAt(x, y) != Tile.Wall) continue;

                // Dört yanı açık duvar = salondaki sütun
                if (IsColumn(x, y))
                {
                    var c = Piece("Column", theme.column, root, 1f);
                    Vector3 size = theme.column.bounds.size;
                    c.transform.localScale = new Vector3(0.8f / size.x, WallHeight * 1.25f / size.y, 0.8f / size.z) * builder.cellSize;
                    PlaceBottom(c, builder.CellToWorld(x, y, FloorTop));
                    var ground = Piece("Floor", theme.floor, root, PackScale);
                    PlaceTop(ground, builder.CellToWorld(x, y, FloorTop + 0.01f));
                    continue;
                }

                for (int dir = 0; dir < 4; dir++)
                {
                    Vector2Int n = Dirs[dir];
                    if (Walkable(x + n.x, y + n.y)) WallPanel(x, y, n);
                }
            }
    }

    bool IsColumn(int x, int y)
    {
        return theme.column != null && Walkable(x + 1, y) && Walkable(x - 1, y) && Walkable(x, y + 1) && Walkable(x, y - 1);
    }

    static readonly Vector2Int[] Dirs = { new Vector2Int(0, 1), new Vector2Int(1, 0), new Vector2Int(0, -1), new Vector2Int(-1, 0) };

    void WallPanel(int x, int y, Vector2Int n)
    {
        var go = Piece("Wall", theme.wall, root, PackScale);
        var face = new Vector3(n.x, 0f, n.y);
        go.transform.rotation = Quaternion.LookRotation(face);
        // Ön yüzü hücre sınırından biraz taşır, arkası duvar küpünün içinde kalır
        Bounds b = go.GetComponent<Renderer>().bounds;
        Vector3 cell = builder.CellToWorld(x, y, FloorTop);
        Vector3 move = cell - new Vector3(b.center.x, b.min.y, b.center.z);
        float depth = Mathf.Abs(Vector3.Dot(b.extents, face));
        move += face * (0.5f * builder.cellSize + WallRelief - depth);
        go.transform.position += move;
        // Duvar küpünün üstüyle aynı yükseklikte titreşmesin
        go.transform.position += Vector3.up * 0.015f;
    }

    // ---------- Oyun nesneleri ----------

    void DressObjects()
    {
        foreach (var key in root.GetComponentsInChildren<Key>())
        {
            if (theme.key == null) break;
            var go = Attach("KeyModel", theme.key, key.transform, 2f);
            go.transform.rotation = Quaternion.Euler(50f, 0f, 90f);
            PlaceCenter(go, key.transform.position + Vector3.up * 0.1f);
            go.AddComponent<Spin>();
            Glow(key.transform, key.transform.position + Vector3.up * 0.6f, KeyLight, 5f, 4f);
        }

        foreach (var coin in root.GetComponentsInChildren<Coin>())
        {
            if (theme.chest == null) break;
            var go = Attach("ChestModel", theme.chest, coin.transform, 0.75f);
            go.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            Vector3 at = coin.transform.position; at.y = transform.position.y + FloorTop;
            PlaceBottom(go, at);
            Glow(coin.transform, at + Vector3.up * 1.2f, RewardLight, 3f, 3f);
        }

        foreach (var exit in root.GetComponentsInChildren<Exit>())
        {
            if (theme.exit == null) break;
            var go = Attach("HatchModel", theme.exit, exit.transform, 1.1f);
            Vector3 at = exit.transform.position; at.y = transform.position.y + FloorTop;
            PlaceBottom(go, at);
            Glow(exit.transform, at + Vector3.up * 1.2f, ExitLight, 7f, 4f);
        }

        foreach (var door in root.GetComponentsInChildren<Door>())
        {
            if (theme.door == null) break;
            Vector3 at = door.transform.position; at.y = transform.position.y + FloorTop;
            Vector2Int c = CellOf(at);
            // Koridor doğu-batı ise kapı ona dik durur
            bool eastWest = Walkable(c.x + 1, c.y) && Walkable(c.x - 1, c.y);
            Quaternion turn = Quaternion.Euler(0f, eastWest ? 90f : 0f, 0f);

            // Kanat kapıyla birlikte açılır, kasa yerinde kalır
            var leafHolder = new GameObject("DoorModel").transform;
            leafHolder.SetParent(door.transform, false);
            var leaf = Attach("Leaf", theme.door, leafHolder, 1f);
            Vector3 s = theme.door.bounds.size;
            leaf.transform.localScale = new Vector3(0.72f / s.x, 0.88f / s.y, 0.2f / s.z) * builder.cellSize;
            leaf.transform.rotation = turn;
            PlaceBottom(leaf, at);
            door.AddClosedVisual(leafHolder.gameObject);
            Glow(leafHolder, at + Vector3.up * 1.4f, KeyLight, 4f, 3f);

            if (theme.doorway != null)
            {
                var frame = Attach("DoorFrame", theme.doorway, root, PackScale);
                frame.transform.rotation = turn;
                PlaceBottom(frame, at);
            }
        }
    }

    // ---------- Süs ----------

    void DressRooms(Rng rng)
    {
        var busy = new HashSet<Vector2Int>();
        foreach (var s in dungeon.Spawns) busy.Add(new Vector2Int(s.Cell.X, s.Cell.Y));

        foreach (var room in dungeon.Rooms)
        {
            bool special = room.Type == RoomType.Start || room.Type == RoomType.Treasure || room.Type == RoomType.Boss;
            if (special && theme.carpet != null)
            {
                var c = Piece("Carpet", theme.carpet, root, 1.15f);
                PlaceBottom(c, builder.CellToWorld(room.Center.X, room.Center.Y, FloorTop + 0.02f));
            }

            // Dört duvara da: kamera oyuncuyla döndüğü için hangisinin görüneceği belli değil
            foreach (var n in Dirs) DressWallLine(room, n, rng);

            if (theme.cornerProps.Length == 0) continue;
            for (int x = room.X; x < room.X + room.W; x++)
                for (int y = room.Y; y < room.Y + room.H; y++)
                {
                    if (TileAt(x, y) != Tile.Floor || busy.Contains(new Vector2Int(x, y))) continue;
                    int sx, sy;
                    if (!IsCorner(x, y, out sx, out sy) || !rng.Chance(0.75f)) continue;
                    Mesh mesh = theme.cornerProps[rng.Range(0, theme.cornerProps.Length)];
                    var p = Piece("Prop", mesh, root, 0.55f);
                    p.transform.rotation = Quaternion.Euler(0f, rng.Range(0, 360), 0f);
                    // Köşeye yaslanır: karakterin yürüyebildiği alanın dışında kalsın
                    float push = 0.2f * builder.cellSize;
                    PlaceBottom(p, builder.CellToWorld(x, y, FloorTop) + new Vector3(sx * push, 0f, sy * push));
                }
        }
    }

    /// <summary>Odanın n yönündeki duvarına aralıklı meşale, aralarına da seyrek süs asar.</summary>
    void DressWallLine(Room room, Vector2Int n, Rng rng)
    {
        var along = new Vector2Int(Mathf.Abs(n.y), Mathf.Abs(n.x));
        int length = n.x == 0 ? room.W : room.H;
        int depth = n.x == 0 ? room.H : room.W;
        int sinceTorch = TorchSpacing - rng.Range(1, 3);      // ilk meşale köşeye yapışmasın

        for (int i = 0; i < length; i++)
        {
            sinceTorch++;
            // L ve U odalarda duvar her sütunda farklı derinlikte: dışarıdan içeri ilk yüzü bul
            for (int k = 0; k < depth; k++)
            {
                int x = room.X + along.x * i + (n.x > 0 ? room.W - 1 - k : n.x < 0 ? k : 0);
                int y = room.Y + along.y * i + (n.y > 0 ? room.H - 1 - k : n.y < 0 ? k : 0);
                if (!Walkable(x, y)) continue;
                if (TileAt(x + n.x, y + n.y) != Tile.Wall) break;      // koridor ağzı

                if (sinceTorch >= TorchSpacing) { Torch(x + n.x, y + n.y, n); sinceTorch = 0; }
                else if (theme.wallDecor.Length > 0 && sinceTorch >= 2 && rng.Chance(0.25f))
                    HangOnWall("WallDecor", theme.wallDecor[rng.Range(0, theme.wallDecor.Length)], x + n.x, y + n.y, n, 0.8f, 0.52f, 0.03f);
                break;
            }
        }
    }

    void Torch(int wx, int wy, Vector2Int n)
    {
        if (theme.torch == null) return;
        Vector3 at = HangOnWall("Torch", theme.torch, wx, wy, n, 0.55f, 0.6f, 0.07f);
        Glow(root, at + new Vector3(-n.x, 0f, -n.y) * 0.35f + Vector3.up * 0.4f, theme.torchColor, theme.torchIntensity, theme.torchRange);
    }

    /// <summary>(wx, wy) duvar hücresinin odaya bakan yüzüne model asar; n odadan duvara doğru.</summary>
    Vector3 HangOnWall(string name, Mesh mesh, int wx, int wy, Vector2Int n, float size, float height, float gap)
    {
        var toRoom = new Vector3(-n.x, 0f, -n.y);
        var go = Piece(name, mesh, root, size / Mathf.Max(mesh.bounds.size.x, mesh.bounds.size.y));
        go.transform.rotation = Quaternion.LookRotation(toRoom);
        Vector3 at = builder.CellToWorld(wx, wy, FloorTop + height) + toRoom * (0.5f * builder.cellSize + WallRelief + gap);
        PlaceCenter(go, at);
        return at;
    }

    /// <summary>Tam iki komşusu duvar olan ve bunlar dik duran hücre; sx, sy köşenin yönü.</summary>
    bool IsCorner(int x, int y, out int sx, out int sy)
    {
        bool e = TileAt(x + 1, y) == Tile.Wall, w = TileAt(x - 1, y) == Tile.Wall;
        bool n = TileAt(x, y + 1) == Tile.Wall, s = TileAt(x, y - 1) == Tile.Wall;
        sx = e ? 1 : -1; sy = n ? 1 : -1;
        return e != w && n != s;
    }

    // ---------- Yardımcılar ----------

    Tile TileAt(int x, int y)
    {
        return x < 0 || y < 0 || x >= dungeon.Width || y >= dungeon.Height ? Tile.Empty : dungeon.Tiles[x, y];
    }

    /// <summary>Oda alanından geçen koridor hücreleri de odanın parçası sayılır.</summary>
    bool InRoom(int x, int y)
    {
        foreach (var r in dungeon.Rooms)
            if (x >= r.X && y >= r.Y && x < r.X + r.W && y < r.Y + r.H) return true;
        return false;
    }

    bool Walkable(int x, int y)
    {
        Tile t = TileAt(x, y);
        return t == Tile.Floor || t == Tile.Corridor || t == Tile.Door;
    }

    Vector2Int CellOf(Vector3 world)
    {
        Vector3 local = (world - builder.transform.position) / builder.cellSize;
        return new Vector2Int(Mathf.RoundToInt(local.x), Mathf.RoundToInt(local.z));
    }

    GameObject Piece(string name, Mesh mesh, Transform parent, float scale)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localScale = Vector3.one * scale * builder.cellSize;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = theme.material;
        dressed.Add(r);
        return go;
    }

    /// <summary>Ölçekli bir nesnenin altına, onun ölçeğinden etkilenmeden model ekler.</summary>
    GameObject Attach(string name, Mesh mesh, Transform parent, float scale)
    {
        var go = Piece(name, mesh, parent, scale);
        Vector3 p = parent.lossyScale;
        Vector3 s = go.transform.localScale;
        go.transform.localScale = new Vector3(s.x / p.x, s.y / p.y, s.z / p.z);
        return go;
    }

    void Glow(Transform parent, Vector3 at, Color color, float intensity, float range)
    {
        var go = new GameObject("Glow");
        go.transform.SetParent(parent, true);
        go.transform.position = at;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.intensity = intensity;
        l.range = range;
        l.shadows = LightShadows.None;
        lights.Add(l);
    }

    // Modellerin pivotu parçadan parçaya değişiyor; hepsi gerçek sınırlarına göre oturtulur
    static void PlaceBottom(GameObject go, Vector3 at) { Bounds b = go.GetComponent<Renderer>().bounds; go.transform.position += at - new Vector3(b.center.x, b.min.y, b.center.z); }
    static void PlaceTop(GameObject go, Vector3 at) { Bounds b = go.GetComponent<Renderer>().bounds; go.transform.position += at - new Vector3(b.center.x, b.max.y, b.center.z); }
    static void PlaceCenter(GameObject go, Vector3 at) { go.transform.position += at - go.GetComponent<Renderer>().bounds.center; }
}
