using System;

namespace PCG.Core
{
    /// <summary>Aramanın bulduğu harita: aynı ayar ve seed'le yeniden üretilebilir.</summary>
    public sealed class SearchResult
    {
        public GeneratorConfig Config;
        public ulong Seed;
        public float Wanted, Measured;      // 0..1
        public int Caught, Bots, Tried;     // Bots bottan Caught tanesi yakalandı; Tried aday denendi
    }

    /// <summary>
    /// Üret ve sına (generate-and-test): çok sayıda aday üretir, her birinin zorluğunu botla
    /// ölçer ve isteğe en yakın olanı verir. Aynı ayar için bile haritalar birbirinden çok
    /// farklı zorlukta çıkıyor; kaydırıcı tek başına bunu garanti edemez, ölçüm edebilir.
    /// </summary>
    public static class DifficultySearch
    {
        // Adaylar istenen ayarın çevresinde gezer: ölçüm hep aynı tarafa sapıyorsa öbür yan da denensin
        private static readonly float[] Around = { 0f, 0.15f, -0.15f, 0.3f, -0.3f };

        /// <summary>
        /// Haritanın ölçülen zorluğu: hızlıdan yavaşa cfg.SearchBots bottan kaçı yakalanıyor.
        /// Tek bot yalnızca "yakalandı / yakalanmadı" derdi; farklı hızlar buna derece katıyor.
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
        /// En çok cfg.SearchCandidates aday dener, tam isabette erken durur. Aynı girdiler hep
        /// aynı haritayı verir. onCandidate(denenen) false dönerse arama iptal olur ve null döner.
        /// Unity'ye dokunmaz, arka planda çalıştırılabilir.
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
                cfg.CaptureSteps = false;               // adayların ara adımları kimseye gösterilmiyor

                ulong mapSeed = root.Fork("candidate" + i).NextULong();
                Dungeon d = new DungeonGenerator(cfg).Generate(mapSeed);
                if (!d.Validation.IsValid) continue;

                int caught = CountCaught(d, cfg);
                float measured = (float)((float)caught / bots);
                cfg.CaptureSteps = capture;

                if (best == null || Math.Abs(measured - target.Difficulty) < Math.Abs(best.Measured - target.Difficulty))
                    best = new SearchResult { Config = cfg, Seed = mapSeed, Wanted = target.Difficulty, Measured = measured, Caught = caught, Bots = bots };
                best.Tried = i + 1;
                if (Math.Abs(best.Measured - target.Difficulty) <= 0.5f / bots + 0.0001f) break;      // daha yakını olamaz
            }
            return best;
        }
    }
}

