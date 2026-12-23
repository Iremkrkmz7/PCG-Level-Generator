using NUnit.Framework;
using PCG.Core;

/// <summary>
/// "Aynı seed, aynı harita" yalnızca aynı programda değil, her yerde geçerli olmalı.
/// Beklenen değerler Unity dışında (.NET) hesaplandı; bu test Unity içinde (Mono) da koşar.
///
/// Üretimi BİLEREK değiştirdiysen değerler değişir: hata mesajındaki yeni değeri buraya yaz.
/// Değiştirmediysen ondalıklı bir hesap platforma göre farklı yuvarlanıyordur.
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
