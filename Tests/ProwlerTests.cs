using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Krampus on the street.</summary>
public sealed class ProwlerTests
{
    static readonly DateTime Night = new(2026, 12, 23, 0, 0, 0, DateTimeKind.Utc);

    static IEnumerable<(DateTime at, List<Prowl> all)> ADay(DateTime from, int perSide = 32) =>
        Enumerable.Range(0, 24 * 60 * 6).Select(i => from.AddSeconds(i * 10)).Select(t => (t, Prowler.At(t, perSide).ToList()));

    static bool IsOut(Prowl p) => p.Into < p.Lasts + Prowler.Far / Prowler.Runs + 1;

    [Test]
    public void HesOnlyOutOnDecemberNightsAndThereIsOnlyOneOfHim()
    {
        int seen = 0;
        foreach (var (at, all) in ADay(Night))
        {
            var here = all.Where(IsOut).ToList();
            Assert.That(here, Has.Count.LessThan(2), $"{at}");
            if (here.Count == 0) continue;
            seen++;
            if (here[0].Into < here[0].Lasts) Assert.That(Patrols.IsDark(TownClock.HourAt(at)), $"{at}");
        }
        Assert.That(seen, Is.InRange(1000, 3000), "out for some of each night, and not all of it");
        Assert.That(ADay(new DateTime(2026, 11, 20, 0, 0, 0, DateTimeKind.Utc)).All(t => t.all.Count == 0));
        Assert.That(ADay(new DateTime(2027, 1, 10, 0, 0, 0, DateTimeKind.Utc)).All(t => t.all.Count == 0));
    }

    [Test]
    public void EverybodySeesTheSameAndHeTurnsUpAllOver()
    {
        var spots = ADay(Night).SelectMany(t => t.all).GroupBy(p => p.Id).Select(g => g.First().Lot).ToList();
        Assert.That(spots.Distinct().Count(), Is.GreaterThan(25));
        var at = Night.AddMinutes(1.3);
        Assert.That(Prowler.At(at, 32), Is.EqualTo(Prowler.At(at, 32)));
    }

    [TestCase(8), TestCase(32), TestCase(64)]
    public void HeWalksInUnderTheLightAndGetsOutTheBack(int perSide)
    {
        var good = Enumerable.Range(0, perSide * 2).Where(Prowler.HasWayOut).ToList();
        TestContext.Out.WriteLine($"{good.Count} of {perSide * 2}, not {string.Join(" ", Enumerable.Range(0, perSide * 2).Except(good))}");
        Assert.That(good, Has.Count.GreaterThan(perSide));
        foreach (int lot in good)
        {
            var (_, left) = Road.From(Prowler.At(lot, 0).X, Prowler.At(lot, 0).Y);
            Assert.That(MathF.Abs(left), Is.InRange(Road.Half + 0.3f, Road.Edge), "on the sidewalk");
            for (float far = 0; far < Prowler.Far; far += 0.5f)
                Assert.That(System.Numerics.Vector2.Distance(Prowler.At(lot, far), Prowler.At(lot, far + 0.5f)), Is.LessThan(0.51f), "he never jumps from one place to another");
        }
        Assert.That(Prowler.Coming(0), Is.EqualTo(Prowler.Far));
        Assert.That(Prowler.Coming(60), Is.Zero, "he's there well before he has to go");
    }
}
