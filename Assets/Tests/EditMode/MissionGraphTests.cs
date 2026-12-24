using System.Collections.Generic;
using NUnit.Framework;
using PCG.Core;

/// <summary>
/// Acceptance criteria of the mission graph:
/// first its structure, then how it is laid out on the map.
/// </summary>
public class MissionGraphTests
{
    private const int Seeds = 500;

    private static MissionGraph Build(ulong seed)
    {
        return MissionGraphBuilder.Build(new MissionConfig(), new Rng(seed).Fork("mission"));
    }

    /// <summary>Even ignoring locks, there must be a way from Start to Boss.</summary>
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
    /// The main rule: collect a key, go through the door it opens, search again. Boss must be
    /// reachable in the end. "Key before door" is not enough: the chain must be solvable.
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

    /// <summary>Every lock's key must be reachable while that lock is closed.</summary>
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

                // Every door except this lock's is open; this one is closed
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
    /// Treasure is guaranteed. In Classic it only appeared if a suitable dead end was left;
    /// 6 of 16 maps had none. In the graph it is a node, so it is always there.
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
    /// Can the graph be laid out on the map: every map must be valid, with a door
    /// for every locked edge and a key for every key node.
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

    /// <summary>The same seed must give the same graph, as in the rest of the generator.</summary>
    [Test]
    public void SameSeed_ProducesIdenticalGraph()
    {
        Assert.AreEqual(Build(12345).ToAscii(), Build(12345).ToAscii(),
            "Same seed gave a different graph: randomness outside Rng.");
    }
}
