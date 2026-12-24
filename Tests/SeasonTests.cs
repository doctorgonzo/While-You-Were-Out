using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Christmas on the houses we keep.</summary>
public sealed class SeasonTests
{
    [Test]
    public void ItsUpForDecemberAndNewYearsDay()
    {
        foreach (var day in new[] { "2026-12-01", "2026-12-25", "2027-01-01T23:59" }) Assert.That(Season.IsChristmas(DateTime.Parse(day)), day);
        foreach (var day in new[] { "2026-11-30T23:59", "2027-01-02", "2027-07-04" }) Assert.That(Season.IsChristmas(DateTime.Parse(day)), Is.False, day);
    }

    [Test]
    public void MostPeopleDoSomethingAndTheresPlentyOfBothKinds()
    {
        var all = Enumerable.Range(0, 1000).Select(l => Season.Of(l, 2026)).ToList();
        Assert.That(all.Count(s => s.Any), Is.InRange(740, 860));
        foreach (var piece in Season.Nice.Concat(Season.Naughty)) Assert.That(all.Count(s => s.Lawn?.Model == piece.Model), Is.GreaterThan(25), piece.Model);
        Assert.That(Season.Of(7, 2026), Is.EqualTo(Season.Of(7, 2026)), "it's the same for everybody who walks by");
        Assert.That(Enumerable.Range(0, 50).Count(l => Season.Of(l, 2026).Equals(Season.Of(l, 2027))), Is.LessThan(30));
    }

    [Test]
    public void NothingOnALawnIsInsideAnythingElse()
    {
        var yard = new[] { (1.2f, -0.9f, 0.6f), (2.4f, -1.1f, 0.6f), (14.5f, -1.5f, 0.5f) };
        foreach (var piece in Season.Nice.Concat(Season.Naughty))
            for (float door = 1.5f; door < 15; door++)
            {
                var taken = yard.Append((door, -1.55f, 0.75f)).ToList();
                var spot = Season.RoomFor(piece, taken);
                Assert.That(spot, Is.Not.Null, $"{piece.Model} with the door at {door}");
                foreach (var (x, _, room) in taken) Assert.That(Math.Abs(spot!.Value.x - x), Is.GreaterThan(piece.Half + room), $"{piece.Model} with the door at {door}");
            }
        var behind = Season.RoomFor(Season.Nice[1], Enumerable.Range(0, 17).Select(x => ((float)x, -2f, 0.45f)).ToList());
        Assert.That(behind!.Value.z, Is.GreaterThan(-1.2f), "in the yard, and not in the fence");
        Assert.That(Season.RoomFor(Season.Nice[0], Enumerable.Range(0, 17).Select(x => ((float)x, 0f, 3f)).ToList()), Is.Null, "a yard that's full stays as it is");
    }
}
