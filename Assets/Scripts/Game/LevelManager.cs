using PCG.Core;
using UnityEngine;

/// <summary>
/// The progression part of the old LevelGenerator. Instead of a fixed LevelData[],
/// a curve makes the config larger and harder as the level rises.
/// </summary>
public class LevelManager : MonoBehaviour
{
    public static LevelManager Instance { get; private set; }

    public DungeonBuilder builder;
    public GameObject winText;

    [Tooltip("Random seed every game if empty")]
    public string seedText = "";
    public int levelCount = 4;
    public GeneratorConfig baseConfig = new GeneratorConfig();

    [Header("Debug keys")]
    [Tooltip("Skip to the next level without reaching the exit")]
    public KeyCode nextLevelKey = KeyCode.N;
    [Tooltip("Rebuild this level with the same seed")]
    public KeyCode restartLevelKey = KeyCode.R;

    public int CurrentLevel { get; private set; }
    public ulong RunSeed { get; private set; }
    public int CoinsCollected { get; private set; }

    /// <summary>The map requested with the sliders; null means the normal 4 level game.</summary>
    public GenerationTarget Custom { get; private set; }

    /// <summary>Result of the search that found this map (requested / measured difficulty), or null.</summary>
    public SearchResult Found { get; private set; }
    /// <summary>A map is being searched for in the background; the game is paused meanwhile.</summary>
    public bool Searching { get; private set; }
    /// <summary>The candidate being tried now (starting from 1).</summary>
    public int SearchTried { get { return searchTried; } }

    private volatile int searchTried, searchId;     // a running search gives up when searchId changes

    // Keys picked up. Reset on every level: new map, new locks.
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
    /// Turns the seed text into a number. Empty = random, based on the time.
    /// A number is used directly as the seed, so typing the run seed shown in the panel
    /// back into the box repeats the same run. Text is hashed.
    /// </summary>
    static ulong SeedFrom(string text)
    {
        if (string.IsNullOrEmpty(text)) return (ulong)System.DateTime.Now.Ticks;

        ulong direct;
        if (ulong.TryParse(text, out direct)) return direct;
        return Rng.HashString(text);
    }

    /// <summary>
    /// Debug UI: applies the seed in the box and starts the run FROM THE BEGINNING.
    /// It is the run seed and each level is a fork of it; to get the same map from the
    /// same seed, the run must start from the same level.
    /// </summary>
    public void ApplySeed(string text)
    {
        seedText = text;
        Custom = null;
        RunSeed = SeedFrom(text);
        StartLevel(0);
    }

    /// <summary>Debug UI: starts the run again with a new random run seed.</summary>
    public void NewRandomSeed()
    {
        seedText = "";
        Custom = null;
        RunSeed = SeedFrom(null);
        StartLevel(0);
    }

    /// <summary>
    /// Debug UI: generates a map from the sliders. If newMap is false the seed stays the same,
    /// so only the effect of the changed setting shows. Reaching the exit gives a new map with
    /// the same settings; the seed buttons return to the normal game.
    /// </summary>
    public void BuildCustom(GenerationTarget target, bool newMap)
    {
        Custom = target;
        if (newMap) RunSeed = SeedFrom(null);
        StartLevel(newMap ? 0 : CurrentLevel);
    }

    // Debug keys: they also work while Time.timeScale = 0 (Update is not scaled),
    // so you can go to the next level from the Game Over screen too.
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
        // Each level's seed is derived from the run seed => the whole run can be repeated
        Open(level, Custom != null ? baseConfig.ForTarget(Custom) : baseConfig.ForLevel(level), LevelSeed(level));
    }

    ulong LevelSeed(int level) { return new Rng(RunSeed).Fork("level" + level).NextULong(); }

    void Open(int level, GeneratorConfig config, ulong seed)
    {
        CurrentLevel = level;
        Time.timeScale = 1f;

        keys.Clear();                  // new level, new locks

        // Hide texts left from the previous level (a key can take you out of Game Over)
        if (winText != null) winText.SetActive(false);
        if (builder != null && builder.gameOverText != null) builder.gameOverText.SetActive(false);

        builder.Build(config, seed);
    }

    /// <summary>
    /// Debug UI: generates many candidates, has bots play them, and opens the one whose measured
    /// difficulty is closest to the request (DifficultySearch). At the exit it searches again.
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
        Time.timeScale = 0f;            // do not get caught while waiting

        // Core does not touch Unity, so it can run on another thread and the screen does not freeze
        var task = System.Threading.Tasks.Task.Run(() =>
            DifficultySearch.Find(baseConfig, target, seed, i => { if (id == searchId) searchTried = i + 1; return id == searchId; }));
        while (!task.IsCompleted) yield return null;
        if (id != searchId) yield break;                // another map was requested meanwhile

        Searching = false;
        Time.timeScale = 1f;
        if (task.IsFaulted) { Debug.LogException(task.Exception); yield break; }
        if (task.Result == null) { Debug.LogWarning("[PCG] The search found no valid map"); yield break; }

        Found = task.Result;
        Open(level, Found.Config, Found.Seed);
    }

    void StopSearch() { searchId++; Searching = false; }

    void OnDestroy() { searchId++; }    // end the background search when the game closes

    void NextLevel()
    {
        if (Searching) return;
        if (Found != null) StartCoroutine(Search(CurrentLevel + 1));
        else StartLevel(CurrentLevel + 1);
    }

    public void CoinCollected() { CoinsCollected++; }

    public void ExitReached() { NextLevel(); }

    /// <summary>Same seed, same map.</summary>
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
        Debug.Log("[WIN] All levels completed! Rewards: " + CoinsCollected);
    }
}
