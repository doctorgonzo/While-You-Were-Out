using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>What has to be so about any of Andy's block-sized buildings. (docs/plan-map.md, step 4)</summary>
[TestFixture("city_hall")]
[TestFixture("jail")]
public class BuildingTests(string plan)
{
    // Half as wide as somebody is, on top of how near the building already lets the middle of them get.
    const float Squeeze = 0.05f;

    readonly Building _it = plan == "jail" ? Jail.Building : CityHall.Building;

    /// <summary>With every gate in it open.</summary>
    bool Solid(Vector2 at) => _it.IsSolid(at) && _it.GateAt(at) < 0;

    static string Root
    {
        get
        {
            string at = TestContext.CurrentContext.TestDirectory;
            while (!Directory.Exists(Path.Combine(at, "art", "plans"))) at = Path.GetDirectoryName(at)!;
            return at;
        }
    }

    [Test]
    public void TheWallsAreAndys()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "art", "plans", plan + "_plan.json")));
        float F(JsonElement of, string name) => of.GetProperty(name).GetSingle();
        var rooms = file.RootElement.GetProperty("rooms").EnumerateArray().ToList();
        Assert.That(_it.Rooms.Select(r => (r.Name, r.X0, r.Z0, r.X1, r.Z1)), Is.EqualTo(rooms.Select(r => (r.GetProperty("name").GetString()!, F(r, "x0"), F(r, "z0"), F(r, "x1"), F(r, "z1")))));
        int doors = 0;
        foreach (var wall in new[] { "walls", "bars", "fences" }.Where(k => file.RootElement.TryGetProperty(k, out _)).SelectMany(k => file.RootElement.GetProperty(k).EnumerateArray()))
        {
            Vector2 from = new(F(wall, "x0"), F(wall, "z0")), to = new(F(wall, "x1"), F(wall, "z1"));
            bool along = from.Y == to.Y;
            var gaps = wall.GetProperty("openings").EnumerateArray().Where(o => o.GetProperty("name").GetString() is "loading dock" or "truck gate" or "the weak bit of wall" or "cut fence panel" || o.GetProperty("kind").GetString() is not ("window" or "hole" or "secret" or "vault" or "roller" or "breach" or "truck" or "hatch" or "cut")).Select(o => (at: F(o, "at"), wide: F(o, "wide"))).ToList();
            doors += wall.GetProperty("openings").EnumerateArray().Count(o => o.GetProperty("kind").GetString() != "window");
            float far = Vector2.Distance(from, to);
            for (float on = 0.05f; on < far; on += 0.1f)
            {
                var p = Vector2.Lerp(from, to, on / far);
                float here = along ? p.X : p.Y;
                if (gaps.Any(g => MathF.Abs(MathF.Abs(here - g.at) - g.wide / 2) < 0.02f)) continue; // right on the edge
                bool open = gaps.Any(g => MathF.Abs(here - g.at) < g.wide / 2);
                Assert.That(_it.Walls.Any(w => w.Near(p, 0.001f) && (w.X1 - w.X0 > w.Z1 - w.Z0) == along), Is.EqualTo(!open), $"at {p}");
            }
        }
        Assert.That(_it.Doors, Has.Count.EqualTo(doors));
    }

    /// <summary>Everywhere somebody can get to from the front of it, a quarter of a meter at a time.</summary>
    HashSet<(int, int)> Reached()
    {
        const float step = 0.25f;
        var start = _it.Middle - Vector2.UnitY * (_it.Half.Y + 2.5f);
        var seen = new HashSet<(int, int)> { (0, 0) };
        var next = new Queue<(int i, int j)>(seen);
        bool Free(int i, int j)
        {
            var p = start + new Vector2(i, j) * step;
            return _it.Contains(p) && !Solid(p) && !Solid(p + Vector2.UnitX * Squeeze) && !Solid(p - Vector2.UnitX * Squeeze) && !Solid(p + Vector2.UnitY * Squeeze) && !Solid(p - Vector2.UnitY * Squeeze);
        }
        while (next.TryDequeue(out var at))
            foreach (var to in new[] { (at.i + 1, at.j), (at.i - 1, at.j), (at.i, at.j + 1), (at.i, at.j - 1) })
                if (Free(to.Item1, to.Item2) && seen.Add(to)) next.Enqueue(to);
        return seen;
    }

    [Test]
    public void EveryRoomCanBeWalkedInto()
    {
        var start = _it.Middle - Vector2.UnitY * (_it.Half.Y + 2.5f);
        var into = new int[_it.Rooms.Count];
        foreach (var (i, j) in Reached()) 
            for (int room = 0; room < into.Length; room++) if (_it.Rooms[room].Contains(start + new Vector2(i, j) * 0.25f - _it.Middle)) into[room]++;
        for (int i = 0; i < into.Length; i++)
        {
            var room = _it.Rooms[i];
            float part = into[i] / 16f / ((room.X1 - room.X0) * (room.Z1 - room.Z0));
            TestContext.Out.WriteLine($"{room.Name}: {part:P0} of it");
            if (room.Name == "THE VAULT") Assert.That(into[i], Is.Zero, "the vault's shut");
            else Assert.That(part, Is.GreaterThan(0.35), room.Name);
        }
    }

    [Test]
    public void NobodyGetsThroughAWall()
    {
        var random = new Random(4);
        int tries = 0;
        foreach (var wall in _it.Walls)
            for (int i = 0; i < 200; i++)
            {
                bool along = wall.X1 - wall.X0 > wall.Z1 - wall.Z0;
                float Between(float a, float b) => a + (b - a) * (float)random.NextDouble();
                var on = _it.Middle + (along ? new Vector2(Between(wall.X0, wall.X1), wall.Z0) : new Vector2(wall.X0, Between(wall.Z0, wall.Z1)));
                var across = along ? Vector2.UnitY : Vector2.UnitX;
                foreach (float speed in new[] { 1.4f, 5.5f })
                {
                    // A step at a time, twenty times a second, straight at it.
                    var at = on - across * (0.5f + speed / 20 * (float)random.NextDouble());
                    for (int step = 0; step < 40; step++)
                    {
                        if (Solid(at + across * speed / 20)) break;
                        at += across * speed / 20;
                    }
                    Assert.That(Vector2.Dot(at - on, across), Is.LessThan(0), $"{at} is through the wall at {on}");
                    tries++;
                }
            }
        TestContext.Out.WriteLine($"{tries} tries");
    }

    [Test]
    public void NothingBlocksADoor()
    {
        foreach (var door in _it.Doors)
        {
            if (door.Shut) continue;
            var (along, across) = door.Along ? (Vector2.UnitX, Vector2.UnitY) : (Vector2.UnitY, Vector2.UnitX);
            foreach (float deep in new[] { -0.9f, -0.45f, 0, 0.45f, 0.9f })
            {
                // Somewhere across it there's room for a person.
                float room = 0, most = 0;
                for (float x = -door.Wide / 2; x <= door.Wide / 2; x += 0.05f)
                {
                    room = Solid(_it.Middle + door.At + along * x + across * deep) ? 0 : room + 0.05f;
                    most = MathF.Max(most, room);
                }
                Assert.That(most, Is.GreaterThan(0.5f), $"{door.Name}, {deep} m through it");
            }
        }
    }

    [Test]
    public void LookingAroundIsQuick()
    {
        var random = new Random(9);
        Vector2 Any() => _it.Middle + new Vector2((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f) * 2 * _it.Half;
        StreetChases.Hidden(Any(), Any(), _it.IsSolid);
        var spots = Enumerable.Range(0, 100_000).Select(_ => Any() is var a ? (a, a + Vector2.Normalize(Any() - a) * 14) : default).ToList();
        var watch = Stopwatch.StartNew();
        int hidden = spots.Count(s => StreetChases.Hidden(s.a, s.Item2, _it.IsSolid));
        TestContext.Out.WriteLine($"{watch.ElapsedMilliseconds} ms, and {hidden} of them couldn't see it");
        Assert.That(watch.ElapsedMilliseconds, Is.LessThan(1000));
    }

    [Test]
    public void ASpotInsideGoesThereAndBack()
    {
        float farthest = 0;
        for (float x = -_it.Half.X - 2; x <= _it.Half.X + 2; x++)
            for (float z = -_it.Half.Y - 2; z <= _it.Half.Y + 2; z++)
            {
                var at = _it.Middle + new Vector2(x + 0.31f, z + 0.17f);
                var (along, left) = Road.From(at.X, at.Y);
                Assert.That(Vector2.Distance(Road.At(along, left), at), Is.LessThan(0.05f), $"{at} is {along}, {left}");
                farthest = MathF.Max(farthest, MathF.Abs(left));
            }
        TestContext.Out.WriteLine($"{farthest:0} m from a road at the most");
        Assert.That(farthest, Is.LessThan(100));
    }

    [Test]
    public void ACopCanGetToEverybodyInThere()
    {
        // From the street to anywhere anybody could stand, and from any room to any other.
        var random = new Random(12);
        var start = _it.Middle - Vector2.UnitY * (_it.Half.Y + 2.5f);
        var spots = Reached().Select(c => start + new Vector2(c.Item1, c.Item2) * 0.25f).ToList();
        var watch = Stopwatch.StartNew();
        float slowest = 0;
        var stuck = new List<string>();
        for (int i = 0; i < 400; i++)
        {
            Vector2 at = i % 4 == 0 ? start : spots[random.Next(spots.Count)], to = spots[random.Next(spots.Count)], from = at;
            float yaw = 0, took = 0;
            var way = new WayRound();
            while (Vector2.Distance(at, to) > 1.2f && took < 90)
            {
                StreetChases.Walk(ref at, ref yaw, way.Toward(at, to, 0.05f, Solid, (_, _) => false), 4, 0.05f, Solid, (_, _) => false);
                took += 0.05f;
            }
            slowest = MathF.Max(slowest, took);
            if (took >= 90) stuck.Add($"{from - _it.Middle} to {to - _it.Middle}, at {at - _it.Middle}");
        }
        TestContext.Out.WriteLine($"{slowest:0} s at the most, {watch.ElapsedMilliseconds} ms to work out");
        Assert.That(stuck, Is.Empty);
    }
}
