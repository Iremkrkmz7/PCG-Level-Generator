using System.Linq;
using NUnit.Framework;
using PCG.Core;

/// <summary>Do the sliders really do what they say?</summary>
public class GenerationTargetTests
{
    [TestCase(6, 0, 0f)]
    [TestCase(10, 1, 0.5f)]
    [TestCase(14, 3, 1f)]
    [TestCase(18, 2, 0f)]
    public void RoomCount_IsExact_AndMapsAreValid(int rooms, int loops, float linearity)
    {
        var target = new GenerationTarget { Rooms = rooms, Loops = loops, Linearity = linearity };
        var generator = new DungeonGenerator(new GeneratorConfig().ForTarget(target));
        for (ulong s = 1; s <= 100; s++)
        {
            Dungeon d = generator.Generate(s);
            Assert.IsTrue(d.Validation.IsValid, "seed " + s + ": " + string.Join(", ", d.Validation.Errors));
            Assert.AreEqual(rooms, d.Rooms.Count, "seed " + s);
            Assert.LessOrEqual(d.Metrics.LoopCount, loops, "seed " + s);
        }
    }

    /// <summary>The promise of the "Apply to this map" button: difficulty does not change rooms or corridors.</summary>
    [Test]
    public void Difficulty_ChangesEnemies_NotTheMap()
    {
        GeneratorConfig easyCfg = new GeneratorConfig().ForTarget(new GenerationTarget { Difficulty = 0f });
        GeneratorConfig hardCfg = new GeneratorConfig().ForTarget(new GenerationTarget { Difficulty = 1f });
        Assert.Greater(hardCfg.EnemySpeed, easyCfg.EnemySpeed);

        int easyEnemies = 0, hardEnemies = 0;
        for (ulong s = 1; s <= 100; s++)
        {
            Dungeon easy = new DungeonGenerator(easyCfg).Generate(s), hard = new DungeonGenerator(hardCfg).Generate(s);
            CollectionAssert.AreEqual(easy.Tiles, hard.Tiles, "seed " + s);
            easyEnemies += easy.Spawns.Count(x => x.Kind == SpawnKind.Enemy);
            hardEnemies += hard.Spawns.Count(x => x.Kind == SpawnKind.Enemy);
        }
        Assert.Greater(hardEnemies, easyEnemies);
    }

    [Test]
    public void Linearity_MakesTheMainPathLonger()
    {
        Assert.Greater(AverageCriticalPath(1f), AverageCriticalPath(0f) + 1.0);
    }

    [Test]
    public void EnemiesStaySlowerThanThePlayer_AndBaseConfigIsUntouched()
    {
        var cfg = new GeneratorConfig();
        GeneratorConfig hard = cfg.ForTarget(new GenerationTarget { Difficulty = 5f, Rooms = 99, Loops = 9, Linearity = 5f });
        foreach (EnemyType t in hard.EnemyTypes) Assert.Less(hard.EnemySpeed * t.SpeedScale, new BotConfig().PlayerSpeed, t.Name);
        Assert.AreEqual(GenerationTarget.MaxRooms, hard.MaxRooms, "out of range requests are clamped");
        Assert.AreEqual(new MissionConfig().SideBranches, cfg.Mission.SideBranches);
        Assert.AreEqual(new GeneratorConfig().EnemySpeed, cfg.EnemySpeed);
    }

    static double AverageCriticalPath(float linearity)
    {
        var generator = new DungeonGenerator(new GeneratorConfig().ForTarget(new GenerationTarget { Linearity = linearity }));
        double sum = 0;
        for (ulong s = 1; s <= 100; s++) sum += generator.Generate(s).Metrics.CriticalPathRooms;
        return sum / 100;
    }
}
