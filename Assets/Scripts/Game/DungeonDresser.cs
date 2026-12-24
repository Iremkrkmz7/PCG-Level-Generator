using System.Collections.Generic;
using PCG.Core;
using UnityEngine;

/// <summary>
/// Dresses the generated dungeon with models. Only adds visuals: runs AFTER the NavMesh
/// bake and adds no colliders. So the map, doors, enemies and bot measurements are the
/// same with the theme on or off.
/// </summary>
public class DungeonDresser : MonoBehaviour
{
    [Tooltip("Switches between the plain cube view and the dungeon view")]
    public KeyCode toggleKey = KeyCode.G;

    // The parts in the pack are drawn for a 2 unit grid, our cell is 1 unit
    const float PackScale = 0.5f;
    const float FloorTop = 0.5f;       // top of the floor cube (see the height scheme in PCGSceneSetup)
    const float WallHeight = 1f;       // wall visible above the floor
    const float WallRelief = 0.07f;    // how far the stones stick out of the wall cell
    const int TorchSpacing = 6;        // least cells between two torches on the same wall

    static readonly Color KeyLight = new Color(0.3f, 0.6f, 1f);
    static readonly Color ExitLight = new Color(0.2f, 1f, 0.5f);
    static readonly Color RewardLight = new Color(1f, 0.8f, 0.3f);

    static bool themed = true;         // keep the choice when the level changes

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

    /// <summary>Dresses a newly built map. Does nothing without a theme.</summary>
    public void Dress(Dungeon d, DungeonBuilder owner, Transform dungeonRoot)
    {
        plain.Clear(); dressed.Clear(); lights.Clear(); wallCubes.Clear();
        if (theme == null) theme = Resources.Load<DungeonTheme>(DungeonTheme.ResourceName);
        if (theme == null || !theme.IsUsable) return;

        dungeon = d; builder = owner; root = dungeonRoot;
        RememberScene();

        // Separate stream: changing the number of props does not affect the map's randomness
        Rng rng = new Rng(d.Seed).Fork("dressing");

        DressObjects();
        foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
        {
            if (dressed.Contains(r) || r.GetComponentInParent<NPC>() != null) continue;
            // The wall cube stays with the theme too: it covers the back and top of the stone facing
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

    /// <summary>true: dungeon with models, false: plain cubes. The choice also applies to later maps.</summary>
    public void SetThemed(bool on)
    {
        if (theme == null || !theme.IsUsable) return;
        themed = on;
        Apply();
    }

    void Apply()
    {
        // Keys and coins that were picked up may be gone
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
        if (cam != null || sun != null) return;      // the values from the first setup are the originals
        cam = Camera.main;
        if (cam != null) { oldFlags = cam.clearFlags; oldBackground = cam.backgroundColor; }
        foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            if (l.type == LightType.Directional) { sun = l; break; }
        if (sun != null) { oldSunIntensity = sun.intensity; oldSunColor = sun.color; }
    }

    // ---------- Floor and walls ----------

    void DressFloor(Rng rng)
    {
        for (int x = 0; x < dungeon.Width; x++)
            for (int y = 0; y < dungeon.Height; y++)
            {
                if (!Walkable(x, y)) continue;
                bool room = theme.corridorFloor == null || InRoom(x, y);
                var go = Piece("Floor", room ? theme.floor : theme.corridorFloor, root, PackScale);
                go.transform.rotation = Quaternion.Euler(0f, 90f * rng.Range(0, 4), 0f);
                // Level with the top of the floor, so the character's feet do not sink into the stone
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

                // A wall open on all four sides = a column in a hall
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
        // The front sticks out of the cell a little, the back stays inside the wall cube
        Bounds b = go.GetComponent<Renderer>().bounds;
        Vector3 cell = builder.CellToWorld(x, y, FloorTop);
        Vector3 move = cell - new Vector3(b.center.x, b.min.y, b.center.z);
        float depth = Mathf.Abs(Vector3.Dot(b.extents, face));
        move += face * (0.5f * builder.cellSize + WallRelief - depth);
        go.transform.position += move;
        // Avoid flickering at the same height as the top of the wall cube
        go.transform.position += Vector3.up * 0.015f;
    }

    // ---------- Game objects ----------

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
            // If the corridor runs east-west, the door stands across it
            bool eastWest = Walkable(c.x + 1, c.y) && Walkable(c.x - 1, c.y);
            Quaternion turn = Quaternion.Euler(0f, eastWest ? 90f : 0f, 0f);

            // The door leaf opens with the door, the frame stays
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

    // ---------- Props ----------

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

            // On all four walls: the camera turns with the player, so any of them may be in view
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
                    // Pushed into the corner, outside the area where the character can walk
                    float push = 0.2f * builder.cellSize;
                    PlaceBottom(p, builder.CellToWorld(x, y, FloorTop) + new Vector3(sx * push, 0f, sy * push));
                }
        }
    }

    /// <summary>Hangs spaced torches on the room's wall in direction n, with a few props between them.</summary>
    void DressWallLine(Room room, Vector2Int n, Rng rng)
    {
        var along = new Vector2Int(Mathf.Abs(n.y), Mathf.Abs(n.x));
        int length = n.x == 0 ? room.W : room.H;
        int depth = n.x == 0 ? room.H : room.W;
        int sinceTorch = TorchSpacing - rng.Range(1, 3);      // keep the first torch off the corner

        for (int i = 0; i < length; i++)
        {
            sinceTorch++;
            // In L and U rooms the wall depth differs per column: find the first face from outside in
            for (int k = 0; k < depth; k++)
            {
                int x = room.X + along.x * i + (n.x > 0 ? room.W - 1 - k : n.x < 0 ? k : 0);
                int y = room.Y + along.y * i + (n.y > 0 ? room.H - 1 - k : n.y < 0 ? k : 0);
                if (!Walkable(x, y)) continue;
                if (TileAt(x + n.x, y + n.y) != Tile.Wall) break;      // corridor mouth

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

    /// <summary>Hangs a model on the side of wall cell (wx, wy) facing the room; n points from room to wall.</summary>
    Vector3 HangOnWall(string name, Mesh mesh, int wx, int wy, Vector2Int n, float size, float height, float gap)
    {
        var toRoom = new Vector3(-n.x, 0f, -n.y);
        var go = Piece(name, mesh, root, size / Mathf.Max(mesh.bounds.size.x, mesh.bounds.size.y));
        go.transform.rotation = Quaternion.LookRotation(toRoom);
        Vector3 at = builder.CellToWorld(wx, wy, FloorTop + height) + toRoom * (0.5f * builder.cellSize + WallRelief + gap);
        PlaceCenter(go, at);
        return at;
    }

    /// <summary>A cell with exactly two wall neighbours at a right angle; sx, sy is the direction of the corner.</summary>
    bool IsCorner(int x, int y, out int sx, out int sy)
    {
        bool e = TileAt(x + 1, y) == Tile.Wall, w = TileAt(x - 1, y) == Tile.Wall;
        bool n = TileAt(x, y + 1) == Tile.Wall, s = TileAt(x, y - 1) == Tile.Wall;
        sx = e ? 1 : -1; sy = n ? 1 : -1;
        return e != w && n != s;
    }

    // ---------- Helpers ----------

    Tile TileAt(int x, int y)
    {
        return x < 0 || y < 0 || x >= dungeon.Width || y >= dungeon.Height ? Tile.Empty : dungeon.Tiles[x, y];
    }

    /// <summary>Corridor cells that cross the room area count as part of the room.</summary>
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

    /// <summary>Adds a model under a scaled object without being affected by its scale.</summary>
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

    // Pivots differ from part to part, so everything is placed by its real bounds
    static void PlaceBottom(GameObject go, Vector3 at) { Bounds b = go.GetComponent<Renderer>().bounds; go.transform.position += at - new Vector3(b.center.x, b.min.y, b.center.z); }
    static void PlaceTop(GameObject go, Vector3 at) { Bounds b = go.GetComponent<Renderer>().bounds; go.transform.position += at - new Vector3(b.center.x, b.max.y, b.center.z); }
    static void PlaceCenter(GameObject go, Vector3 at) { go.transform.position += at - go.GetComponent<Renderer>().bounds.center; }
}
