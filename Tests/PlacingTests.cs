using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

/// <summary>Things set down beside each other, and on the ground. (Issues 99, 100, and 109)</summary>
public class PlacingTests
{
    [Test]
    public void DigitsNeverRunIntoEachOther()
    {
        // House 102, as wide as the models are.
        float[] widths = [0.1f, 0.168f, 0.168f];
        var at = Placing.InARow(widths, 0.035f);
        for (int i = 1; i < at.Length; i++) Assert.That(at[i] - widths[i] / 2 - (at[i - 1] + widths[i - 1] / 2), Is.EqualTo(0.035f).Within(1e-5));
        Assert.That(at[0] - widths[0] / 2, Is.EqualTo(-(at[2] + widths[2] / 2)).Within(1e-5), "in the middle");
        Assert.That(Placing.InARow([], 1), Is.Empty);
        Assert.That(Placing.InARow([2], 1), Is.EqualTo(new[] { 0f }));
    }

    [TestCase(0, -1, 0.9f)]
    [TestCase(0, -1, -0.9f)]
    [TestCase(1, 0, 0.9f)]
    [TestCase(-1, 0, 0.5f)]
    public void ABarricadeGoesAroundTheMailbox(float x, float z, float beside)
    {
        Vector2 outward = new(x, z), along = new(z, -x), at = new(5, 5), half = new(1, 0.33f);
        var box = at + along * beside + outward * 0.1f;
        var clear = Placing.ClearOf(at, outward, half, box, 0.4f);
        Assert.That(Math.Abs(Vector2.Dot(box - clear, along)), Is.EqualTo(1.4f).Within(1e-4), "clear of it");
        Assert.That(Vector2.Dot(clear - at, outward), Is.EqualTo(0).Within(1e-4), "and as far out as it was");
        Assert.That(Vector2.Distance(clear, at), Is.LessThan(1), "and still across the walk");
    }

    [Test]
    public void NothingInTheWayMovesNothing()
    {
        Vector2 at = new(5, 5), half = new(1, 0.33f);
        Assert.That(Placing.ClearOf(at, new(0, -1), half, new(7, 5), 0.4f), Is.EqualTo(at));
        Assert.That(Placing.ClearOf(at, new(0, -1), half, new(5.5f, 3), 0.4f), Is.EqualTo(at));
    }

    [TestCase(1)]
    [TestCase(-1)]
    public void ABikeLiesOnTheGroundWhicheverWayItWasMade(int side)
    {
        // Held up at one end, the way the model is: a pedal's touching, and both of the wheels are in the air.
        Vector3[] bike = [new(side * 0.36f, 0, 0.3f), new(side * -0.37f, 0.23f, 0.4f), new(side * -0.37f, 0.23f, -0.4f), new(0, 0.3f, 0), new(side * 0.2f, 0.45f, 0)];
        var (tip, low) = Placing.AtRest(bike);
        float turn = tip * MathF.PI / 180;
        var after = bike.Select(c => c.X * MathF.Sin(turn) + c.Y * MathF.Cos(turn) - low).ToArray();
        Assert.That(after.Min(), Is.EqualTo(0).Within(1e-4), "none of it's under the ground");
        Assert.That(after[0], Is.LessThan(0.01f));
        Assert.That(after[1], Is.LessThan(0.01f), "the wheels are down too");
        Assert.That(after[2], Is.LessThan(0.01f));
    }
}
