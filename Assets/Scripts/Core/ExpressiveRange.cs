using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PCG.Core
{
    /// <summary>Bir haritanın ifade aralığındaki yeri.</summary>
    public struct RangeSample
    {
        public ulong Seed, Hash;
        public int Rooms, Loops;
        public float Linearity;     // Start-Boss yolundaki oda / toplam oda
        public float Difficulty;    // DifficultySearch ile aynı ölçü: yakalanan bot oranı
    }

    /// <summary>
    /// İfade aralığı (expressive range): üretici ne kadar farklı harita verebiliyor?
    /// Her harita iki sayıya indirgenir; sonuç ısı haritası olarak çizilir.
    /// </summary>
    public static class ExpressiveRange
    {
        /// <summary>i. örneğin isteği: vary ise kaydırıcılar rastgele gezer, değilse hep varsayılan ayar.</summary>
        public static GenerationTarget TargetFor(int i, bool vary)
        {
            var target = new GenerationTarget();
            if (!vary) return target;
            Rng rng = new Rng((ulong)i).Fork("expressiveRange");
            target.Difficulty = rng.Range(0, 101) / 100f;
            target.Linearity = rng.Range(0, 101) / 100f;
            target.Rooms = rng.Range(GenerationTarget.MinRooms, GenerationTarget.MaxRooms + 1);
            target.Loops = rng.Range(0, GenerationTarget.MaxLoops + 1);
            return target;
        }

        /// <summary>Tek haritayı üretir, botlara oynatır, ölçer. Aynı girdi hep aynı sonucu verir.</summary>
        public static RangeSample Measure(GeneratorConfig baseConfig, ulong seed, GenerationTarget target)
        {
            GeneratorConfig cfg = baseConfig.ForTarget(target);
            cfg.CaptureSteps = false;
            Dungeon d = new DungeonGenerator(cfg).Generate(seed);
            return new RangeSample
            {
                Seed = seed, Hash = d.ContentHash(), Rooms = d.Rooms.Count, Loops = d.Metrics.LoopCount,
                Linearity = (float)d.Metrics.CriticalPathRooms / d.Rooms.Count,
                Difficulty = (float)DifficultySearch.CountCaught(d, cfg) / System.Math.Max(1, cfg.SearchBots),
            };
        }

        /// <summary>Örnekleri CSV'ye çevirir (nokta ondalık, her bilgisayarda aynı).</summary>
        public static string ToCsv(IEnumerable<RangeSample> samples)
        {
            var sb = new StringBuilder("seed,rooms,loops,linearity,difficulty\n");
            foreach (RangeSample s in samples)
                sb.AppendFormat(CultureInfo.InvariantCulture, "{0},{1},{2},{3:F3},{4:F1}\n", s.Seed, s.Rooms, s.Loops, s.Linearity, s.Difficulty);
            return sb.ToString();
        }
    }
}
