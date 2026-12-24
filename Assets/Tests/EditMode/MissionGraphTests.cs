using System.Collections.Generic;
using NUnit.Framework;
using PCG.Core;

/// <summary>
/// Görev grafının kabul ölçütleri (docs/PLAN.md, Aşama 2).
/// Graf henüz haritaya yerleştirilmiyor; burada yalnızca yapı denetleniyor.
/// </summary>
public class MissionGraphTests
{
    private const int Seeds = 500;

    private static MissionGraph Build(ulong seed)
    {
        return MissionGraphBuilder.Build(new MissionConfig(), new Rng(seed).Fork("mission"));
    }

    /// <summary>Kilitler yokmuş gibi bakıldığında bile Start'tan Boss'a bir yol olmalı.</summary>
    [Test]
    public void StartAlwaysReachesBoss_WhenAllGatesOpen()
    {
        var bad = new List<string>();
        for (ulong s = 1; s <= Seeds; s++)
        {
            MissionGraph g = Build(s);
            var allKeys = new HashSet<int>();
            for (int k = 0; k < 16; k++) allKeys.Add(k);

            if (!g.Reachable(allKeys)[g.BossId]) bad.Add("seed " + s);
            if (bad.Count >= 5) break;
        }
        Assert.IsEmpty(bad, "No path to the Boss:\n" + string.Join("\n", bad.ToArray()));
    }

    /// <summary>
    /// Asıl kural: anahtar topla, açılan kapıdan geç, tekrar ara. Sonunda Boss'a
    /// varılmalı. "Anahtar kapıdan önce" demek yetmez — zincirin çözülebilmesi lazım.
    /// </summary>
    [Test]
    public void EveryGraph_IsSolvableByProgressiveUnlock()
    {
        var bad = new List<string>();
        for (ulong s = 1; s <= Seeds; s++)
        {
            if (!Build(s).IsSolvable()) bad.Add("seed " + s);
            if (bad.Count >= 5) break;
        }
        Assert.IsEmpty(bad, "Unsolvable graphs:\n" + string.Join("\n", bad.ToArray()));
    }

    /// <summary>Her kilidin anahtarı, o kilit kapalıyken erişilebilir olmalı.</summary>
    [Test]
    public void EveryKey_IsReachableBeforeItsGate()
    {
        var bad = new List<string>();
        for (ulong s = 1; s <= Seeds && bad.Count < 5; s++)
        {
            MissionGraph g = Build(s);

            foreach (MissionEdge e in g.Edges)
            {
                if (e.Kind != EdgeKind.Locked) continue;

                // O kilit dışındaki bütün kapılar açık; bu kapı kapalı
                var keys = new HashSet<int>();
                for (int k = 0; k < 16; k++) if (k != e.KeyId) keys.Add(k);

                bool[] seen = g.Reachable(keys);
                bool found = false;
                for (int i = 0; i < g.Nodes.Count && !found; i++)
                    if (seen[i] && g.Nodes[i].Kind == NodeKind.Key && g.Nodes[i].KeyId == e.KeyId)
                        found = true;

                if (!found) bad.Add("seed " + s + ": key #" + e.KeyId + " is behind its own door");
            }
        }
        Assert.IsEmpty(bad, "Unreachable keys:\n" + string.Join("\n", bad.ToArray()));
    }

    /// <summary>
    /// Hazine garantisi. Mevcut üreticide hazine "uygun çıkmaz uç kaldıysa" çıkıyordu;
    /// 16 haritanın 6'sında hiç yoktu. Grafta düğüm olarak var, yani her zaman var.
    /// </summary>
    [Test]
    public void TreasureCount_IsAlwaysSatisfied()
    {
        var cfg = new MissionConfig();
        var bad = new List<string>();

        for (ulong s = 1; s <= Seeds; s++)
        {
            int found = Build(s).CountOf(NodeKind.Treasure);
            if (found < cfg.TreasureCount) bad.Add("seed " + s + ": " + found + " treasures");
            if (bad.Count >= 5) break;
        }
        Assert.IsEmpty(bad, "Missing treasure:\n" + string.Join("\n", bad.ToArray()));
    }

    /// <summary>
    /// Graf haritaya yerleştirilebiliyor mu: her harita geçerli olmalı ve her
    /// kilitli kenar için haritada bir kapı, her anahtar düğümü için bir anahtar olmalı.
    /// </summary>
    [Test]
    public void MissionGraphMode_ProducesValidDungeons()
    {
        var cfg = new GeneratorConfig { Mode = GenerationMode.MissionGraph };
        var bad = new List<string>();

        for (ulong s = 1; s <= 300 && bad.Count < 5; s++)
        {
            Dungeon d = new DungeonGenerator(cfg).Generate(s);

            if (!d.Validation.IsValid)
            {
                bad.Add("seed " + s + ": " + string.Join("; ", d.Validation.Errors.ToArray()));
                continue;
            }

            int lockedEdges = 0, keyNodes = 0;
            foreach (MissionEdge e in d.Mission.Edges) if (e.Kind == EdgeKind.Locked) lockedEdges++;
            foreach (MissionNode n in d.Mission.Nodes) if (n.Kind == NodeKind.Key) keyNodes++;

            int doors = 0, keys = 0;
            foreach (SpawnPoint sp in d.Spawns)
            {
                if (sp.Kind == SpawnKind.Door) doors++;
                if (sp.Kind == SpawnKind.Key) keys++;
            }

            if (keys != keyNodes) bad.Add("seed " + s + ": " + keyNodes + " key nodes, " + keys + " key spawns");
            if (doors > lockedEdges) bad.Add("seed " + s + ": " + lockedEdges + " locked edges, " + doors + " doors");
        }

        Assert.IsEmpty(bad, "MissionGraph mode:" + System.Environment.NewLine
                            + string.Join(System.Environment.NewLine, bad.ToArray()));
    }

    /// <summary>Aynı seed aynı grafı vermeli — üreticinin geri kalanıyla aynı kural.</summary>
    [Test]
    public void SameSeed_ProducesIdenticalGraph()
    {
        Assert.AreEqual(Build(12345).ToAscii(), Build(12345).ToAscii(),
            "Same seed gave a different graph: randomness outside Rng.");
    }
}
