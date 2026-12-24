using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Being locked up at the police station, and getting out again. (docs/plan-station.md)</summary>
public sealed class StationTests
{
    static JsonElement Here(Player p, Vector2? at = null, string how = "foot")
    {
        var (along, left) = Road.From((at ?? Road.At(40, -4.75f)).X, (at ?? Road.At(40, -4.75f)).Y);
        return p.Need("POST", "/street/here", new { how, time = Environment.TickCount64 / 1000.0, x = along, y = 0, z = left, yaw = 90, pitch = 0, flags = 0, vanX = 40, vanZ = -3, vanYaw = 90, moves = 0 });
    }

    static JsonElement? Cell(JsonElement here) => here.GetProperty("cell") is { ValueKind: JsonValueKind.Object } cell ? cell : null;
    static int Seconds(Player p) => Cell(Here(p))?.GetProperty("seconds").GetInt32() ?? 0;
    static void Station(Player boss, bool first = false) => boss.Need("POST", "/operator/test", new { what = "station", kind = (string)null, n = 0, on = first });
    static int Worth(Player p) => p.Need("GET", "/money") is var m ? m.GetProperty("vault").GetInt32() + m.GetProperty("bank").GetInt32() : 0;

    /// <summary>Their game carries on saying where it is, until this is so.</summary>
    static void PlayUntil(Player p, Func<JsonElement, bool> done, float most)
    {
        for (var began = Stopwatch.StartNew(); !done(Here(p)); Thread.Sleep(200)) Assert.That(began.Elapsed.TotalSeconds, Is.LessThan(most), "it never happened");
    }

    [Test]
    public void TheresRoomToStandEverywhereSomebodysPut()
    {
        for (int cell = 0; cell < PoliceStation.Cells; cell++)
        {
            for (int spot = 0; spot < 6; spot++)
            {
                var at = PoliceStation.InCell(cell, spot);
                Assert.That(PoliceStation.IsSolid(at), Is.False, $"{cell} {spot}");
                Assert.That(Vector2.Distance(PoliceStation.KeepIn(cell, at), at), Is.LessThan(0.01f), "that's in the cell already");
                for (int other = 0; other < PoliceStation.Cells; other++) Assert.That(PoliceStation.IsInCell(other, at), Is.EqualTo(other == cell));
            }
            foreach (var far in new[] { new Vector2(-500, 0), new Vector2(500, 500), new Vector2(0, -90) }) Assert.That(PoliceStation.IsInCell(cell, PoliceStation.KeepIn(cell, far)));
        }
        for (int cell = 0; cell < PoliceStation.Cells; cell++)
            for (int which = 0; which < 6; which++)
            {
                var seat = PoliceStation.Seat(cell, which);
                Assert.That(PoliceStation.IsSeated(seat) && PoliceStation.IsInCell(cell, seat) && !PoliceStation.IsSolid(seat), $"{cell} {which}");
                Assert.That(PoliceStation.IsSeated(PoliceStation.InCell(cell, which)), Is.False, "nobody's put on the bunk");
            }
        Assert.That(PoliceStation.IsInside(PoliceStation.WayOut.X, PoliceStation.WayOut.Y));
        for (float z = PoliceStation.WayOut.Y; z > Road.Edge; z -= 0.1f) Assert.That(PoliceStation.IsSolid(new Vector2(PoliceStation.DoorX, z)), Is.False, "the way out is clear");
        // Nobody walks out of a cell, or gets behind the bars from the lobby.
        for (float x = PoliceStation.Middle - PoliceStation.HalfWidth; x <= PoliceStation.Middle + PoliceStation.HalfWidth; x += 0.1f) Assert.That(PoliceStation.IsSolid(new Vector2(x, PoliceStation.CellsAt)));
        for (float x = PoliceStation.Middle - PoliceStation.HalfWidth; x <= PoliceStation.EvidenceX; x += 0.1f) Assert.That(PoliceStation.IsSolid(new Vector2(x, PoliceStation.HallAt)));
    }

    [Test]
    public void TheStationIsntInAnybodysWay()
    {
        for (float x = PoliceStation.Middle - PoliceStation.HalfWidth; x <= PoliceStation.Middle + PoliceStation.HalfWidth; x += 0.5f)
            for (float z = PoliceStation.Front; z <= PoliceStation.Back; z += 0.5f)
            {
                Assert.That(StorageLot.Contains(x, z), Is.False);
                Assert.That(Math.Abs(Road.From(x, z).left), Is.GreaterThan(Road.Edge), "it's off the road and the sidewalk");
                Assert.That(Road.IsInside(x, z, Business.Blocks * Road.PerBlock));
                for (int lot = 0; lot < 64; lot++)
                {
                    var p = Road.InLot(lot, x, z);
                    Assert.That(p.X is > -HouseLayout.Yard and < HouseLayout.LotSize + HouseLayout.Yard && p.Y is > -HouseLayout.Yard and < HouseLayout.LotSize + HouseLayout.Yard, Is.False, $"lot {lot}");
                }
            }
        var van = Road.At(PoliceStation.VanAlong, PoliceStation.VanLeft);
        Assert.That(Vector2.Distance(van, new Vector2(PoliceStation.DoorX, PoliceStation.Front)), Is.LessThan(15), "their van's right outside");
        Assert.That(Parking.Near(PoliceStation.VanAlong, PoliceStation.VanLeft, PoliceStation.VanYaw, [(van, PoliceStation.VanYaw)]).along, Is.InRange(-64, -41), "and so is the next one's");
    }

    [Test]
    public void SomebodyLockedUpStaysThereUntilTheyPay()
    {
        using var server = new TestServer();
        var (boss, friend) = (server.Join("Runs it"), server.Join("Friend"));
        Here(boss);
        int had = Worth(boss);
        Assert.That(Cell(Here(boss)), Is.Null);
        Station(boss);
        var cell = Cell(Here(boss)).Value;
        Assert.That((cell.GetProperty("fine").GetInt32(), cell.GetProperty("less").GetInt32(), cell.GetProperty("seconds").GetInt32()), Is.EqualTo((Shop.Fine, Shop.Fine / 2, PoliceStation.Sentence)));
        int number = cell.GetProperty("cell").GetInt32();

        // Their game says they're still out on the street, or driving, or at home. They're in the cell, and that's what everybody else sees.
        var outside = Road.At(PoliceStation.Middle, -4.75f);
        foreach (string how in new[] { "foot", "van", "home", "in" })
        {
            Here(boss, how: how);
            var seen = Here(friend, outside).GetProperty("others").EnumerateArray().Single();
            Assert.That(seen.GetProperty("how").GetString(), Is.EqualTo("foot"), how);
            Assert.That(PoliceStation.IsInCell(number, Road.At(seen.GetProperty("x").GetSingle(), seen.GetProperty("z").GetSingle())), how);
        }
        // They can walk about in it, though.
        var corner = PoliceStation.KeepIn(number, new Vector2(500, 500));
        Here(boss, corner);
        var there = Here(friend, outside).GetProperty("others").EnumerateArray().Single();
        Assert.That(Vector2.Distance(Road.At(there.GetProperty("x").GetSingle(), there.GetProperty("z").GetSingle()), corner), Is.LessThan(0.1f));
        // The van's been brought round.
        Assert.That(Vector2.Distance(Road.At(there.GetProperty("vanX").GetSingle(), there.GetProperty("vanZ").GetSingle()), Road.At(PoliceStation.VanAlong, PoliceStation.VanLeft)), Is.LessThan(8));

        foreach (var (path, body) in new (string, object)[] { ($"/street/{friend.Lot}/rob", null), ("/money", new { what = "unload", amount = 1 }), ("/work/start", new { kind = 0 }), ("/crew/ride", new { seat = 1 }), ("/graffiti/start", new { lot = -1, piece = 0, x = 0, y = 1, z = 0, yaw = 0 }) })
        {
            var (status, text) = boss.Ask("POST", path, body);
            Assert.That((status, text), Is.EqualTo((400, "\"You're locked up.\"")), path);
        }
        Assert.That(Worth(boss), Is.EqualTo(had), "nothing's been paid yet");
        boss.Need("POST", "/station/pay");
        boss.Need("POST", "/station/pay"); // twice is once
        Assert.That(Worth(boss), Is.EqualTo(had - Shop.Fine));
        Assert.That(Cell(Here(boss, PoliceStation.WayOut)), Is.Null);
        Assert.That(boss.Ask("POST", "/work/start", new { kind = 0 }).text, Does.Not.Contain("locked up"));
        Assert.That(server.Said, Does.Not.Contain("jumped from"), "being let go isn't cheating");
    }

    [Test]
    public void TheTimeOnlyCountsWhileTheyrePlayingAndHalfOfItsLetOff()
    {
        using var server = new TestServer();
        var boss = server.Join("Runs it");
        Here(boss);
        int had = Worth(boss);
        Station(boss);
        PlayUntil(boss, h => Cell(h)?.GetProperty("seconds").GetInt32() <= PoliceStation.Sentence - 3, 10);
        int left = Seconds(boss);
        Thread.Sleep(5000); // their game's off
        Assert.That(Seconds(boss), Is.InRange(left - 3, left));

        // A restart doesn't let anybody out either.
        server.Stop();
        server.Start();
        Assert.That(Seconds(boss), Is.InRange(left - 3, PoliceStation.Sentence));
        server.Stop();
        server.Sql("UPDATE lockup SET seconds = 1.5 WHERE account = $0", boss.Id);
        server.Start();
        Assert.That(Cell(Here(boss)), Is.Not.Null);
        PlayUntil(boss, h => Cell(h) == null, 10);
        Assert.That(Worth(boss), Is.EqualTo(had - Shop.Fine / 2));
        Assert.That(server.Sql("SELECT * FROM lockup"), Is.Empty);
    }

    [Test]
    public void AFirstTimersOutQuicklyForThePlainFineBrokeOrNot()
    {
        using var server = new TestServer();
        var boss = server.Join("Runs it");
        server.Stop();
        server.Sql("UPDATE money SET vault = 0, bank = 0 WHERE account = $0", boss.Id);
        server.Start();
        int had = Worth(boss);
        Station(boss, first: true);
        var cell = Cell(Here(boss)).Value;
        Assert.That((cell.GetProperty("less").GetInt32(), cell.GetProperty("seconds").GetInt32()), Is.EqualTo((Shop.Fine, PoliceStation.FirstSentence)));
        PlayUntil(boss, h => Cell(h) == null, PoliceStation.FirstSentence + 5);
        var after = boss.Need("GET", "/money");
        Assert.That(had - Worth(boss) + after.GetProperty("debt").GetInt32(), Is.EqualTo(Shop.Fine), "what they couldn't pay, they owe");
        Assert.That(after.GetProperty("debt").GetInt32(), Is.GreaterThan(0));
    }

    [Test]
    public void ACrowdSharesTheCells()
    {
        using var server = new TestServer();
        var boss = server.Join("Runs it");
        var others = Enumerable.Range(0, 6).Select(i => server.Join("Prisoner " + i)).ToList();
        server.Stop();
        for (int i = 0; i < others.Count; i++) server.Sql("INSERT INTO lockup VALUES ($0, 150, 0, $1, $2, 60)", others[i].Id, i % 3, i / 3);
        server.Start();
        Station(boss);
        Assert.That(Cell(Here(boss)).Value.GetProperty("cell").GetInt32(), Is.EqualTo(3), "the empty one");
        var spots = others.Append(boss).Select(p => Cell(Here(p)).Value).Select(c => (c.GetProperty("cell").GetInt32(), c.GetProperty("spot").GetInt32())).ToList();
        Assert.That(spots, Is.Unique);
        foreach (var p in others) Assert.That(Here(p).GetProperty("others").GetArrayLength(), Is.EqualTo(others.Count), "they all see each other");
    }
}
