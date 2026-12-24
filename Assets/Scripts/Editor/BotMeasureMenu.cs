using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Measures how well the simulation matches the real game: enters Play mode, has the bot
/// play, writes the table to Screenshots/ and leaves Play mode.
/// </summary>
public static class BotMeasureMenu
{
    const string Flag = "PCG.BotMeasure";      // The domain reloads on entering Play mode; the intent is kept here
    const string OutFile = "Screenshots/bot-in-game.md";
    const int Maps = 30;
    const float Speed = 3f;

    static bool? background;                   // the setting before the measurement; restored when Play mode ends

    [MenuItem("Tools/PCG/Measure Bot In Game (30 maps)", false, 24)]
    static void Measure()
    {
        SessionState.SetBool(Flag, true);
        EditorApplication.isPlaying = true;
    }

    [MenuItem("Tools/PCG/Measure Bot In Game (30 maps)", true)]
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
            Debug.LogError("[PCG] Bot not found: the scene needs a LevelManager and a player.");
            EditorApplication.isPlaying = false;
            return;
        }

        background = Application.runInBackground;
        Application.runInBackground = true;        // keep going while Unity is in the background
        bot.StartCoroutine(bot.CompareWithSimulation(Maps, Speed, (table, finished) =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(OutFile));
            File.WriteAllText(OutFile, table);
            if (!finished) return;
            Debug.Log("[PCG] Game versus simulation: " + OutFile + "\n" + table);
            EditorApplication.isPlaying = false;
        }));
    }
}
