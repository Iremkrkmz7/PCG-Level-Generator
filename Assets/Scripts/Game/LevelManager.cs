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

    /// <summary>Kaydırıcılarla istenen harita; null ise normal 4 seviyelik oyun oynanıyor.</summary>
    public GenerationTarget Custom { get; private set; }

    /// <summary>Oynanan harita aramayla bulunduysa sonucu (istenen / ölçülen zorluk), değilse null.</summary>
    public SearchResult Found { get; private set; }
    /// <summary>Arka planda harita aranıyor; oyun bu sırada duruyor.</summary>
    public bool Searching { get; private set; }
    /// <summary>Aramada şu an denenen aday (1'den başlar).</summary>
    public int SearchTried { get { return searchTried; } }

    private volatile int searchTried, searchId;     // searchId değişince süren arama kendini bırakır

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
        Custom = null;
        RunSeed = SeedFrom(text);
        StartLevel(0);
    }

    /// <summary>Debug UI: rastgele yeni run seed ile koşuyu baştan üretir.</summary>
    public void NewRandomSeed()
    {
        seedText = "";
        Custom = null;
        RunSeed = SeedFrom(null);
        StartLevel(0);
    }

    /// <summary>
    /// Debug UI: kaydırıcılardaki isteğe göre harita üretir. newMap false ise seed aynı kalır,
    /// yani yalnızca değiştirilen ayarın etkisi görülür. Çıkışa varınca aynı ayarla yeni harita
    /// gelir; seed düğmeleri normal oyuna döndürür.
    /// </summary>
    public void BuildCustom(GenerationTarget target, bool newMap)
    {
        Custom = target;
        if (newMap) RunSeed = SeedFrom(null);
        StartLevel(newMap ? 0 : CurrentLevel);
    }

    // Debug tuşları: Time.timeScale = 0 iken de çalışır (Update ölçeklenmez),
    // yani Game Over ekranında da sonraki level'a geçebilirsin.
    void Update()
    {
        if (Input.GetKeyDown(nextLevelKey)) NextLevel();
        else if (Input.GetKeyDown(restartLevelKey)) RestartLevel();
    }

    public void StartLevel(int level)
    {
        StopSearch();
        Found = null;
        if (Custom == null && level >= levelCount) { Win(); return; }
        // Her level'in seed'i run seed'inden türetilir => tüm koşu tekrarlanabilir
        Open(level, Custom != null ? baseConfig.ForTarget(Custom) : baseConfig.ForLevel(level), LevelSeed(level));
    }

    ulong LevelSeed(int level) { return new Rng(RunSeed).Fork("level" + level).NextULong(); }

    void Open(int level, GeneratorConfig config, ulong seed)
    {
        CurrentLevel = level;
        Time.timeScale = 1f;

        keys.Clear();                  // yeni level, yeni kilitler

        // Önceki level'dan kalan yazılar açık kalmasın (tuşla Game Over'dan çıkılabilsin)
        if (winText != null) winText.SetActive(false);
        if (builder != null && builder.gameOverText != null) builder.gameOverText.SetActive(false);

        builder.Build(config, seed);
    }

    /// <summary>
    /// Debug UI: birçok aday harita üretip bota oynatır, ölçülen zorluğu isteğe en yakın olanı
    /// açar (DifficultySearch). Çıkışa varınca aynı istekle yenisi aranır.
    /// </summary>
    public void FindCustom(GenerationTarget target)
    {
        Custom = target;
        RunSeed = SeedFrom(null);
        StartCoroutine(Search(0));
    }

    System.Collections.IEnumerator Search(int level)
    {
        StopSearch();
        int id = searchId;
        GenerationTarget target = Custom;
        ulong seed = LevelSeed(level);
        Searching = true;
        searchTried = 0;
        Time.timeScale = 0f;            // beklerken yakalanmasın

        // Core Unity'ye dokunmuyor, bu yüzden ayrı iş parçacığında çalışabiliyor: ekran donmuyor
        var task = System.Threading.Tasks.Task.Run(() =>
            DifficultySearch.Find(baseConfig, target, seed, i => { if (id == searchId) searchTried = i + 1; return id == searchId; }));
        while (!task.IsCompleted) yield return null;
        if (id != searchId) yield break;                // bu arada başka bir harita istendi

        Searching = false;
        Time.timeScale = 1f;
        if (task.IsFaulted) { Debug.LogException(task.Exception); yield break; }
        if (task.Result == null) { Debug.LogWarning("[PCG] Arama geçerli harita bulamadı"); yield break; }

        Found = task.Result;
        Open(level, Found.Config, Found.Seed);
    }

    void StopSearch() { searchId++; Searching = false; }

    void OnDestroy() { searchId++; }    // oyun kapanınca arka plandaki arama da bitsin

    void NextLevel()
    {
        if (Searching) return;
        if (Found != null) StartCoroutine(Search(CurrentLevel + 1));
        else StartLevel(CurrentLevel + 1);
    }

    public void CoinCollected() { CoinsCollected++; }

    public void ExitReached() { NextLevel(); }

    /// <summary>Aynı seed, aynı harita.</summary>
    public void RestartLevel()
    {
        if (Searching) return;
        if (Found != null) Open(CurrentLevel, Found.Config, Found.Seed);
        else StartLevel(CurrentLevel);
    }

    void Win()
    {
        if (winText != null) winText.SetActive(true);
        Time.timeScale = 0f;
        Debug.Log("[WIN] Tüm leveller tamamlandı! Toplanan ödül: " + CoinsCollected);
    }
}
