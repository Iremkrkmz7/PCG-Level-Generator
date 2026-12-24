using System.Collections.Generic;
using NUnit.Framework;
using PCG.Core;

/// <summary>
/// Acceptance criteria of the generator.
/// Core is plain C#, so these tests do not depend on Unity and run in EditMode
/// within seconds: no need to open a scene or press Play.
///
/// The same checks are in Tools/CoreTests/Program.cs, which is there to look from the
/// console without opening Unity. The tests here are the main source.
/// </summary>
public class DungeonGeneratorTests
{
    /// <summary>The acceptance criterion is measured over this many seeds.</summary>
    private const int BatchSeeds = 1000;

    /// <summary>Each test makes its own generator, so no state carries over between tests.</summary>
    private static Dungeon Generate(ulong seed)
    {
        return new DungeonGenerator(new GeneratorConfig()).Generate(seed);
    }

    /// <summary>
    /// The basic promise of the project: the same seed always gives the same map.
    /// If this test fails, randomness other than Rng has got into the pipeline
    /// (UnityEngine.Random, System.Random, DateTime.Now, looping over an unordered collection...).
    /// </summary>
    [Test]
    public void SameSeed_ProducesIdenticalMap()
    {
        ulong seed = Rng.HashString("ankara");

        Assert.AreEqual(Generate(seed).ContentHash(), Generate(seed).ContentHash(),
            "Same seed gave two different maps: randomness outside Rng.");
    }

    /// <summary>
    /// There is a silly way to pass the determinism test: always make the same map.
    /// This test catches that.
    /// </summary>
    [Test]
    public void DifferentSeeds_ProduceDifferentMaps()
    {
        Assert.AreNotEqual(Generate(Rng.HashString("ankara")).ContentHash(),
                           Generate(Rng.HashString("izmir")).ContentHash(),
            "Different seeds gave the same map: the seed has no effect.");
    }

    /// <summary>
    /// Acceptance criterion: 0 invalid maps in 1000 seeds. Not even one broken map is
    /// accepted; a player who gets that seed could not play the game.
    /// </summary>
    [Test]
    public void ThousandSeeds_AreAllValid()
    {
        int invalid = 0;
        List<string> samples = new List<string>();

        for (ulong s = 1; s <= BatchSeeds; s++)
        {
            Dungeon d = Generate(s);
            if (d.Validation.IsValid) continue;

            invalid++;
            if (samples.Count < 5) samples.Add("seed " + s + ": " + string.Join("; ", d.Validation.Errors));
        }

        Assert.AreEqual(0, invalid,
            BatchSeeds + " seeds, invalid: " + invalid + ". First examples:\n" +
            string.Join("\n", samples));
    }

    /// <summary>
    /// Every map must have a Start and a Boss, in different rooms. If they were the same room,
    /// the critical path would have no length: the player would spawn on the exit.
    /// </summary>
    [Test]
    public void EveryMap_HasDistinctStartAndBoss()
    {
        List<string> bad = new List<string>();

        for (ulong s = 1; s <= BatchSeeds; s++)
        {
            Dungeon d = Generate(s);

            if (d.StartRoomId < 0 || d.BossRoomId < 0)
                bad.Add("seed " + s + ": Start or Boss not assigned (" + d.StartRoomId + "/" + d.BossRoomId + ")");
            else if (d.StartRoomId == d.BossRoomId)
                bad.Add("seed " + s + ": Start and Boss are the same room (" + d.StartRoomId + ")");

            if (bad.Count >= 5) break;
        }

        Assert.IsEmpty(bad, "Maps breaking the Start/Boss rule:\n" + string.Join("\n", bad));
    }
}
