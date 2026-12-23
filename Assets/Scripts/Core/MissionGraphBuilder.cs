using System.Collections.Generic;

namespace PCG.Core
{
    /// <summary>
    /// Görev grafını üretir (saf C#). Dört adım:
    ///   1. Omurga     Start → Combat... → Boss zinciri
    ///   2. Kilit      omurgadaki bir kenar kilitlenir, anahtarı ONDAN ÖNCEKİ bir düğüme asılır
    ///   3. Döngü      ileri bir düğümden geriye kestirme
    ///   4. Yan dal    çıkmaz uçlar; bir kısmı hazine olur
    ///
    /// Hazine artık garanti: grafta bir düğüm olarak var, haritada "şans eseri uygun
    /// bir çıkmaz uç kaldıysa" ortaya çıkmıyor.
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

        /// <summary>Start → Combat... → Boss. Dönen liste omurga düğümlerinin id'leri.</summary>
        static List<int> BuildSpine(MissionGraph g, MissionConfig cfg, Rng rng)
        {
            int min = cfg.MinCriticalPath < 3 ? 3 : cfg.MinCriticalPath;   // Start + ara + Boss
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
        /// Omurgadaki kenarları kilitler. Kilit omurga indeksi g ise anahtar yalnızca
        /// indeksi g'den küçük bir düğüme asılabilir — kapıya varmadan anahtara
        /// ulaşılabilsin diye. Kilitler soldan sağa yerleştirilir ki zincir çözülebilsin.
        /// </summary>
        static void AddLocks(MissionGraph g, MissionConfig cfg, Rng rng, List<int> spine)
        {
            // En az bir düğüm kapıdan önce kalmalı; son kenar Boss'a gidiyor, o da kilitlenebilir
            int usableEdges = spine.Count - 1;
            int pairs = cfg.LockKeyPairs;
            if (pairs > usableEdges - 1) pairs = usableEdges - 1;      // her kilide "öncesi" lazım
            if (pairs < 0) pairs = 0;

            int gateIndex = 0;
            for (int k = 0; k < pairs; k++)
            {
                // Kilitler sırayla ilerler: bir öncekinin solunda kalmasın
                int lo = gateIndex + 1;
                int hi = usableEdges - (pairs - k - 1);
                if (lo >= hi) break;

                gateIndex = rng.Range(lo, hi);

                // Kenarı kilitle: listeyi yeniden kurmak yerine yerinde değiştir
                for (int e = 0; e < g.Edges.Count; e++)
                {
                    MissionEdge edge = g.Edges[e];
                    if (edge.From != spine[gateIndex] || edge.To != spine[gateIndex + 1]) continue;
                    g.Edges[e] = new MissionEdge(edge.From, edge.To, EdgeKind.Locked, k);
                    break;
                }

                // Anahtar: kapıdan önceki bir omurga düğümünden çıkan yan dalda
                int anchor = spine[rng.Range(0, gateIndex + 1)];
                int key = g.AddNode(NodeKind.Key, k).Id;
                g.AddEdge(anchor, key);
            }
        }

        /// <summary>
        /// Kestirme: ileri bir omurga düğümünden geriye. Ana yol + dönüş yolu —
        /// Unexplored'un cyclic generation dediği kalıp. Ağaç hissini kırar.
        /// </summary>
        static void AddCycles(MissionGraph g, MissionConfig cfg, Rng rng, List<int> spine)
        {
            for (int c = 0; c < cfg.Cycles; c++)
            {
                if (spine.Count < 4) return;                  // kestirmeye yer yok

                int to = rng.Range(0, spine.Count - 3);       // geriye bağlanacak düğüm
                int from = rng.Range(to + 2, spine.Count);    // en az iki adım ileriden

                // Start'tan Boss'a doğrudan kestirme bütün görevi atlatır; bir önceki odaya bağla
                if (to == 0 && from == spine.Count - 1) from--;

                // Kestirme kilitli kapının etrafından dolaşmasın: kilidi aşıyorsa o da
                // aynı anahtarla açılır. İki kilidi birden aşamaz, ilki boşa düşerdi.
                int key = -1;
                for (int i = from - 1; i >= to; i--)
                {
                    int gate = GateAt(g, spine, i);
                    if (gate < 0) continue;
                    if (key >= 0) { to = i + 1; break; }
                    key = gate;
                }
                if (from - to < 2) continue;                  // arada atlanacak oda kalmadı

                if (key >= 0) g.AddEdge(spine[from], spine[to], EdgeKind.Locked, key);
                else g.AddEdge(spine[from], spine[to], EdgeKind.Shortcut);
            }
        }

        /// <summary>Omurganın i. kenarı kilitliyse anahtar numarası, değilse -1.</summary>
        static int GateAt(MissionGraph g, List<int> spine, int i)
        {
            foreach (MissionEdge e in g.Edges)
                if (e.Kind == EdgeKind.Locked && e.From == spine[i] && e.To == spine[i + 1]) return e.KeyId;
            return -1;
        }

        /// <summary>
        /// Yan dallar: omurgadan çıkan çıkmaz uçlar. TreasureCount kadarı hazine olur,
        /// kalanı savaş odası. Hazine Boss'a çok yakın olmasın diye son düğüm hariç.
        /// </summary>
        static void AddBranches(MissionGraph g, MissionConfig cfg, Rng rng, List<int> spine)
        {
            int total = cfg.SideBranches + cfg.TreasureCount;
            int treasureLeft = cfg.TreasureCount;

            for (int i = 0; i < total; i++)
            {
                int anchor = spine[rng.Range(0, spine.Count - 1)];     // Boss'a dal asma

                NodeKind kind = NodeKind.Combat;
                if (treasureLeft > 0)
                {
                    // Kalan dal sayısı kalan hazine kadarsa hepsi hazine olmalı
                    bool mustTakeIt = (total - i) <= treasureLeft;
                    if (mustTakeIt || rng.Chance(0.5f)) { kind = NodeKind.Treasure; treasureLeft--; }
                }

                // Hazine Start'ın dibinde olmasın: ödül için biraz ilerlemek gereksin
                if (kind == NodeKind.Treasure && anchor == spine[0]) anchor = spine[rng.Range(1, spine.Count - 1)];

                int branch = g.AddNode(kind).Id;
                g.AddEdge(anchor, branch);
            }
        }
    }
}
