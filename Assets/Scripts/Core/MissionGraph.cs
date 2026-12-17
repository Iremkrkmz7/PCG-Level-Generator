using System.Collections.Generic;
using System.Text;

namespace PCG.Core
{
    /// <summary>Görev grafındaki düğüm türü. Oyuncunun o noktada ne yaptığını anlatır.</summary>
    public enum NodeKind { Start, Combat, Key, Treasure, Boss }

    /// <summary>
    /// Kenar türü. Shortcut bir bağlantıdır, bir mekân değil — bu yüzden düğüm değil kenar.
    /// </summary>
    public enum EdgeKind { Normal, Locked, Shortcut }

    public sealed class MissionNode
    {
        public int Id;
        public NodeKind Kind;
        public int KeyId = -1;          // Key düğümü hangi anahtarı taşıyor (-1 = anahtar değil)

        public override string ToString()
        {
            return Kind + (KeyId >= 0 ? "#" + KeyId : "");
        }
    }

    public struct MissionEdge
    {
        public int From, To;
        public EdgeKind Kind;
        public int KeyId;               // Locked kenarı hangi anahtarla açılıyor (-1 = kilitli değil)

        public MissionEdge(int from, int to, EdgeKind kind, int keyId)
        {
            From = from; To = to; Kind = kind; KeyId = keyId;
        }
    }

    /// <summary>
    /// Görev grafı üretim kuralları. Haritayla ilgisi yok, sadece yapı.
    /// [Serializable]: Unity Inspector'da GeneratorConfig'in altında görünsün diye.
    /// </summary>
    [System.Serializable]
    public class MissionConfig
    {
        public int MinCriticalPath = 4;     // Start ve Boss dahil omurga düğüm sayısı
        public int MaxCriticalPath = 7;
        public int LockKeyPairs = 1;
        public int Cycles = 1;
        public int SideBranches = 2;
        public int TreasureCount = 1;
    }

    /// <summary>
    /// Oyuncunun ne yapacağını anlatan soyut graf: Start → savaş → anahtar →
    /// kilitli kapı → boss. Haritadan tamamen bağımsız; koordinat, oda, koridor yok.
    ///
    /// Mevcut üretici önce uzayı kuruyor (odaları at, komşuları bağla), yapı bunun
    /// yan ürünü oluyordu — hazine odası 16 haritanın 6'sında hiç çıkmıyordu.
    /// Burada sıra ters: önce yapı kurulur, sonra haritaya yerleştirilir (Aşama 2.2).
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
        /// Elindeki anahtarlarla nereye gidilebiliyor. Kilitli kenar yalnızca anahtarı
        /// varsa geçilir; diğer kenarlar iki yönlü (oyuncu geri dönebilir).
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
        /// Graf çözülebilir mi: anahtar topla → açılan kapılardan geç → tekrar ara,
        /// yeni anahtar çıkmayana kadar. Sonunda Boss'a varılıyorsa çözülebilir.
        ///
        /// "Anahtar kapıdan önce gelsin" tek başına yetmez: iki kilit varsa ikinci
        /// anahtar birinci kapının ardında olabilir. O da geçerli — ama zincir
        /// sırayla çözülebilmeli. Bu döngü tam olarak onu kontrol ediyor.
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

                if (keys.Count == before) break;      // yeni anahtar çıkmadı, durum sabit
            }

            return BossId >= 0 && seen[BossId];
        }

        public int CountOf(NodeKind kind)
        {
            int n = 0;
            foreach (MissionNode node in Nodes) if (node.Kind == kind) n++;
            return n;
        }

        /// <summary>Debug çıktısı: her düğüm ve ondan çıkan kenarlar.</summary>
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
