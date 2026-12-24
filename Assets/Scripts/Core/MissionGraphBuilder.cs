using System.Collections.Generic;

namespace PCG.Core
{
    /// <summary>
    /// Builds the mission graph (plain C#) in four steps:
    ///   1. Main path     Start → Combat... → Boss chain
    ///   2. Locks         one main path edge is locked, its key hangs on a node BEFORE it
    ///   3. Loops         a shortcut from a later node back to an earlier one
    ///   4. Side branches dead ends; some of them become treasure
    ///
    /// Treasure is guaranteed: it is a node in the graph, and no longer depends on
    /// a suitable dead end happening to be left on the map.
    /// </summary>
    public static class MissionGraphBuilder
    {
        public static MissionGraph Build(MissionConfig cfg, Rng rng)
        {
            var g = new MissionGraph();

            List<int> spine = BuildSpine(g, cfg, rng);
            AddLocks(g, cfg, rng, spine);
            AddCycles(g, cfg, rng, spine);
            AddBranches(g, cfg, rng, spine);

            return g;
        }

        /// <summary>Start → Combat... → Boss. Returns the ids of the main path nodes.</summary>
        static List<int> BuildSpine(MissionGraph g, MissionConfig cfg, Rng rng)
        {
            int min = cfg.MinCriticalPath < 3 ? 3 : cfg.MinCriticalPath;   // Start + middle + Boss
            int max = cfg.MaxCriticalPath < min ? min : cfg.MaxCriticalPath;
            int length = rng.Range(min, max + 1);

            var spine = new List<int>(length);
            spine.Add(g.AddNode(NodeKind.Start).Id);
            for (int i = 1; i < length - 1; i++) spine.Add(g.AddNode(NodeKind.Combat).Id);
            spine.Add(g.AddNode(NodeKind.Boss).Id);

            for (int i = 0; i + 1 < spine.Count; i++) g.AddEdge(spine[i], spine[i + 1]);

            g.StartId = spine[0];
            g.BossId = spine[spine.Count - 1];
            return spine;
        }

        /// <summary>
        /// Locks edges on the main path. If the lock is at main path index g, its key may only
        /// hang on a node with an index below g, so the key can be reached before
        /// the door. Locks are placed left to right so the chain can be solved.
        /// </summary>
        static void AddLocks(MissionGraph g, MissionConfig cfg, Rng rng, List<int> spine)
        {
            // At least one node must come before the door; the last edge leads to Boss and can be locked too
            int usableEdges = spine.Count - 1;
            int pairs = cfg.LockKeyPairs;
            if (pairs > usableEdges - 1) pairs = usableEdges - 1;      // every lock needs something before it
            if (pairs < 0) pairs = 0;

            int gateIndex = 0;
            for (int k = 0; k < pairs; k++)
            {
                // Locks move forward in order: never to the left of the previous one
                int lo = gateIndex + 1;
                int hi = usableEdges - (pairs - k - 1);
                if (lo >= hi) break;

                gateIndex = rng.Range(lo, hi);

                // Lock the edge in place instead of rebuilding the list
                for (int e = 0; e < g.Edges.Count; e++)
                {
                    MissionEdge edge = g.Edges[e];
                    if (edge.From != spine[gateIndex] || edge.To != spine[gateIndex + 1]) continue;
                    g.Edges[e] = new MissionEdge(edge.From, edge.To, EdgeKind.Locked, k);
                    break;
                }

                // Key: on a side branch from a main path node before the door
                int anchor = spine[rng.Range(0, gateIndex + 1)];
                int key = g.AddNode(NodeKind.Key, k).Id;
                g.AddEdge(anchor, key);
            }
        }

        /// <summary>
        /// Shortcut: from a later main path node back to an earlier one. A main route plus a way
        /// back, the pattern Unexplored calls cyclic generation. Makes the map feel less like a tree.
        /// </summary>
        static void AddCycles(MissionGraph g, MissionConfig cfg, Rng rng, List<int> spine)
        {
            for (int c = 0; c < cfg.Cycles; c++)
            {
                if (spine.Count < 4) return;                  // no space for a shortcut

                int to = rng.Range(0, spine.Count - 3);       // the node to connect back to
                int from = rng.Range(to + 2, spine.Count);    // from at least two steps ahead

                // A direct shortcut from Start to Boss would skip the whole mission; use the room before it
                if (to == 0 && from == spine.Count - 1) from--;

                // A shortcut must not go around the locked door: if it crosses the lock, the same key
                // opens it too. It cannot cross two locks, or the first would be pointless.
                int key = -1;
                for (int i = from - 1; i >= to; i--)
                {
                    int gate = GateAt(g, spine, i);
                    if (gate < 0) continue;
                    if (key >= 0) { to = i + 1; break; }
                    key = gate;
                }
                if (from - to < 2) continue;                  // no room left to skip in between

                if (key >= 0) g.AddEdge(spine[from], spine[to], EdgeKind.Locked, key);
                else g.AddEdge(spine[from], spine[to], EdgeKind.Shortcut);
            }
        }

        /// <summary>Key number if main path edge i is locked, otherwise -1.</summary>
        static int GateAt(MissionGraph g, List<int> spine, int i)
        {
            foreach (MissionEdge e in g.Edges)
                if (e.Kind == EdgeKind.Locked && e.From == spine[i] && e.To == spine[i + 1]) return e.KeyId;
            return -1;
        }

        /// <summary>
        /// Side branches: dead ends off the main path. TreasureCount of them become treasure,
        /// the rest combat rooms. The last node is left out so treasure is not too close to Boss.
        /// </summary>
        static void AddBranches(MissionGraph g, MissionConfig cfg, Rng rng, List<int> spine)
        {
            int total = cfg.SideBranches + cfg.TreasureCount;
            int treasureLeft = cfg.TreasureCount;

            for (int i = 0; i < total; i++)
            {
                int anchor = spine[rng.Range(0, spine.Count - 1)];     // no branches on Boss

                NodeKind kind = NodeKind.Combat;
                if (treasureLeft > 0)
                {
                    // If only as many branches as treasures are left, all of them must be treasure
                    bool mustTakeIt = (total - i) <= treasureLeft;
                    if (mustTakeIt || rng.Chance(0.5f)) { kind = NodeKind.Treasure; treasureLeft--; }
                }

                // Treasure should not be right next to Start: the player has to go some way for it
                if (kind == NodeKind.Treasure && anchor == spine[0]) anchor = spine[rng.Range(1, spine.Count - 1)];

                int branch = g.AddNode(kind).Id;
                g.AddEdge(anchor, branch);
            }
        }
    }
}
