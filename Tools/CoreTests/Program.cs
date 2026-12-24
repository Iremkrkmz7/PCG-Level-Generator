using System;
using PCG.Core;

class Program
{
    static int Main(string[] args)
    {
        var cfg = new GeneratorConfig();
        var gen = new DungeonGenerator(cfg);
        int fails = 0;

        // 1) Determinism: same seed => same hash
        var a = gen.Generate(Rng.HashString("ankara"));
        var b = gen.Generate(Rng.HashString("ankara"));
        Console.WriteLine("Determinism: " + (a.ContentHash() == b.ContentHash() ? "OK" : "FAIL"));
        if (a.ContentHash() != b.ContentHash()) fails++;

        // 2) Different seed => different map
        var c = gen.Generate(Rng.HashString("izmir"));
        Console.WriteLine("Variety: " + (a.ContentHash() != c.ContentHash() ? "OK" : "FAIL"));

        Console.WriteLine(a.ToAscii());
        Console.WriteLine(a.Metrics);

        // 3) Batch: 1000 seeds, validity + time
        int invalid = 0; double total = 0; int attempts = 0;
        for (ulong s = 1; s <= 1000; s++)
        {
            var d = gen.Generate(s);
            if (!d.Validation.IsValid) { invalid++; if (invalid <= 3) Console.WriteLine("seed " + s + ": " + string.Join("; ", d.Validation.Errors)); }
            total += d.Metrics.GenerationMs; attempts += d.Metrics.Attempts;
        }
        Console.WriteLine("Batch 1000: invalid=" + invalid + " avgMs=" + (total / 1000).ToString("F2") + " avgAttempts=" + (attempts / 1000.0).ToString("F2"));
        return fails + invalid;
    }
}
