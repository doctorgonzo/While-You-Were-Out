using System.Diagnostics;
using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>People on foot turn down side streets, whichever ones there are.</summary>
public sealed class RambleTests
{
    [Test]
    public void TheyStayOnTheStreetAndNeverJump([Values(32, 64)] int perSide)
    {
        var walked = new HashSet<string>();
        // Every road there is, half a meter at a time, by where it is on the map.
        var paved = new Dictionary<(int, int), List<(Vector2 at, float edge)>>();
        void Pave(float from, float to)
        {
            for (float along = from; along <= to; along += 0.5f)
            {
                var at = Road.At(along, 0);
                var key = ((int)MathF.Floor(at.X / 12), (int)MathF.Floor(at.Y / 12));
                if (!paved.TryGetValue(key, out var here)) paved[key] = here = [];
                here.Add((at, Road.EdgeAt(along)));
            }
        }
        Pave(MathF.Min(Road.WestEnd, Road.FootWest) - 1, Road.NorthEnd(perSide) + Road.OutOfSight + 1);
        foreach (var side in Road.SidesFor(perSide)) Pave(side.Starts, side.Ends);
        float Off(Vector2 at)
        {
            float best = 99;
            var (x, z) = ((int)MathF.Floor(at.X / 12), (int)MathF.Floor(at.Y / 12));
            for (int i = -1; i <= 1; i++)
                for (int j = -1; j <= 1; j++)
                    if (paved.TryGetValue((x + i, z + j), out var here)) foreach (var (middle, edge) in here) best = MathF.Min(best, Vector2.Distance(middle, at) - edge);
            return best;
        }
        float worst = 0, longest = 0;
        for (int i = 0; i < 300; i++)
        {
            if (Ramble.Pick(i, perSide, 1.15f) is not { } ramble) continue;
            longest = MathF.Max(longest, ramble.Route.Lasts);
            Vector2? was = null;
            for (float t = 0; t < ramble.Route.Lasts; t += 0.5f)
            {
                var m = ramble.Route.At(t);
                var (along, left) = Road.From(m.At.X, m.At.Y);
                walked.Add(Road.IsMain(along) ? "main" : Road.NameAt(along));
                if (was is { } from) Assert.That(Vector2.Distance(from, m.At), Is.LessThan(0.7f), $"walk {i} jumped at {t}");
                bool onSteps = MathF.Abs(m.At.X - CityHall.Building.Middle.X) < 2 && m.At.Y < CityHall.Building.Middle.Y;
                float off = onSteps || CityHall.Building.Contains(m.At) ? 0 : Off(m.At);
                worst = MathF.Max(worst, off);
                Assert.That(off, Is.LessThan(2.1f), $"walk {i} is in somebody's yard at {m.At}, {along} {left}");
                was = m.At;
            }
            // They only come and go where it's out of sight.
            foreach (float t in new[] { 0, ramble.Route.Lasts - 0.01f })
            {
                float along = Road.From(ramble.Route.At(t).At.X, ramble.Route.At(t).At.Y).along;
                if (!CityHall.IsInLift(ramble.Route.At(t).At)) Assert.That(MathF.Min(999, MathF.Abs(along - Road.NorthEnd(perSide) - Road.OutOfSight)), Is.LessThan(8), $"walk {i} starts or stops at {along}");
            }
        }
        TestContext.Out.WriteLine($"{worst:0.00} m off the sidewalk at the most, {longest / 60:0} minutes at the longest: {string.Join(", ", walked)}");
        foreach (var side in Road.SidesFor(perSide)) Assert.That(walked, Does.Contain(side.Name));
        Assert.That(longest, Is.LessThan(Ramble.Lasts));
    }

    [Test]
    public void ThereAreSomeAboutAllDay()
    {
        const int side = 32;
        var folk = new Townsfolk(side);
        var began = new DateTime(2026, 12, 25, 6, 0, 0, DateTimeKind.Utc);
        var watch = Stopwatch.StartNew();
        folk.At(began).Count();
        double first = watch.Elapsed.TotalMilliseconds;
        int all = 0, off = 0, asked = 0, most = 0;
        for (double s = 0; s < TownClock.DaySeconds; s += 5, asked++)
            foreach (var one in folk.At(began.AddSeconds(s)).ToList() is var here && (most = Math.Max(most, here.Count)) >= 0 ? here : [])
            {
                all++;
                if (!Road.IsMain(Road.From(one.X, one.Z).along)) off++;
            }
        TestContext.Out.WriteLine($"{all / (double)asked:0.0} out at a time, {most} at the most, {off / (double)asked:0.0} of them down a side street. {first:0} ms to start with, {(watch.Elapsed.TotalMilliseconds - first) / asked:0.00} after");
        Assert.That(folk.At(began.AddHours(0.5)).Select(f => f.Id), Is.Unique);
        Assert.That(off / (double)asked, Is.GreaterThan(0.35));
        Assert.That(first, Is.LessThan(1500));
    }
}
