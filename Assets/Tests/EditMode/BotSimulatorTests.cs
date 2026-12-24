using NUnit.Framework;
using PCG.Core;

/// <summary>
/// Botun kendisi doğru mu? Ölçümlerine güvenmeden önce, sonucu elle bilinen küçük
/// haritalarda denetleniyor; sonra üretilen haritalarda.
/// </summary>
public class BotSimulatorTests
{
    /// <summary>
    /// Yan yana üç oda, aralarında tek hücrelik koridor: [anahtar] - [Start] - [Boss].
    /// Anahtar solda, kapı sağda: bot önce ters yöne gitmek zorunda.
    /// </summary>
    private static Dungeon ThreeRooms(bool door, bool key)
    {
        var d = new Dungeon(27, 9);
        for (int i = 0; i < 3; i++)
        {
            d.Rooms.Add(new Room { Id = i, X = 1 + i * 9, Y = 1, W = 7, H = 7 });
            for (int x = 0; x < 7; x++)
                for (int y = 0; y < 7; y++) d.Tiles[1 + i * 9 + x, 1 + y] = Tile.Floor;
        }
        for (int x = 8; x <= 9; x++) { d.Tiles[x, 4] = Tile.Corridor; d.Tiles[x + 9, 4] = Tile.Corridor; }
        d.StartRoomId = 1;
        d.BossRoomId = 2;
        if (door)
        {
            d.Tiles[17, 4] = Tile.Door;
            d.Spawns.Add(new SpawnPoint { Kind = SpawnKind.Door, Cell = new Cell(17, 4), RoomId = 2, KeyId = 0 });
        }
        if (key) d.Spawns.Add(new SpawnPoint { Kind = SpawnKind.Key, Cell = d.Rooms[0].Center, RoomId = 0, KeyId = 0 });
        return d;
    }

    private static BotResult Play(Dungeon d, GeneratorConfig gen = null)
    {
        return BotSimulator.Play(d, gen ?? new GeneratorConfig(), new BotConfig());
    }

    [Test]
    public void OpenMap_IsWalkedStraight_AtPlayerSpeed()
    {
        BotResult r = Play(ThreeRooms(false, false));
        Assert.AreEqual(BotOutcome.Finished, r.Outcome);
        Assert.AreEqual(9f / 5f, r.Seconds, 0.06f);        // 9 hücre, saniyede 5
    }

    [Test]
    public void LockedDoor_ForcesTheBotToFetchTheKeyFirst()
    {
        BotResult r = Play(ThreeRooms(true, true));
        Assert.AreEqual(BotOutcome.Finished, r.Outcome);
        Assert.AreEqual(1, r.KeysCollected);
        Assert.AreEqual(27f / 5f, r.Seconds, 0.06f);       // 9 sola, 18 sağa
        Assert.AreEqual(1f, r.Explored);
    }

    [Test]
    public void LockedDoor_WithoutKey_IsReportedAsStuck()
    {
        Assert.AreEqual(BotOutcome.Stuck, Play(ThreeRooms(true, false)).Outcome);
    }

    /// <summary>Oyuncudan hızlı bir düşman kaçışa izin vermemeli: yakalanma kuralı çalışıyor.</summary>
    [Test]
    public void FasterEnemy_CatchesTheBot()
    {
        Dungeon d = ThreeRooms(true, true);
        d.Spawns.Add(new SpawnPoint { Kind = SpawnKind.Enemy, Cell = new Cell(4, 6), RoomId = 0, Tier = 1, TypeIndex = 1 });
        Assert.AreEqual(BotOutcome.Caught, Play(d, new GeneratorConfig { EnemySpeed = 12f }).Outcome);
    }

    /// <summary>
    /// Kilit süs olmasın: bot çıkışa varmak için bütün anahtarları toplamak zorunda.
    /// Önceden 500 haritanın 406'sında kapının etrafından ya da yanından geçilebiliyordu.
    /// </summary>
    [TestCase(1)]
    [TestCase(2)]
    public void MissionMaps_CannotBeFinishedWithoutEveryKey(int locks)
    {
        var cfg = new GeneratorConfig { Mode = GenerationMode.MissionGraph };
        cfg.Mission.LockKeyPairs = locks;
        var fearless = new BotConfig { DangerCost = 0f, AttackDelay = 999f };     // ölçülen şey kilit, düşman değil
        var generator = new DungeonGenerator(cfg);
        for (ulong s = 1; s <= 100; s++)
        {
            Dungeon d = generator.Generate(s);
            Assert.IsTrue(d.Validation.IsValid, "seed " + s + ": " + string.Join("; ", d.Validation.Errors.ToArray()));
            int keys = 0;
            foreach (SpawnPoint p in d.Spawns) if (p.Kind == SpawnKind.Key) keys++;

            BotResult r = BotSimulator.Play(d, cfg, fearless);
            Assert.AreEqual(BotOutcome.Finished, r.Outcome, "seed " + s);
            Assert.Greater(keys, 0, "seed " + s);
            Assert.AreEqual(keys, r.KeysCollected, "seed " + s);
        }
    }

    [TestCase(GenerationMode.Classic)]
    [TestCase(GenerationMode.MissionGraph)]
    public void GeneratedMaps_NeverLeaveTheBotStuck_AndReplayIdentically(GenerationMode mode)
    {
        var cfg = new GeneratorConfig { Mode = mode };
        var generator = new DungeonGenerator(cfg);
        for (ulong s = 1; s <= 60; s++)
        {
            Dungeon d = generator.Generate(s);
            BotResult a = Play(d, cfg), b = Play(d, cfg);
            Assert.That(a.Outcome, Is.EqualTo(BotOutcome.Finished).Or.EqualTo(BotOutcome.Caught), "seed " + s);
            Assert.AreEqual(a.Seconds, b.Seconds, "seed " + s);
            CollectionAssert.AreEqual(a.Path, b.Path, "seed " + s);
        }
    }

    /// <summary>Rapor her haritayı tam olarak bir sonuca yazmalı; bitirilemeyen harita olmamalı.</summary>
    [TestCase(0)]
    [TestCase(3)]
    public void Report_AccountsForEveryMap_AndNoneIsUnfinishable(int level)
    {
        GeneratorConfig cfg = new GeneratorConfig { Mode = GenerationMode.MissionGraph }.ForLevel(level);
        BotReport r = BotReport.Run("test", cfg, new BotConfig(), 80);
        Assert.AreEqual(80, r.Maps);
        Assert.AreEqual(r.Maps, r.Invalid + r.Finished + r.Caught + r.Unfinishable);
        Assert.AreEqual(0, r.Invalid);
        Assert.AreEqual(0, r.Unfinishable);
        Assert.Greater(r.MedianSeconds, 0f);
        Assert.GreaterOrEqual(r.SlowSeconds, r.MedianSeconds);
    }

    [Test]
    public void ForLevel_GetsHarder_WithoutTouchingTheBaseConfig()
    {
        var cfg = new GeneratorConfig();
        GeneratorConfig hard = cfg.ForLevel(3);
        Assert.AreEqual(cfg.MaxRooms + 6, hard.MaxRooms);
        Assert.Greater(hard.EnemyPerDifficulty, cfg.EnemyPerDifficulty);
        Assert.Less(hard.ExtraEdgeChance, cfg.ExtraEdgeChance);
        Assert.AreEqual(new GeneratorConfig().MaxRooms, cfg.MaxRooms);
        Assert.AreEqual(new GeneratorConfig().EnemySpeed, cfg.EnemySpeed);
    }

    /// <summary>
    /// Sonraki seviye gerçekten daha tehlikeli olmalı. Eskiden dört seviyede de yakalanma
    /// %12 civarındaydı: harita uzuyor ama zorlaşmıyordu.
    /// </summary>
    [Test]
    public void LaterLevels_CatchTheBotMoreOften()
    {
        var cfg = new GeneratorConfig { Mode = GenerationMode.MissionGraph };
        float first = BotReport.Run("1", cfg.ForLevel(0), new BotConfig(), 200).CaughtShare;
        float last = BotReport.Run("4", cfg.ForLevel(3), new BotConfig(), 200).CaughtShare;
        Assert.Greater(last, first + 0.05f);
    }

    [Test]
    public void EnemySpeed_GrowsEveryLevel_ButPlayerCanAlwaysOutrun()
    {
        var cfg = new GeneratorConfig();
        float previous = 0f;
        for (int level = 0; level < 4; level++)
        {
            GeneratorConfig c = cfg.ForLevel(level);
            Assert.Greater(c.EnemySpeed, previous, "level " + (level + 1));
            foreach (EnemyType t in c.EnemyTypes)
                Assert.Less(c.EnemySpeed * t.SpeedScale, new BotConfig().PlayerSpeed, t.Name);
            previous = c.EnemySpeed;
        }
        Assert.AreEqual(previous, cfg.ForLevel(10).EnemySpeed, "the last speed stays once the list ends");
    }
}
