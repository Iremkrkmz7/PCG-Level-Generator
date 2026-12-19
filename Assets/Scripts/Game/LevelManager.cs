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

    [Header("Debug tuşları")]
    [Tooltip("Çıkışa gitmeden sonraki level'a atla")]
    public KeyCode nextLevelKey = KeyCode.N;
    [Tooltip("Bu level'ı aynı seed'le yeniden üret")]
    public KeyCode restartLevelKey = KeyCode.R;

    public int CurrentLevel { get; private set; }
    public ulong RunSeed { get; private set; }
    public int CoinsCollected { get; private set; }

    // Toplanan anahtarlar. Her level'da sıfırlanır: yeni harita, yeni kilitler.
    private readonly System.Collections.Generic.HashSet<int> keys =
        new System.Collections.Generic.HashSet<int>();

    public int KeysCollected { get { return keys.Count; } }
    public bool HasKey(int keyId) { return keys.Contains(keyId); }
    public void CollectKey(int keyId) { keys.Add(keyId); }

    void Awake()
    {
        if (Instance != null) { Destroy(gameObject); return; }
        Instance = this;
    }

    void Start()
    {
        RunSeed = SeedFrom(seedText);
        StartLevel(0);
    }

    /// <summary>
    /// Seed metnini sayıya çevirir. Boş = zamana dayalı rastgele.
    /// Sayı yazılmışsa doğrudan seed olarak kullanılır; böylece panelde görünen
    /// run seed'i kutuya geri yazınca aynı koşu tekrar üretilebilir. Metin ise hash'lenir.
    /// </summary>
    static ulong SeedFrom(string text)
    {
        if (string.IsNullOrEmpty(text)) return (ulong)System.DateTime.Now.Ticks;

        ulong direct;
        if (ulong.TryParse(text, out direct)) return direct;
        return Rng.HashString(text);
    }

    /// <summary>
    /// Debug UI: kutuya yazılan seed'i uygular ve koşuyu BAŞTAN üretir.
    /// Seed run seed'idir, her level onun bir forku; aynı seed'in aynı haritayı
    /// vermesi için aynı level'dan başlamak şart.
    /// </summary>
    public void ApplySeed(string text)
    {
        seedText = text;
        RunSeed = SeedFrom(text);
        StartLevel(0);
    }

    /// <summary>Debug UI: rastgele yeni run seed ile koşuyu baştan üretir.</summary>
    public void NewRandomSeed()
    {
        seedText = "";
        RunSeed = SeedFrom(null);
        StartLevel(0);
    }

    // Debug tuşları: Time.timeScale = 0 iken de çalışır (Update ölçeklenmez),
    // yani Game Over ekranında da sonraki level'a geçebilirsin.
    void Update()
    {
        if (Input.GetKeyDown(nextLevelKey)) StartLevel(CurrentLevel + 1);
        else if (Input.GetKeyDown(restartLevelKey)) RestartLevel();
    }

    public void StartLevel(int level)
    {
        if (level >= levelCount) { Win(); return; }
        CurrentLevel = level;
        Time.timeScale = 1f;

        keys.Clear();                  // yeni level, yeni kilitler

        // Önceki level'dan kalan yazılar açık kalmasın (tuşla Game Over'dan çıkılabilsin)
        if (winText != null) winText.SetActive(false);
        if (builder != null && builder.gameOverText != null) builder.gameOverText.SetActive(false);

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
