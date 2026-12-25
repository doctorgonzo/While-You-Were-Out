using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>City Hall, and everybody coming and going from it. (docs/plan-map.md, step 4)</summary>
public class CityHallTests
{
    static Building It => CityHall.Building;

    [Test]
    public void ItsShutDoorsStayShut()
    {
        var shut = It.Doors.Where(d => d.Shut).ToList();
        Assert.That(shut.Select(d => d.Name), Is.EquivalentTo(new[] { "taxes to lost and found, vent", "records, vent", "mail dock", "behind the mayor's bookcase", "the vault", "mail room to the vault, vent" }));
        foreach (var door in shut)
            for (float on = -door.Wide / 2; on <= door.Wide / 2; on += 0.1f)
                Assert.That(It.IsSolid(It.Middle + door.At + (door.Along ? new Vector2(on, 0) : new Vector2(0, on))), door.Name);
    }

    [Test]
    public void PeopleComeAndGoByTheElevator()
    {
        foreach (float side in new[] { -4.75f, 4.75f })
            foreach (float pace in new[] { 1.1f, 2.6f })
            {
                var leaves = CityHall.Leave(side, pace).Go(new Vector2(Road.FootWest + 40, side), pace);
                var enters = new Route(new Vector2(Road.FootWest + 40, side)).Enter(side, pace);
                foreach (var (route, hidden) in new[] { (leaves, 0f), (enters, enters.Lasts) })
                {
                    var end = route.At(hidden).At;
                    Assert.That(CityHall.IsInLift(Road.At(end.X, end.Y)));
                    for (float t = 0; t < route.Lasts; t += 0.1f)
                    {
                        var m = route.At(t);
                        var at = Road.At(m.At.X, m.At.Y);
                        // Nobody walks through anything, but for the doors that open for them.
                        if (at.Y > It.Middle.Y + CityHall.LiftFront - 0.3f && MathF.Abs(at.X - It.Middle.X - CityHall.LiftX) < 0.2f) continue;
                        Assert.That(It.IsSolid(at), Is.False, $"{at - It.Middle} at {t}");
                    }
                }
                Assert.That(CityHall.Leave(0, pace).Lasts, Is.EqualTo(CityHall.Far / pace).Within(12 / pace + CityHall.Rides));
            }
        // The same spots on the map as along the road.
        foreach (var (spot, on) in CityHall.WayIn.Zip(new[] { 0 }))
            Assert.That(Vector2.Distance(Road.At(Road.From(spot.X, spot.Y).along, Road.From(spot.X, spot.Y).left), spot), Is.LessThan(0.05f));
        var last = CityHall.Leave(5, 1).At(0).At;
        Assert.That(Vector2.Distance(Road.At(last.X, last.Y), CityHall.WayIn.Last()), Is.LessThan(0.05f));
    }

    [Test]
    public void YouCanSeeOverADeskAndNotThroughAWall()
    {
        Vector2 On(float x, float z) => It.Middle + new Vector2(x, z);
        bool Hidden(Vector2 a, Vector2 b) => StreetChases.Hidden(a, b, It.IsSolid);
        Assert.That(Hidden(On(0, -24), On(0, -12)), Is.False, "from the lobby into the rotunda");
        Assert.That(Hidden(On(-26, 0), On(-34, 7)), Is.False, "over the benches");
        Assert.That(Hidden(On(-20, -25), On(-10, -25)), Is.True, "from the permits to the lobby");
        Assert.That(Hidden(On(19, 6), On(29, 6)), Is.True, "through the shelves in the records");
    }

    static System.Text.Json.JsonElement Say(Player p, Vector2 on)
    {
        var (along, left) = Road.From(It.Middle.X + on.X, It.Middle.Y + on.Y);
        return p.Need("POST", "/street/here", new { how = "foot", time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0, x = along, y = 0, z = left, yaw = 0, pitch = 0, flags = 0, vanX = Road.FootWest, vanZ = 3, vanYaw = 90 });
    }

    [Test]
    public void EverybodyInThereSeesEachOther()
    {
        using var server = new TestServer();
        var (andy, nick) = (server.Join("Andy"), server.Join("Nick"));
        // In the same room, then in every other one, wherever in it their road is counted from.
        foreach (var (one, other) in new[] { (new Vector2(3, -12), new Vector2(-3, -12)), (new Vector2(-40, -30), new Vector2(40, 30)) }.Concat(It.Rooms.Select(r => (new Vector2(0, -23), r.Middle))))
        {
            Say(andy, one);
            var heard = Say(nick, other).GetProperty("others").EnumerateArray().Single();
            Assert.That(heard.GetProperty("how").GetString(), Is.EqualTo("foot"));
            var at = Road.At(heard.GetProperty("x").GetSingle(), heard.GetProperty("z").GetSingle());
            Assert.That(Vector2.Distance(at, It.Middle + one), Is.LessThan(0.1f));
        }
    }

    /// <summary>A cop on foot who walks from one room to the next, with somebody standing around in there.</summary>
    static (int caught, bool chased, bool followed) Visit(bool wanted, float minutes)
    {
        var chases = new StreetChases { IsFenced = (_, _) => false };
        var start = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        int caught = 0;
        bool chased = false, followed = false, painting = wanted;
        var at = It.Middle + new Vector2(5, -17);
        var cop = new Officer { Id = 7, Kind = PatrolKind.OnFoot, X = It.Middle.X, Z = It.Middle.Y - 22, Yaw = 30, Heading = 30 };
        for (float t = 0; t < minutes * 60; t += 0.1f)
        {
            if (!wanted && (int)(t / 30) is var turn)
            {
                // Half a minute in each room, and the cop's right there in it.
                var room = It.Middle + It.Rooms[turn % It.Rooms.Count].Middle;
                at = room + new Vector2(2, 0);
                (cop.X, cop.Z, cop.Yaw) = (room.X - 1, room.Y, 90);
            }
            chases.Run(start.AddSeconds(t), false, [cop], painting ? [(1L, at)] : [], _ => at, It.IsSolid, _ => (caught, painting) = (caught + 1, false), [(1L, at)], _ => default);
            foreach (var c in chases.Now) (chased, followed) = (chased || !c.GoingBack && !c.Following, followed || c.Following);
            // Whoever's wanted makes a run for the mayor.
            if (wanted && chased && caught == 0 && t > 1)
            {
                var by = new List<Vector2>();
                It.Way(at, It.Middle + new Vector2(0, 26), by);
                float step = 0.2f;
                foreach (var spot in by)
                {
                    float far = Vector2.Distance(at, spot);
                    if (far > step) { at += (spot - at) / far * step; break; }
                    (at, step) = (spot, step - far);
                }
            }
            if (caught > 0) break;
        }
        return (caught, chased, followed);
    }

    [Test]
    public void NobodyIsArrestedForLookingAround()
    {
        var (caught, chased, _) = Visit(false, 10);
        Assert.That(caught, Is.Zero);
        Assert.That(chased, Is.False);
        // Somebody who's wanted is chased in there, and caught.
        (caught, chased, _) = Visit(true, 3);
        Assert.That(chased);
        Assert.That(caught, Is.EqualTo(1));
    }
}
