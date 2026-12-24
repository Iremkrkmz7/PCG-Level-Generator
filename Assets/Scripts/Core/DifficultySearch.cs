using System;

namespace PCG.Core
{
    /// <summary>The map a search found: the same config and seed make it again.</summary>
    public sealed class SearchResult
    {
        public GeneratorConfig Config;
        public ulong Seed;
        public float Wanted, Measured;      // 0..1
        public int Caught, Bots, Tried;     // Caught of Bots bots were caught; Tried candidates were tested
    }

    /// <summary>
    /// Generate and test: makes many candidates, measures how hard each one is with bots, and
    /// returns the closest to the request. Even with the same settings, maps differ a lot in
    /// difficulty; a slider alone cannot guarantee it, measuring can.
    /// </summary>
    public static class DifficultySearch
    {
        // Candidates move around the requested setting: if results keep landing on one side, try the other too
        private static readonly float[] Around = { 0f, 0.15f, -0.15f, 0.3f, -0.3f };

        /// <summary>
        /// Measured difficulty: how many of cfg.SearchBots bots, from fast to slow, are caught.
        /// One bot could only say "caught / not caught"; different speeds turn that into a scale.
        /// </summary>
        public static int CountCaught(Dungeon d, GeneratorConfig cfg)
        {
            int caught = 0, bots = Math.Max(1, cfg.SearchBots);
            for (int i = 0; i < bots; i++)
            {
                float slow = bots == 1 ? 0f : (float)((float)i / (bots - 1));
                var bot = new BotConfig { PlayerSpeed = (float)(cfg.FastestBot + (float)((cfg.SlowestBot - cfg.FastestBot) * slow)) };
                if (BotSimulator.Play(d, cfg, bot).Outcome == BotOutcome.Caught) caught++;
            }
            return caught;
        }

        /// <summary>
        /// Tries up to cfg.SearchCandidates candidates and stops early on an exact match. The same
        /// input always gives the same map. If onCandidate(tried) returns false, the search is cancelled and returns null.
        /// Does not touch Unity, so it can run in the background.
        /// </summary>
        public static SearchResult Find(GeneratorConfig baseConfig, GenerationTarget target, ulong seed, Func<int, bool> onCandidate = null)
        {
            SearchResult best = null;
            var root = new Rng(seed);
            int candidates = Math.Max(1, baseConfig.SearchCandidates), bots = Math.Max(1, baseConfig.SearchBots);

            for (int i = 0; i < candidates; i++)
            {
                if (onCandidate != null && !onCandidate(i)) return null;

                GeneratorConfig cfg = baseConfig.ForTarget(new GenerationTarget
                {
                    Difficulty = Math.Max(0f, Math.Min(1f, (float)(target.Difficulty + Around[i % Around.Length]))),
                    Rooms = target.Rooms, Loops = target.Loops, Linearity = target.Linearity,
                });
                bool capture = cfg.CaptureSteps;
                cfg.CaptureSteps = false;               // nobody sees the candidates' intermediate steps

                ulong mapSeed = root.Fork("candidate" + i).NextULong();
                Dungeon d = new DungeonGenerator(cfg).Generate(mapSeed);
                if (!d.Validation.IsValid) continue;

                int caught = CountCaught(d, cfg);
                float measured = (float)((float)caught / bots);
                cfg.CaptureSteps = capture;

                if (best == null || Math.Abs(measured - target.Difficulty) < Math.Abs(best.Measured - target.Difficulty))
                    best = new SearchResult { Config = cfg, Seed = mapSeed, Wanted = target.Difficulty, Measured = measured, Caught = caught, Bots = bots };
                best.Tried = i + 1;
                if (Math.Abs(best.Measured - target.Difficulty) <= 0.5f / bots + 0.0001f) break;      // cannot get any closer
            }
            return best;
        }
    }
}

