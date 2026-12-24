using System.Collections.Generic;
using NUnit.Framework;
using PCG.Core;

/// <summary>Room shapes, room type rules and enemy types.</summary>
public class RoomVarietyTests
{
    private const int Seeds = 300;

    private static IEnumerable<Dungeon> Maps(GenerationMode mode)
    {
        var generator = new DungeonGenerator(new GeneratorConfig { Mode = mode });
        for (ulong s = 1; s <= Seeds; s++) yield return generator.Generate(s);
    }

    /// <summary>Corridors and the validator rely on the centre; no shape may cut it out.</summary>
    [Test]
    public void RoomCenter_IsFloor_ForEveryShapeAndSize()
    {
        foreach (RoomShape shape in System.Enum.GetValues(typeof(RoomShape)))
            for (int w = 5; w <= 20; w++)
                for (int h = 5; h <= 20; h++)
                    Assert.IsTrue(RoomShapes.IsFloor(shape, w, h, w / 2, h / 2), shape + " " + w + "x" + h);
    }

    /// <summary>The shapes are really used: all five must appear on at least one map.</summary>
    [Test]
    public void EveryShape_AppearsInMissionMaps()
    {
        var seen = new HashSet<RoomShape>();
        foreach (Dungeon d in Maps(GenerationMode.MissionGraph))
            foreach (Room r in d.Rooms) seen.Add(r.Shape);
        Assert.AreEqual(System.Enum.GetValues(typeof(RoomShape)).Length, seen.Count);
    }

    /// <summary>
    /// Boss and treasure must not be next to Start. Before the table was added, in MissionGraph
    /// Boss was next to Start on 101 of 500 maps, and treasure on 119.
    /// </summary>
    [TestCase(GenerationMode.Classic)]
    [TestCase(GenerationMode.MissionGraph)]
    public void BossAndTreasure_AreNeverNextToStart(GenerationMode mode)
    {
        foreach (Dungeon d in Maps(mode))
        {
            Assert.IsTrue(d.Validation.IsValid, "seed " + d.Seed);
            foreach (int nb in d.StartRoom.Neighbors)
            {
                Assert.AreNotEqual(RoomType.Boss, d.Rooms[nb].Type, "seed " + d.Seed);
                Assert.AreNotEqual(RoomType.Treasure, d.Rooms[nb].Type, "seed " + d.Seed);
            }
        }
    }

    /// <summary>An enemy must not spawn inside a column, must suit its depth, and must not be visible from Start.</summary>
    [TestCase(GenerationMode.Classic)]
    [TestCase(GenerationMode.MissionGraph)]
    public void Enemies_StandOnFloor_AndRespectTheirType(GenerationMode mode)
    {
        var cfg = new GeneratorConfig();
        var seen = new HashSet<int>();
        foreach (Dungeon d in Maps(mode))
            foreach (SpawnPoint s in d.Spawns)
            {
                if (s.Kind != SpawnKind.Enemy) continue;
                Room room = d.Rooms[s.RoomId];
                EnemyType type = cfg.EnemyTypes[s.TypeIndex];
                seen.Add(s.TypeIndex);

                Assert.IsTrue(room.IsFloorAt(s.Cell.X, s.Cell.Y), "seed " + d.Seed);
                Assert.GreaterOrEqual(room.Depth, type.MinDepth, "seed " + d.Seed);

                Cell start = d.StartRoom.Center;
                float dx = s.Cell.X - start.X, dy = s.Cell.Y - start.Y;
                float sight = cfg.EnemyDetectionBase + s.Tier + type.DetectionBonus;
                Assert.Greater(dx * dx + dy * dy, sight * sight, "seed " + d.Seed + ": an enemy sees the start");
            }
        Assert.AreEqual(cfg.EnemyTypes.Count, seen.Count, "Some enemy type never appears");
    }
}
