using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>How somebody gets into a van or a police car.</summary>
public sealed class BoardingTests
{
    [Test]
    public void NobodyWalksThroughTheVan()
    {
        int tried = 0;
        for (int seat = 0; seat < 5; seat++)
            for (float x = -5; x <= 5; x += 0.5f)
                for (float z = -5; z <= 5; z += 0.5f)
                {
                    if (Math.Abs(x) < 1.2f && Math.Abs(z) < 2.4f) continue; // in the van already
                    var from = new Vector3(x, 0, z);
                    var way = seat == 4 ? Boarding.Car(from) : Boarding.Van(from, seat);
                    if (way == null) continue;
                    tried++;
                    Assert.That(way.Takes, Is.InRange(Boarding.Slides, Boarding.Farthest / Boarding.Steps + Boarding.Slides + 0.01f));
                    Assert.That(way.At(0).at, Is.EqualTo(from));
                    var was = from;
                    for (float t = 0; t < way.Takes; t += 0.02f)
                    {
                        var (at, _, sliding) = way.At(t);
                        string when = $"seat {seat} from {from}, {t:0.00} s, at {at}";
                        Assert.That(Vector3.Distance(was, at), Is.LessThan(0.15f), when);
                        if (!sliding) Assert.That(Math.Abs(at.X) > 0.9f || Math.Abs(at.Z) > 2, when);
                        was = at;
                    }
                    var seated = way.At(way.Takes).at;
                    Assert.That(seated.Y, Is.GreaterThan(0.3f), "in the seat");
                }
        Assert.That(tried, Is.GreaterThan(800));
    }

    [Test]
    public void FromRightByTheDoorItsAboutHalfASecond([Values(0, 1)] int seat)
    {
        Assert.That(Boarding.Van(new Vector3(seat == 0 ? -1.6f : 1.6f, 0, 1), seat).Takes, Is.InRange(0.4f, 0.7f));
        Assert.That(Boarding.Van(new Vector3(0, 0, 30), seat), Is.Null, "too far off to see them walk it");
    }
}
