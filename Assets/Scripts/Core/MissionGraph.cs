using System.Collections.Generic;
using System.Text;

namespace PCG.Core
{
    /// <summary>Node type in the mission graph. Says what the player does at that point.</summary>
    public enum NodeKind { Start, Combat, Key, Treasure, Boss }

    /// <summary>
    /// Edge type. A shortcut is a connection, not a place, so it is an edge and not a node.
    /// </summary>
    public enum EdgeKind { Normal, Locked, Shortcut }

    public sealed class MissionNode
    {
        public int Id;
        public NodeKind Kind;
        public int KeyId = -1;          // which key this Key node holds (-1 = not a key)

        public override string ToString()
        {
            return Kind + (KeyId >= 0 ? "#" + KeyId : "");
        }
    }

    public struct MissionEdge
    {
        public int From, To;
        public EdgeKind Kind;
        public int KeyId;               // which key opens this Locked edge (-1 = not locked)

        public MissionEdge(int from, int to, EdgeKind kind, int keyId)
        {
            From = from; To = to; Kind = kind; KeyId = keyId;
        }
    }

    /// <summary>
    /// Rules for making the mission graph. Only structure, nothing about the map.
    /// [Serializable]: so it shows under GeneratorConfig in the Unity Inspector.
    /// </summary>
    [System.Serializable]
    public class MissionConfig
    {
        public int MinCriticalPath = 4;     // number of main path nodes, including Start and Boss
        public int MaxCriticalPath = 7;
        public int LockKeyPairs = 1;
        public int Cycles = 1;
        public int SideBranches = 2;
        public int TreasureCount = 1;
    }

    /// <summary>
    /// Abstract graph of what the player will do: Start → combat → key →
    /// locked door → boss. Independent of the map: no coordinates, rooms or corridors.
    ///
    /// Classic mode builds the space first (scatter rooms, connect neighbours) and structure
    /// is a side effect: 6 of 16 maps had no treasure room at all.
    /// Here the order is reversed: structure first, then it is laid out on the map.
    /// </summary>
    public sealed class MissionGraph
    {
        public readonly List<MissionNode> Nodes = new List<MissionNode>();
        public readonly List<MissionEdge> Edges = new List<MissionEdge>();
        public int StartId = -1, BossId = -1;

        public MissionNode AddNode(NodeKind kind, int keyId = -1)
        {
            var n = new MissionNode { Id = Nodes.Count, Kind = kind, KeyId = keyId };
            Nodes.Add(n);
            return n;
        }

        public void AddEdge(int from, int to, EdgeKind kind = EdgeKind.Normal, int keyId = -1)
        {
            Edges.Add(new MissionEdge(from, to, kind, keyId));
        }

        /// <summary>
        /// Where the player can get with the keys in hand. A locked edge needs its key;
        /// other edges work both ways (the player can go back).
        /// </summary>
        public bool[] Reachable(HashSet<int> keys)
        {
            var seen = new bool[Nodes.Count];
            if (StartId < 0) return seen;

            var stack = new Stack<int>();
            seen[StartId] = true;
            stack.Push(StartId);

            while (stack.Count > 0)
            {
                int cur = stack.Pop();
                foreach (MissionEdge e in Edges)
                {
                    if (e.Kind == EdgeKind.Locked && !keys.Contains(e.KeyId)) continue;

                    int next = e.From == cur ? e.To : (e.To == cur ? e.From : -1);
                    if (next < 0 || seen[next]) continue;

                    seen[next] = true;
                    stack.Push(next);
                }
            }
            return seen;
        }

        /// <summary>
        /// Can the graph be solved? Collect keys → go through the doors they open → search again,
        /// until no new key turns up. If Boss is reachable in the end, it can.
        ///
        /// "The key comes before its door" is not enough: with two locks, the second key may
        /// be behind the first door. That is fine too, but the chain must be solvable
        /// in order. This loop checks exactly that.
        /// </summary>
        public bool IsSolvable()
        {
            var keys = new HashSet<int>();
            bool[] seen;

            while (true)
            {
                seen = Reachable(keys);

                int before = keys.Count;
                for (int i = 0; i < Nodes.Count; i++)
                    if (seen[i] && Nodes[i].Kind == NodeKind.Key && Nodes[i].KeyId >= 0)
                        keys.Add(Nodes[i].KeyId);

                if (keys.Count == before) break;      // no new key, nothing changes any more
            }

            return BossId >= 0 && seen[BossId];
        }

        public int CountOf(NodeKind kind)
        {
            int n = 0;
            foreach (MissionNode node in Nodes) if (node.Kind == kind) n++;
            return n;
        }

        /// <summary>Debug output: every node and the edges leaving it.</summary>
        public string ToAscii()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < Nodes.Count; i++)
            {
                sb.Append('[').Append(i).Append("] ").Append(Nodes[i]).Append('\n');

                foreach (MissionEdge e in Edges)
                {
                    if (e.From != i) continue;

                    string arrow = e.Kind == EdgeKind.Locked ? "-LOCKED#" + e.KeyId + "->"
                                 : e.Kind == EdgeKind.Shortcut ? "-SHORTCUT->"
                                 : "->";
                    sb.Append("      ").Append(arrow).Append(" [").Append(e.To).Append("] ")
                      .Append(Nodes[e.To]).Append('\n');
                }
            }
            return sb.ToString();
        }
    }
}
