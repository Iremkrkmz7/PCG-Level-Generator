using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PCG.Core
{
    /// <summary>
    /// Has the bot play many maps made with one set of settings and collects the results.
    /// Answers "is this playable, and how hard is it?" with numbers.
    /// </summary>
    public sealed class BotReport
    {
        private const int SampleSeeds = 5;

        public string Label;
        public int Maps, Invalid, Finished, Caught, Unfinishable;      // Unfinishable: got stuck or ran out of time
        public float MedianSeconds, SlowSeconds;                       // finished runs only; Slow = 90th percentile
        public float TargetCaught = -1f;                               // target share of caught runs; -1: no target
        public float TimesSeen, ChasedShare, Explored;                 // average per run
        /// <summary>The first few seeds where the bot was caught, to open and look at in the game.</summary>
        public readonly List<ulong> CaughtSeeds = new List<ulong>();

        public float FinishedShare { get { return Played == 0 ? 0f : (float)Finished / Played; } }
        public float CaughtShare { get { return Played == 0 ? 0f : (float)Caught / Played; } }
        private int Played { get { return Maps - Invalid; } }

        /// <summary>Generates and plays seeds 1..count. Stops early if onMap returns false.</summary>
        public static BotReport Run(string label, GeneratorConfig gen, BotConfig bot, int count, Func<int, bool> onMap = null)
        {
            var report = new BotReport { Label = label };
            var generator = new DungeonGenerator(gen);
            var seconds = new List<float>();
            float seen = 0f, chased = 0f, total = 0f, explored = 0f;

            for (int i = 1; i <= count; i++)
            {
                if (onMap != null && !onMap(i)) break;
                Dungeon d = generator.Generate((ulong)i);
                report.Maps++;
                if (!d.Validation.IsValid) { report.Invalid++; continue; }

                BotResult r = BotSimulator.Play(d, gen, bot);
                seen += r.TimesSeen;
                chased += r.ChasedSeconds;
                total += r.Seconds;
                explored += r.Explored;

                if (r.Outcome == BotOutcome.Finished) { report.Finished++; seconds.Add(r.Seconds); }
                else if (r.Outcome == BotOutcome.Caught)
                {
                    report.Caught++;
                    if (report.CaughtSeeds.Count < SampleSeeds) report.CaughtSeeds.Add((ulong)i);
                }
                else report.Unfinishable++;
            }

            if (report.Played > 0)
            {
                report.TimesSeen = seen / report.Played;
                report.Explored = explored / report.Played;
                report.ChasedShare = total > 0f ? chased / total : 0f;
            }
            if (seconds.Count > 0)
            {
                seconds.Sort();
                report.MedianSeconds = seconds[seconds.Count / 2];
                report.SlowSeconds = seconds[seconds.Count * 9 / 10];
            }
            return report;
        }

        /// <summary>Writes the reports as a single Markdown table.</summary>
        public static string ToMarkdown(IEnumerable<BotReport> reports)
        {
            var sb = new StringBuilder();
            sb.Append("| Level | Maps | Invalid | Finished | Target caught | Measured caught | Unfinishable | Time (median) | Time (slowest 10%) | Times seen | Time being chased | Rooms visited | Example caught seeds |\n");
            sb.Append("|---|---|---|---|---|---|---|---|---|---|---|---|---|\n");
            foreach (BotReport r in reports)
            {
                var seeds = new List<string>();
                foreach (ulong s in r.CaughtSeeds) seeds.Add(s.ToString());
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "| {0} | {1} | {2} | {3:F1}% | {12} | {4:F1}% | {5} | {6:F1} s | {7:F1} s+ | {8:F1} | {9:F0}% | {10:F0}% | {11} |\n",
                    r.Label, r.Maps, r.Invalid, r.FinishedShare * 100f, r.CaughtShare * 100f, r.Unfinishable, r.MedianSeconds, r.SlowSeconds,
                    r.TimesSeen, r.ChasedShare * 100f, r.Explored * 100f, seeds.Count == 0 ? "-" : string.Join(", ", seeds.ToArray()),
                    r.TargetCaught < 0f ? "-" : string.Format(CultureInfo.InvariantCulture, "{0:F0}%", r.TargetCaught * 100f));
            }
            return sb.ToString();
        }
    }
}
