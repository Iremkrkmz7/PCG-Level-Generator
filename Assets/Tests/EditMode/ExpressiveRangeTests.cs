using System.Collections.Generic;
using NUnit.Framework;
using PCG.Core;

/// <summary>Üretici gerçekten farklı haritalar veriyor mu?</summary>
public class ExpressiveRangeTests
{
    [Test]
    public void MovingTheSliders_WidensTheRange_AndEveryMapIsDifferent()
    {
        var fixedCells = new HashSet<int>();
        var variedCells = new HashSet<int>();
        var hashes = new HashSet<ulong>();
        for (int i = 1; i <= 80; i++)
        {
            RangeSample same = ExpressiveRange.Measure(new GeneratorConfig(), (ulong)i, ExpressiveRange.TargetFor(i, false));
            RangeSample varied = ExpressiveRange.Measure(new GeneratorConfig(), (ulong)i, ExpressiveRange.TargetFor(i, true));
            fixedCells.Add(Cell(same));
            variedCells.Add(Cell(varied));
            Assert.IsTrue(hashes.Add(same.Hash), "seed " + i + " tekrar eden harita");
        }
        Assert.Greater(variedCells.Count, fixedCells.Count);
    }

    private static int Cell(RangeSample s) { return (int)(s.Linearity * 10f + 0.001f) * 100 + (int)(s.Difficulty * 10f + 0.5f); }
}
