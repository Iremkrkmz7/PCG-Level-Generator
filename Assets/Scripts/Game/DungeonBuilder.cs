using System.Collections.Generic;
using PCG.Core;
using Unity.AI.Navigation;          // Package Manager: "AI Navigation" (com.unity.ai.navigation)
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Core'un ürettiği Dungeon verisini sahneye döker: zemin/duvar tile'ları,
/// runtime NavMesh bake, oyuncu/düşman/ödül/çıkış yerleşimi.
/// Eski LevelGenerator.SpawnPlane/SpawnEnemies/SpawnCoins'in yerini alır.
/// </summary>
public class DungeonBuilder : MonoBehaviour
{
    [Header("Prefablar")]
    public GameObject floorPrefab;      // 1x1 Quad/Plane veya küp
    public GameObject wallPrefab;       // 1x2x1 küp
    public GameObject enemyPrefab;      // NPC.cs + NavMeshAgent
    public GameObject coinPrefab;       // Coin.cs (ödül)
    public GameObject exitPrefab;       // Exit.cs (trigger)

    [Header("Sahne")]
    public NavMeshSurface navSurface;   // bu objenin üstünde, Collect Objects = Children
    public NavMeshAgent player;
    public GameObject gameOverText;
    public float cellSize = 1f;

    [Header("Debug")]
    public bool drawGraphGizmos = true;

    public Dungeon Current { get; private set; }

    // DEĞİŞTİ: her build kendi konteynerine kurulur. Destroy() frame sonunda çalıştığı için
    // eski kök aynı frame'deki BuildNavMesh()'e karışmasın diye hiyerarşiden hemen koparılır.
    private Transform _root;

    public Dungeon Build(GeneratorConfig cfg, ulong seed)
    {
        // DEĞİŞTİ: Inspector bağlantıları eksikse NullReference yerine anlaşılır hata ver.
        if (!HasRequiredRefs()) return null;

        Clear();

        Current = new DungeonGenerator(cfg).Generate(seed);
        Debug.Log("[PCG] seed=" + seed + " valid=" + Current.Validation.IsValid + " | " + Current.Metrics);
        if (!Current.Validation.IsValid)
            Debug.LogWarning("[PCG] Geçersiz: " + string.Join("; ", Current.Validation.Errors));

        _root = new GameObject("DungeonRoot_L" + Current.Width + "x" + Current.Height).transform;
        _root.SetParent(transform, false);

        CheckAgentRadius();
        BuildTiles(Current);
        navSurface.BuildNavMesh();                 // tile'lar oluştuktan SONRA
        PlacePlayer(Current);
        PlaceSpawns(Current);
        return Current;
    }

    bool HasRequiredRefs()
    {
        var missing = new List<string>();
        if (navSurface == null) missing.Add("navSurface");
        if (player == null) missing.Add("player");
        if (floorPrefab == null) missing.Add("floorPrefab");
        if (wallPrefab == null) missing.Add("wallPrefab");
        if (missing.Count == 0) return true;
        Debug.LogError("[PCG] DungeonBuilder Inspector alanları eksik: " + string.Join(", ", missing), this);
        return false;
    }

    void BuildTiles(Dungeon d)
    {
        for (int x = 0; x < d.Width; x++)
            for (int y = 0; y < d.Height; y++)
            {
                Tile t = d.Tiles[x, y];
                if (t == Tile.Floor || t == Tile.Corridor)
                    Spawn(floorPrefab, CellToWorld(x, y, 0f));
                else if (t == Tile.Wall)
                    Spawn(wallPrefab, CellToWorld(x, y, 0.5f));
            }
    }

    void PlacePlayer(Dungeon d)
    {
        var c = d.StartRoom.Center;
        Vector3 pos = CellToWorld(c.X, c.Y, 0f);

        // DEĞİŞTİ: NavMeshAgent kendini OnEnable'da NavMesh'e kaydeder. İki kayıt denemesi de
        // başarısız oluyordu: (1) sahne yüklenirken henüz NavMesh yok, (2) BuildNavMesh()
        // sırasında Unity mevcut agent'ları yeniden bağlamayı deniyor ama oyuncu hâlâ
        // (0,0,0)'da, yani boşlukta. Kaydı başarısız agent'ta Warp ve SetDestination
        // sessizce hiçbir şey yapmaz -> oyuncu hiç yürümez.
        // Çözüm: bake bittikten sonra agent'ı kapat, Start odasına taşı, sonra aç.
        player.enabled = false;
        player.transform.position = pos;
        player.enabled = true;

        if (!player.isOnNavMesh)
            Debug.LogError("[PCG] Oyuncu NavMesh'e bağlanamadı. Start odasında NavMesh " +
                           "oluşmamış olabilir; Agent Radius'u kontrol et.", player);

        player.ResetPath();
    }

    /// <summary>
    /// Koridorlar 1 hücre geniş. NavMesh bake'i her duvardan agentRadius kadar tıraşlar,
    /// yani koridorda kalan genişlik cellSize - 2*agentRadius. Sıfıra inerse koridorda
    /// hiç NavMesh oluşmaz ve oyuncu Start odasından çıkamaz — hata da vermez.
    /// </summary>
    void CheckAgentRadius()
    {
        float radius = NavMesh.GetSettingsByID(navSurface.agentTypeID).agentRadius;
        float usable = cellSize - 2f * radius;
        if (usable >= 0.1f) return;

        Debug.LogError("[PCG] Agent Radius (" + radius.ToString("F2") + ") " + cellSize +
                       " birimlik koridor için fazla büyük: kalan genişlik " +
                       usable.ToString("F2") + ". Koridorlarda NavMesh oluşmaz. " +
                       "Window > AI > Navigation > Agents > Humanoid > Radius = " +
                       (cellSize * 0.25f).ToString("F2") + " yap.", this);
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
                    var e = Spawn(enemyPrefab, pos);
                    var npc = e.GetComponent<NPC>();
                    if (npc != null)
                    {
                        npc.gameOverText = gameOverText;
                        npc.detectionRange = 4f + s.Tier;  // derin odalardaki düşman daha uzağı görür
                    }
                    break;
                case SpawnKind.Reward:
                    if (coinPrefab != null) Spawn(coinPrefab, pos + Vector3.up);   // zemin ustu 0.5; oyuncu kapsulunun ortasi ~1.0
                    break;
                case SpawnKind.Exit:
                    if (exitPrefab != null) Spawn(exitPrefab, pos);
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
        // Sıra önemli: önce hiyerarşiden kopar (NavMeshSurface "Children" topluyor),
        // sonra kapat, sonra yok et. Böylece bu frame'deki bake eski geometriyi görmez.
        _root.SetParent(null);
        _root.gameObject.SetActive(false);
        Destroy(_root.gameObject);
        _root = null;
    }

    // Oda grafı: Start yeşil, Boss kırmızı, Treasure sarı; kenarlar = MST + döngüler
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
