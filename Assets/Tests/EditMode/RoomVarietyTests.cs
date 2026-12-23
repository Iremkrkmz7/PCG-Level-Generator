using System.Collections.Generic;
using NUnit.Framework;
using PCG.Core;

/// <summary>Aşama 2.4: oda şekilleri, oda tipi kuralları ve düşman çeşitleri.</summary>
public class RoomVarietyTests
{
    private const int Seeds = 300;

    private static IEnumerable<Dungeon> Maps(GenerationMode mode)
    {
        var generator = new DungeonGenerator(new GeneratorConfig { Mode = mode });
        for (ulong s = 1; s <= Seeds; s++) yield return generator.Generate(s);
    }

    /// <summary>Koridorlar ve doğrulayıcı merkeze güveniyor; hiçbir şekil onu kesmemeli.</summary>
    [Test]
    public void RoomCenter_IsFloor_ForEveryShapeAndSize()
    {
        foreach (RoomShape shape in System.Enum.GetValues(typeof(RoomShape)))
            for (int w = 5; w <= 20; w++)
                for (int h = 5; h <= 20; h++)
                    Assert.IsTrue(RoomShapes.IsFloor(shape, w, h, w / 2, h / 2), shape + " " + w + "x" + h);
    }

    /// <summary>Şekiller gerçekten kullanılıyor: beşi de en az bir haritada çıkmalı.</summary>
    [Test]
    public void EveryShape_AppearsInMissionMaps()
    {
        var seen = new HashSet<RoomShape>();
        foreach (Dungeon d in Maps(GenerationMode.MissionGraph))
            foreach (Room r in d.Rooms) seen.Add(r.Shape);
        Assert.AreEqual(System.Enum.GetValues(typeof(RoomShape)).Length, seen.Count);
    }

    /// <summary>
    /// Boss ve hazine Start'a komşu olmamalı. Tablo eklenmeden önce MissionGraph'ta
    /// 500 haritanın 101'inde Boss, 119'unda hazine Start'ın yanındaydı.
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

    /// <summary>Düşman sütunun içinde doğmamalı, tipi derinliğine uymalı, Start'tan görünmemeli.</summary>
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
                Assert.Greater(dx * dx + dy * dy, sight * sight, "seed " + d.Seed + ": düşman başlangıcı görüyor");
            }
        Assert.AreEqual(cfg.EnemyTypes.Count, seen.Count, "Hiç çıkmayan düşman tipi var");
    }
}
