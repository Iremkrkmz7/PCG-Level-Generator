using NUnit.Framework;
using PCG.Core;

/// <summary>
/// "Same seed, same map" must hold everywhere, not just within one program.
/// The expected values were computed outside Unity (.NET); this test also runs inside Unity (Mono).
///
/// If you changed generation ON PURPOSE, the values change: copy the new one from the error message.
/// If you did not, some floating point maths is rounding differently per platform.
/// </summary>
public class CrossPlatformTests
{
    [TestCase(GenerationMode.Classic, 12767169056472976955UL)]
    [TestCase(GenerationMode.MissionGraph, 7956572433560418037UL)]
    public void SameSeeds_GiveTheSameMaps_OnEveryRuntime(GenerationMode mode, ulong expected)
    {
        ulong combined = 0;
        for (int level = 0; level < 4; level += 3)
        {
            var generator = new DungeonGenerator(new GeneratorConfig { Mode = mode }.ForLevel(level));
            for (ulong s = 1; s <= 50; s++) unchecked { combined = combined * 31UL + (ulong)generator.Generate(s).ContentHash(); }
        }
        Assert.AreEqual(expected, combined);
    }
}
