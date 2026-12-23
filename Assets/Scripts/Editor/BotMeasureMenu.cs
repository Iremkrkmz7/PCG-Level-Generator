using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// "Simülasyon gerçek oyunla ne kadar tutuyor?" ölçümü: Play'e girer, botu oynatır,
/// tabloyu Screenshots/ altına yazar ve Play'den çıkar.
/// </summary>
public static class BotMeasureMenu
{
    const string Flag = "PCG.BotMeasure";      // Play'e girerken domain yenilenir; niyet burada saklanır
    const string OutFile = "Screenshots/bot-oyunda.md";
    const int Maps = 30;
    const float Speed = 3f;

    static bool? background;                   // ölçümden önceki ayar; Play biterken geri konur

    [MenuItem("Tools/PCG/Botu Oyunda Olc (30 harita)", false, 24)]
    static void Measure()
    {
        SessionState.SetBool(Flag, true);
        EditorApplication.isPlaying = true;
    }

    [MenuItem("Tools/PCG/Botu Oyunda Olc (30 harita)", true)]
    static bool CanMeasure() { return !EditorApplication.isPlayingOrWillChangePlaymode; }

    [InitializeOnLoadMethod]
    static void Hook() { EditorApplication.playModeStateChanged += OnPlayMode; }

    static void OnPlayMode(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.ExitingPlayMode && background.HasValue)
        {
            Application.runInBackground = background.Value;
            background = null;
        }
        if (change != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Flag, false)) return;
        SessionState.EraseBool(Flag);

        BotPlayer bot = Object.FindFirstObjectByType<BotPlayer>();
        if (bot == null)
        {
            Debug.LogError("[PCG] Bot bulunamadı: sahnede LevelManager ve oyuncu olmalı.");
            EditorApplication.isPlaying = false;
            return;
        }

        background = Application.runInBackground;
        Application.runInBackground = true;        // Unity arkadayken de sürsün
        bot.StartCoroutine(bot.CompareWithSimulation(Maps, Speed, (table, finished) =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(OutFile));
            File.WriteAllText(OutFile, table);
            if (!finished) return;
            Debug.Log("[PCG] Oyun ve simülasyon karşılaştırması: " + OutFile + "\n" + table);
            EditorApplication.isPlaying = false;
        }));
    }
}
