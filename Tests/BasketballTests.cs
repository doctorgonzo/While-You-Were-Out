using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>The ball on the court, and what the server lets people do with it. (Issue 80)</summary>
public sealed class BasketballTests
{
    static BallFlight Shoot(float from, float held, float yaw = 90, float across = 0, float pitch = -8)
    {
        var (at, way) = Court.Shot(new Vector3(Court.Rim(1).X - from, 1.6f, across), yaw, pitch, held);
        var ball = new BallFlight(at, way);
        ball.RunTo(60);
        return ball;
    }

    [Test]
    public void ThereIsAnAmountToHoldItThatGoesInFromAnywhereOnTheCourt()
    {
        foreach (float from in new[] { 1.5f, 3, 4.6f, 6.5f, 9 })
        {
            var good = Enumerable.Range(0, 201).Select(i => i / 200f).Where(h => Shoot(from, h).WentIn).ToList();
            TestContext.Out.WriteLine($"{from} m: {good.Count / 2f:0.0}% of the bar, {(good.Count > 0 ? $"{good.Min():0.00} to {good.Max():0.00}" : "never")}");
            Assert.That(good.Count, Is.GreaterThanOrEqualTo(6), $"from {from} m away");
            Assert.That(good.Count, Is.LessThan(100), $"and it isn't a gift from {from} m away");
        }
        Assert.That(Shoot(4.6f, 0.4f, yaw: 60).WentIn, Is.False, "not looking that way");
    }

    [Test]
    public void ItAlwaysComesToRestOnTheGroundNearTheCourt()
    {
        var luck = new Random(80);
        for (int i = 0; i < 400; i++)
        {
            var eyes = new Vector3((float)luck.NextDouble() * 24 - 12, 1.6f, (float)luck.NextDouble() * 14 - 7);
            var (at, way) = Court.Shot(eyes, (float)luck.NextDouble() * 360, (float)luck.NextDouble() * 150 - 75, (float)luck.NextDouble());
            var ball = new BallFlight(at, way);
            ball.RunTo(90);
            Assert.That(ball.IsStill, Is.True, $"throw {i}");
            Assert.That(ball.At.Y, Is.LessThan(0.2f), $"throw {i}");
            Assert.That(Math.Abs(ball.At.X) < Court.Wide + 0.5f && Math.Abs(ball.At.Z) < Court.Far + 0.5f, Is.True, $"throw {i} ended up at {ball.At}");
        }
    }

    [Test]
    public void ItBouncesTheSameHoweverOftenAnybodyLooks()
    {
        var (at, way) = Court.Shot(new Vector3(5, 1.6f, 0.1f), 90, 0, 0.37f);
        BallFlight once = new(at, way), often = new(at, way);
        once.RunTo(3.7f);
        for (float t = 0; t < 3.7f; t += 0.013f) often.RunTo(t);
        often.RunTo(3.7f);
        Assert.That(often.At, Is.EqualTo(once.At));
        Assert.That(often.Hits, Is.EqualTo(once.Hits));
    }

    /// <summary>The block that used to be there isn't any more. The footing's behind the board, around the pole. (Issue 111)</summary>
    [TestCase(-1)]
    [TestCase(1)]
    public void ABallRollsUnderTheBoardAndStopsAtThePole(int side)
    {
        float board = Court.Long / 2 - Court.PoleIn;
        var ball = new BallFlight(new Vector3(side * (board - 1), Court.Pavement + Court.Radius, 0), new Vector3(side * 2, 0, 0));
        float farthest = 0;
        for (float t = 0; t < 5; t += 0.02f)
        {
            ball.RunTo(t);
            farthest = Math.Max(farthest, ball.At.X * side);
        }
        Assert.That(farthest, Is.GreaterThan(board - 0.05f), "nothing under the board");
        Assert.That(farthest, Is.LessThan(board + Court.PoleBehind), "and it doesn't go through the pole");
        Assert.That(ball.Hits.Any(h => h.what == BallHits.Pole));
    }

    [Test]
    public void ACourtIsInsideItsSquare()
    {
        var (west, south, east, north) = Road.Middle(0);
        var middle = Court.Middle(0);
        TestContext.Out.WriteLine($"square {west} to {east}, {south} to {north}, court at {middle}");
        Assert.That(middle.X - Court.Wide > west && middle.X + Court.Wide < east && middle.Y - Court.Far > south && middle.Y + Court.Far < north, Is.True);
        Assert.That((Court.Has(0), Court.Has(1), Court.Has(-2)), Is.EqualTo((true, false, false)));
    }

    static JsonElement Stand(Player p, float x, float z)
    {
        var (along, left) = Road.From(Court.Middle(0).X + x, Court.Middle(0).Y + z);
        return p.Need("POST", "/street/here", new { how = "foot", time = Environment.TickCount64 / 1000.0, x = along, y = 0, z = left, yaw = 0, pitch = 0, flags = 0, vanX = 0, vanZ = 2, vanYaw = 0 });
    }

    static JsonElement Ball(JsonElement here) => here.GetProperty("balls").EnumerateArray().Single(b => b.GetProperty("court").GetInt32() == 0);

    [Test]
    public void OnePersonHasItAtATimeAndEverybodyNearSeesTheThrow()
    {
        using var server = new TestServer();
        Player amy = server.Join("Amy"), ben = server.Join("Ben");
        Assert.That(amy.Ask("POST", "/street/ball/take", new { court = 0 }).status, Is.EqualTo(400), "she isn't out there");
        Stand(amy, 2, 1);
        var before = Ball(Stand(ben, -6, 0));
        Assert.That(before.GetProperty("holder").GetInt32(), Is.EqualTo(0));
        Assert.That(ben.Ask("POST", "/street/ball/take", new { court = 0 }).status, Is.EqualTo(400), "it's too far away");
        Assert.That(amy.Ask("POST", "/street/ball/take", new { court = 1 }).status, Is.EqualTo(400), "that one's a picnic");

        amy.Need("POST", "/street/ball/take", new { court = 0 });
        Stand(ben, 2, 2);
        Assert.That(ben.Ask("POST", "/street/ball/take", new { court = 0 }).status, Is.EqualTo(400), "she has it");
        Assert.That(ben.Ask("POST", "/street/ball/throw", new { court = 0, x = 2, y = 1.5, z = 2 }).status, Is.EqualTo(400), "he hasn't got it");
        var held = Ball(Stand(ben, 2, 2));
        Assert.That(held.GetProperty("holder").GetInt32(), Is.Not.EqualTo(0));

        Assert.That(amy.Ask("POST", "/street/ball/throw", new { court = 0, x = 2, y = 1.9, z = 1, wayX = 400 }).status, Is.EqualTo(400), "nobody's that strong");
        Assert.That(amy.Ask("POST", "/street/ball/throw", new { court = 0, x = -9, y = 1.9, z = 1, wayX = 4 }).status, Is.EqualTo(400), "she isn't over there");
        int n = amy.Need("POST", "/street/ball/throw", new { court = 0, x = 2.123, y = 1.9, z = 1, wayX = 3.5, wayY = 4 }).GetProperty("n").GetInt32();
        var thrown = Ball(Stand(ben, 2, 2));
        Assert.That((thrown.GetProperty("n").GetInt32(), thrown.GetProperty("holder").GetInt32(), thrown.GetProperty("by").GetInt32()), Is.EqualTo((n, 0, held.GetProperty("holder").GetInt32())));
        Assert.That((thrown.GetProperty("x").GetSingle(), thrown.GetProperty("wayX").GetSingle()), Is.EqualTo((2.123f, 3.5f)), "exactly as she threw it, or it'd bounce differently");
        Assert.That(thrown.GetProperty("age").GetSingle(), Is.LessThan(3));
    }

    [Test]
    public void ItStaysBehindWhenWhoeverHasItLeaves()
    {
        using var server = new TestServer();
        Player amy = server.Join("Amy"), ben = server.Join("Ben");
        Stand(amy, 2, 1);
        Stand(ben, 0, 0);
        amy.Need("POST", "/street/ball/take", new { court = 0 });
        Stand(amy, 9, 1);
        Assert.That(Ball(Stand(ben, 0, 0)).GetProperty("holder").GetInt32(), Is.Not.EqualTo(0), "anywhere on the court's fine");
        Stand(amy, 9, 40);
        var left = Ball(Stand(ben, 0, 0));
        Assert.That(left.GetProperty("holder").GetInt32(), Is.EqualTo(0));
        Assert.That(left.GetProperty("x").GetSingle(), Is.EqualTo(9).Within(0.1f), "where she last had it");
    }
}
