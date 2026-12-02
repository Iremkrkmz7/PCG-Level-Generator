using PCG.Core;
using UnityEngine;

/// <summary>
/// Eski LevelGenerator'ın ilerleme kısmı. Sabit LevelData[] yerine
/// seviye arttıkça config'i büyüten/zorlaştıran bir eğri kullanır.
/// </summary>
public class LevelManager : MonoBehaviour
{
    public static LevelManager Instance { get; private set; }

    public DungeonBuilder builder;
    public GameObject winText;

    [Tooltip("Boş bırakılırsa her oyunda rastgele seed")]
    public string seedText = "";
    public int levelCount = 4;
    public GeneratorConfig baseConfig = new GeneratorConfig();

    public int CurrentLevel { get; private set; }
    public ulong RunSeed { get; private set; }
    public int CoinsCollected { get; private set; }

    void Awake()
    {
        if (Instance != null) { Destroy(gameObject); return; }
        Instance = this;
    }

    void Start()
    {
        RunSeed = string.IsNullOrEmpty(seedText)
            ? (ulong)System.DateTime.Now.Ticks
            : Rng.HashString(seedText);
        StartLevel(0);
    }

    public void StartLevel(int level)
    {
        if (level >= levelCount) { Win(); return; }
        CurrentLevel = level;
        Time.timeScale = 1f;

        // Her level'in seed'i run seed'inden türetilir => tüm koşu tekrarlanabilir
        ulong levelSeed = new Rng(RunSeed).Fork("level" + level).NextULong();
        builder.Build(ConfigForLevel(level), levelSeed);
    }

    /// <summary>Zorluk eğrisi: level arttıkça daha çok oda, daha çok düşman, daha az döngü (daha az kaçış yolu).</summary>
    GeneratorConfig ConfigForLevel(int level)
    {
        var c = JsonUtility.FromJson<GeneratorConfig>(JsonUtility.ToJson(baseConfig)); // kopya
        c.MaxRooms += level * 2;
        c.MinRooms += level;
        c.Width += level * 8;
        c.Height += level * 8;
        c.EnemyBase += level * 0.3f;
        c.EnemyPerDifficulty += level * 0.5f;
        c.ExtraEdgeChance = Mathf.Max(0.05f, c.ExtraEdgeChance - level * 0.03f);
        return c;
    }

    public void CoinCollected() { CoinsCollected++; }

    public void ExitReached() { StartLevel(CurrentLevel + 1); }

    public void RestartLevel() { StartLevel(CurrentLevel); }  // aynı seed => aynı harita

    void Win()
    {
        if (winText != null) winText.SetActive(true);
        Time.timeScale = 0f;
        Debug.Log("[WIN] Tüm leveller tamamlandı! Toplanan ödül: " + CoinsCollected);
    }
}
