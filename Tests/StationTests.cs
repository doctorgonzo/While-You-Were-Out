using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Being locked up at the jail, and getting out again. (docs/plan-station.md)</summary>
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
        for (int cell = 0; cell < Jail.Cells; cell++)
        {
            string name = Jail.NameOf(cell);
            for (int spot = 0; spot < 6; spot++)
            {
                var at = Jail.InCell(cell, spot);
                Assert.That(Jail.Building.IsSolid(at), Is.False, $"{name} {spot}");
                Assert.That(Vector2.Distance(Jail.KeepIn(cell, at), at), Is.LessThan(0.01f), "that's in the cell already");
                Assert.That(Jail.Building.Rooms[Jail.Building.RoomAt(at)].Name, Is.EqualTo(name));
                Assert.That(Jail.IsRestricted(at));
                for (int other = 0; other < Jail.Cells; other++) Assert.That(Jail.IsInCell(other, at), Is.EqualTo(other == cell));
            }
            foreach (var far in new[] { new Vector2(-500, 0), new Vector2(500, 500), new Vector2(0, -90) }) Assert.That(Jail.IsInCell(cell, Jail.KeepIn(cell, far)));
            for (int which = 0; which < 3; which++)
            {
                var seat = Jail.Seat(cell, which);
                Assert.That(Jail.IsSeated(seat) && Jail.IsInCell(cell, seat), $"{name} {which}");
                Assert.That(Jail.Building.Walls.Any(w => w.Near(seat - Jail.Building.Middle, 0.1f)), Is.False, $"{name} {which}");
            }
            for (int which = 0; which < 6; which++) Assert.That(Jail.IsSeated(Jail.InCell(cell, which)), Is.False, "nobody's put on the bunk");
            Assert.That(Jail.Building.IsSolid(Jail.OutsideCell(cell)) || Jail.IsInCell(cell, Jail.OutsideCell(cell)), Is.False, name);
        }
        Assert.That(Jail.IsInside(Jail.WayOut) && !Jail.IsRestricted(Jail.WayOut));
        for (float z = Jail.WayOut.Y; z > Jail.DoorOut.Y - 5; z -= 0.1f) Assert.That(Jail.Building.IsSolid(new Vector2(Jail.WayOut.X, z)), Is.False, "the way out is clear");
    }

    [Test]
    public void NobodyWalksOutOfACellOrGetsInFromTheLobby()
    {
        // As far as anybody can get with every gate shut, from the lobby, and from in each cell.
        HashSet<(int, int)> From(Vector2 at)
        {
            var seen = new HashSet<(int, int)> { (0, 0) };
            var next = new Queue<(int, int)>(seen);
            while (next.TryDequeue(out var c))
                foreach (var to in new[] { (c.Item1 + 1, c.Item2), (c.Item1 - 1, c.Item2), (c.Item1, c.Item2 + 1), (c.Item1, c.Item2 - 1) })
                {
                    var p = at + new Vector2(to.Item1, to.Item2) * 0.2f;
                    if (Jail.Building.Contains(p) && !Jail.Building.IsSolid(p) && seen.Add(to)) next.Enqueue(to);
                }
            return seen;
        }
        Assert.That(From(Jail.WayOut).Count(c => Jail.IsRestricted(Jail.WayOut + new Vector2(c.Item1, c.Item2) * 0.2f)), Is.Zero);
        for (int cell = 0; cell < Jail.Cells; cell++) Assert.That(From(Jail.InCell(cell, 0)).All(c => Jail.IsInCell(cell, Jail.InCell(cell, 0) + new Vector2(c.Item1, c.Item2) * 0.2f)), Jail.NameOf(cell));
    }

    [Test]
    public void TheirVansRightOutside()
    {
        var van = Road.At(Jail.VanAlong, Jail.VanLeft);
        Assert.That(Vector2.Distance(van, Jail.DoorOut), Is.LessThan(15));
        Assert.That(Parking.Near(Jail.VanAlong, Jail.VanLeft, Jail.VanYaw, [(van, Jail.VanYaw)]).along, Is.InRange(Jail.VanAlong - 12, Jail.VanAlong + 12), "and so is the next one's");
    }

    [Test]
    public void TheOldCornerIsEmpty()
    {
        // Where the station was, by the storage lot, and everywhere it used to matter.
        for (float x = -62; x <= -43; x += 0.5f)
            for (float z = 10; z <= 24; z += 0.5f)
            {
                Assert.That(Jail.IsInside(new(x, z)) || Jail.Building.IsSolid(new(x, z)), Is.False);
                Assert.That(Building.All.Any(b => b.Contains(new(x, z))), Is.False);
            }
    }

    [Test]
    public void SomebodyInACellStaysInIt()
    {
        using var server = new TestServer();
        // The way today's server leaves it, with somebody in all four of the old station's cells.
        var held = Enumerable.Range(0, 4).Select(i => server.Join("Prisoner " + i)).ToList();
        server.Stop();
        for (int i = 0; i < held.Count; i++) server.Sql("INSERT INTO lockup VALUES ($0, 150, 0, $1, 0, 90)", held[i].Id, i);
        server.Start();
        for (int i = 0; i < held.Count; i++)
        {
            var cell = Cell(Here(held[i], new Vector2(-52, 21))).Value; // where they were, in the old one
            Assert.That((cell.GetProperty("cell").GetInt32(), cell.GetProperty("fine").GetInt32()), Is.EqualTo((i, 150)));
            Assert.That(cell.GetProperty("seconds").GetInt32(), Is.InRange(85, 90));
            var seen = Here(held[(i + 1) % 4], Vector2.Zero).GetProperty("others").EnumerateArray();
            Assert.That(seen.Any(o => Jail.IsInCell(i, Road.At(o.GetProperty("x").GetSingle(), o.GetProperty("z").GetSingle()))), Jail.NameOf(i));
        }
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
        Assert.That((cell.GetProperty("fine").GetInt32(), cell.GetProperty("less").GetInt32(), cell.GetProperty("seconds").GetInt32()), Is.EqualTo((Shop.Fine, Shop.Fine / 2, Jail.Sentence)));
        int number = cell.GetProperty("cell").GetInt32();

        // Their game says they're still out on the street, or driving, or at home. They're in the cell, and that's what everybody else sees.
        var outside = Jail.DoorOut - new Vector2(0, 5);
        foreach (string how in new[] { "foot", "van", "home", "in" })
        {
            Here(boss, how: how);
            var seen = Here(friend, outside).GetProperty("others").EnumerateArray().Single();
            Assert.That(seen.GetProperty("how").GetString(), Is.EqualTo("foot"), how);
            Assert.That(Jail.IsInCell(number, Road.At(seen.GetProperty("x").GetSingle(), seen.GetProperty("z").GetSingle())), how);
        }
        // They can walk about in it, though.
        var corner = Jail.KeepIn(number, new Vector2(500, 500));
        Here(boss, corner);
        var there = Here(friend, outside).GetProperty("others").EnumerateArray().Single();
        Assert.That(Vector2.Distance(Road.At(there.GetProperty("x").GetSingle(), there.GetProperty("z").GetSingle()), corner), Is.LessThan(0.1f));
        // The van's been brought round.
        Assert.That(Vector2.Distance(Road.At(there.GetProperty("vanX").GetSingle(), there.GetProperty("vanZ").GetSingle()), Road.At(Jail.VanAlong, Jail.VanLeft)), Is.LessThan(8));

        foreach (var (path, body) in new (string, object)[] { ($"/street/{friend.Lot}/rob", null), ("/money", new { what = "unload", amount = 1 }), ("/work/start", new { kind = 0 }), ("/crew/ride", new { seat = 1 }), ("/graffiti/start", new { lot = -1, piece = 0, x = 0, y = 1, z = 0, yaw = 0 }) })
        {
            var (status, text) = boss.Ask("POST", path, body);
            Assert.That((status, text), Is.EqualTo((400, "\"You're locked up.\"")), path);
        }
        Assert.That(Worth(boss), Is.EqualTo(had), "nothing's been paid yet");
        boss.Need("POST", "/station/pay");
        boss.Need("POST", "/station/pay"); // twice is once
        Assert.That(Worth(boss), Is.EqualTo(had - Shop.Fine));
        Assert.That(Cell(Here(boss, Jail.WayOut)), Is.Null);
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
        PlayUntil(boss, h => Cell(h)?.GetProperty("seconds").GetInt32() <= Jail.Sentence - 3, 10);
        int left = Seconds(boss);
        Thread.Sleep(5000); // their game's off
        Assert.That(Seconds(boss), Is.InRange(left - 3, left));

        // A restart doesn't let anybody out either.
        server.Stop();
        server.Start();
        Assert.That(Seconds(boss), Is.InRange(left - 3, Jail.Sentence));
        server.Stop();
        server.Sql("UPDATE lockup SET seconds = 5 WHERE account = $0", boss.Id);
        server.Start();
        Assert.That(Cell(Here(boss)), Is.Not.Null);
        PlayUntil(boss, h => Cell(h) == null, 20);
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
        Assert.That((cell.GetProperty("less").GetInt32(), cell.GetProperty("seconds").GetInt32()), Is.EqualTo((Shop.Fine, Jail.FirstSentence)));
        PlayUntil(boss, h => Cell(h) == null, Jail.FirstSentence + 5);
        var after = boss.Need("GET", "/money");
        Assert.That(had - Worth(boss) + after.GetProperty("debt").GetInt32(), Is.EqualTo(Shop.Fine), "what they couldn't pay, they owe");
        Assert.That(after.GetProperty("debt").GetInt32(), Is.GreaterThan(0));
    }

    [Test]
    public void ACrowdSharesTheCells()
    {
        using var server = new TestServer();
        var all = Enumerable.Range(0, 30).Select(i => server.Join("Prisoner " + i)).ToList();
        // The first few came in before a restart, and they're still counted.
        server.Stop();
        for (int i = 0; i < 5; i++) server.Sql("INSERT INTO lockup VALUES ($0, 150, 0, $1, 0, 100)", all[i].Id, i);
        File.WriteAllLines(Path.Combine(server.Folder, "operators.txt"), server.Sql("SELECT provider, subject FROM accounts").Select(r => $"{r[0]}:{r[1]}")); // everybody can lock themselves up
        server.Start();
        foreach (var p in all.Skip(5)) Station(p);
        var spots = all.Select(p => Cell(Here(p)).Value).Select(c => (cell: c.GetProperty("cell").GetInt32(), spot: c.GetProperty("spot").GetInt32())).ToList();
        Assert.That(spots, Is.Unique);
        Assert.That(spots.Take(24).Select(s => s.cell), Is.EqualTo(Enumerable.Range(0, 5).Concat(Vents.Order.Where(c => c >= 5))), "the ones with a poster first");
        Assert.That(spots.GroupBy(s => s.cell).Max(g => g.Count()), Is.EqualTo(2));
        foreach (var p in all) Assert.That(Here(p).GetProperty("others").GetArrayLength(), Is.GreaterThan(0));
    }
}
