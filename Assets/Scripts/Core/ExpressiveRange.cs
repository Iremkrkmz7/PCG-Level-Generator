using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PCG.Core
{
    /// <summary>Where one map sits in the expressive range.</summary>
    public struct RangeSample
    {
        public ulong Seed, Hash;
        public int Rooms, Loops;
        public float Linearity;     // rooms on the Start-Boss path / all rooms
        public float Difficulty;    // same measure as DifficultySearch: share of bots caught
    }

    /// <summary>
    /// Expressive range: how different can the generator's maps be?
    /// Each map is reduced to two numbers, and the result is drawn as a heat map.
    /// </summary>
    public static class ExpressiveRange
    {
        /// <summary>The request for sample i: with vary the sliders move at random, otherwise the default settings.</summary>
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

        /// <summary>Generates one map, has the bots play it and measures it. The same input always gives the same result.</summary>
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

        /// <summary>Writes the samples as CSV (decimal point, the same on every computer).</summary>
        public static string ToCsv(IEnumerable<RangeSample> samples)
        {
            var sb = new StringBuilder("seed,rooms,loops,linearity,difficulty\n");
            foreach (RangeSample s in samples)
                sb.AppendFormat(CultureInfo.InvariantCulture, "{0},{1},{2},{3:F3},{4:F1}\n", s.Seed, s.Rooms, s.Loops, s.Linearity, s.Difficulty);
            return sb.ToString();
        }
    }
}
