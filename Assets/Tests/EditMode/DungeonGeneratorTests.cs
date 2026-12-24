using System.Collections.Generic;
using NUnit.Framework;
using PCG.Core;

/// <summary>
/// Üreticinin kabul ölçütleri (docs/PLAN.md, Aşama 1).
/// Core saf C# olduğu için bu testler Unity'ye bağımlı değildir ve EditMode'da
/// saniyeler içinde koşar — sahne açmaya, Play'e basmaya gerek yok.
///
/// Aynı kontroller Tools/CoreTests/Program.cs içinde de var; o, Unity hiç açmadan
/// konsoldan bakmak için duruyor. Buradaki testler asıl kaynaktır.
/// </summary>
public class DungeonGeneratorTests
{
    /// <summary>Kabul ölçütü bu sayıda seed üzerinden ölçülür.</summary>
    private const int BatchSeeds = 1000;

    /// <summary>Her test kendi üreticisini kurar: testler arasında durum taşınmasın.</summary>
    private static Dungeon Generate(ulong seed)
    {
        return new DungeonGenerator(new GeneratorConfig()).Generate(seed);
    }

    /// <summary>
    /// Projenin temel vaadi: aynı seed her zaman aynı haritayı verir.
    /// Bu test kırmızıya dönerse üretim hattına Rng dışında bir rastgelelik sızmıştır
    /// (UnityEngine.Random, System.Random, DateTime.Now, sırasız koleksiyon gezinmesi...).
    /// </summary>
    [Test]
    public void SameSeed_ProducesIdenticalMap()
    {
        ulong seed = Rng.HashString("ankara");

        Assert.AreEqual(Generate(seed).ContentHash(), Generate(seed).ContentHash(),
            "Same seed gave two different maps: randomness outside Rng.");
    }

    /// <summary>
    /// Determinizm testini geçmenin aptalca bir yolu var: her zaman aynı haritayı üretmek.
    /// Bu test onu yakalar.
    /// </summary>
    [Test]
    public void DifferentSeeds_ProduceDifferentMaps()
    {
        Assert.AreNotEqual(Generate(Rng.HashString("ankara")).ContentHash(),
                           Generate(Rng.HashString("izmir")).ContentHash(),
            "Different seeds gave the same map: the seed has no effect.");
    }

    /// <summary>
    /// Kabul ölçütü: 1000 seed'de geçersiz harita = 0. Tek bir bozuk harita bile
    /// kabul edilmez; oyuncu o seed'e denk gelirse oyun oynanamaz hale gelir.
    /// </summary>
    [Test]
    public void ThousandSeeds_AreAllValid()
    {
        int invalid = 0;
        List<string> samples = new List<string>();

        for (ulong s = 1; s <= BatchSeeds; s++)
        {
            Dungeon d = Generate(s);
            if (d.Validation.IsValid) continue;

            invalid++;
            if (samples.Count < 5) samples.Add("seed " + s + ": " + string.Join("; ", d.Validation.Errors));
        }

        Assert.AreEqual(0, invalid,
            BatchSeeds + " seeds, invalid: " + invalid + ". First examples:\n" +
            string.Join("\n", samples));
    }

    /// <summary>
    /// Her haritada Start ve Boss atanmış ve farklı odalar olmalı. Aynı oda çıkarsa
    /// kritik yol sıfır uzunlukta olur: oyuncu doğduğu yerde çıkışa basar.
    /// </summary>
    [Test]
    public void EveryMap_HasDistinctStartAndBoss()
    {
        List<string> bad = new List<string>();

        for (ulong s = 1; s <= BatchSeeds; s++)
        {
            Dungeon d = Generate(s);

            if (d.StartRoomId < 0 || d.BossRoomId < 0)
                bad.Add("seed " + s + ": Start or Boss not assigned (" + d.StartRoomId + "/" + d.BossRoomId + ")");
            else if (d.StartRoomId == d.BossRoomId)
                bad.Add("seed " + s + ": Start and Boss are the same room (" + d.StartRoomId + ")");

            if (bad.Count >= 5) break;
        }

        Assert.IsEmpty(bad, "Maps breaking the Start/Boss rule:\n" + string.Join("\n", bad));
    }
}
