using System;
using NUnit.Framework;
using PCG.Core;

/// <summary>Does the search really find the requested difficulty?</summary>
public class DifficultySearchTests
{
    [TestCase(0.1f)]
    [TestCase(0.5f)]
    [TestCase(0.9f)]
    public void Find_GetsCloseToTheWantedDifficulty(float wanted)
    {
        var cfg = new GeneratorConfig();
        for (ulong s = 1; s <= 6; s++)
        {
            SearchResult r = DifficultySearch.Find(cfg, new GenerationTarget { Difficulty = wanted, Rooms = 9 }, s);
            Assert.LessOrEqual(Math.Abs(r.Measured - wanted), 0.101f, "seed " + s);
            Assert.LessOrEqual(r.Tried, cfg.SearchCandidates);
        }
    }

    /// <summary>The game makes the map again from Config + Seed; the measured map and the played one must match.</summary>
    [Test]
    public void Result_CanBeRebuilt_AndIsDeterministic()
    {
        var target = new GenerationTarget { Difficulty = 0.4f, Rooms = 12, Loops = 2 };
        SearchResult a = DifficultySearch.Find(new GeneratorConfig(), target, 7), b = DifficultySearch.Find(new GeneratorConfig(), target, 7);
        Assert.AreEqual(a.Seed, b.Seed);
        Assert.AreEqual(a.Measured, b.Measured);

        Dungeon d = new DungeonGenerator(a.Config).Generate(a.Seed);
        Assert.IsTrue(d.Validation.IsValid);
        Assert.AreEqual(12, d.Rooms.Count);
        Assert.AreEqual(a.Caught, DifficultySearch.CountCaught(d, a.Config));
    }

    [Test]
    public void Find_CanBeCancelled()
    {
        int asked = 0;
        Assert.IsNull(DifficultySearch.Find(new GeneratorConfig(), new GenerationTarget { Difficulty = 0.5f }, 1, i => { asked++; return false; }));
        Assert.AreEqual(1, asked);
    }
}
