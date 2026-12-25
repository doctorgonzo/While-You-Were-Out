using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

/// <summary>Animals get out of the road for cars. (Issue 105)</summary>
public class FrightTests
{
    static Oncoming Car(float speed) => new(new(0, 0), 0, new(0, speed)); // heading up the map

    [Test]
    public void OneInFrontOfACarGetsOutToItsOwnSide()
    {
        var right = Fright.WayOut([Car(10)], new(0.5f, 12));
        var left = Fright.WayOut([Car(10)], new(-0.5f, 12));
        Assert.That(right!.Value.X, Is.GreaterThan(0.8f));
        Assert.That(left!.Value.X, Is.LessThan(-0.8f));
        Assert.That(right.Value.Length(), Is.EqualTo(1).Within(1e-4));
    }

    [TestCase(0, 60, 10, TestName = "Still a long way off")]
    [TestCase(6, 10, 10, TestName = "Off to the side of it")]
    [TestCase(0, -8, 10, TestName = "Behind it")]
    [TestCase(0, 4, 0, TestName = "Parked")]
    public void OthersStayWhereTheyAre(float x, float z, float speed) => Assert.That(Fright.WayOut([Car(speed)], new(x, z)), Is.Null);

    [TestCase(6)]
    [TestCase(12)]
    [TestCase(18)]
    public void ABirdIsClearBeforeTheCarGetsThere(float speed)
    {
        const float dt = 1 / 60f;
        Vector2 car = new(0, 0), bird = new(0.1f, 40);
        float up = 0, since = -1;
        Vector2 way = default;
        for (float t = 0; t < 12; t += dt)
        {
            car.Y += speed * dt;
            var now = new Oncoming(car, 0, new(0, speed));
            if (Fright.WayOut([now], bird) is { } out_ && up < 2.5f) (way, since) = (out_, since < 0 ? t : since);
            // The same as Wildlife has them take off.
            if (since >= 0 && t - since > 0.32f)
            {
                bird += way * Math.Min(7, 1 + (t - since) * 5) * dt;
                up += Math.Min(3.2f, (t - since) * 3) * dt;
            }
            Assert.That(now.Covers(bird) && up < 1.5f, Is.False, $"hit at {t:0.00} s, {up:0.0} m up");
        }
        Assert.That(since, Is.GreaterThan(0), "it did notice");
    }

    [Test]
    public void ThereIsNoneWithoutCars() => Assert.That(Fright.WayOut([], new(0, 0)), Is.Null);
}
