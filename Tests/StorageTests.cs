using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;
using WhileYouWereOut.Server;

namespace WhileYouWereOut.Tests;

/// <summary>Everybody's own storage unit, in a lot that's really there. (docs/plan-seamless.md, step 2)</summary>
public sealed class StorageTests
{
    const int Squares = 4;

    static JsonElement At(Player p, Vector3 at, bool up = false, string how = "foot", Vector2? van = null)
    {
        var (along, left) = Road.From(at.X, at.Z);
        var parked = van ?? new Vector2(at.X, at.Z);
        var (vanAlong, vanLeft) = Road.From(parked.X, parked.Y);
        return p.Need("POST", "/street/here", new { how, time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0, x = along, y = at.Y, z = left, yaw = 0, pitch = 0, flags = 0, vanX = vanAlong, vanZ = vanLeft, vanYaw = 0, unitUp = up });
    }

    static int UnitOf(Player p) => p.Need("GET", "/street").GetProperty("unit").GetInt32() - 1;
    static readonly Vector3 Away = new(Road.At(120, 5).X, 0, Road.At(120, 5).Y); // well away from any storage

    /// <summary>The only other person on the street, who's a stranger, so nobody says who it is.</summary>
    static JsonElement Sees(JsonElement heard) => heard.GetProperty("others").EnumerateArray().Single();

    // Where it is

    [Test]
    public void EverySquareHasAStorageLot()
    {
        const int perSide = Squares * Road.PerSquare;
        for (int square = 0; square < Squares; square++)
        {
            for (int unit = square * StorageLot.PerSquare; unit < (square + 1) * StorageLot.PerSquare; unit++)
            {
                var (room, step) = (StorageLot.Room(unit), StorageLot.Doorstep(unit));
                Assert.That(StorageLot.UnitAt(new(room.X, room.Z), room.Y), Is.EqualTo(unit));
                Assert.That(StorageLot.UnitAt(new(step.X, step.Z), step.Y), Is.EqualTo(-1), "the doorstep's outside");
                Assert.That(StorageLot.IsBy(unit, new(room.X, room.Z), room.Y) && StorageLot.IsBy(unit, new(step.X, step.Z), step.Y));
                // What the game sends, and where the server puts it back.
                var (along, left) = Road.From(room.X, room.Z);
                Assert.That(Vector2.Distance(Road.At(along, left), new(room.X, room.Z)), Is.LessThan(0.01f), $"unit {unit}");
            }
            // Everything that's built there is out of the road, and off everybody's plot.
            var middle = StorageLot.Middle(square);
            var built = new List<StorageLot.Surface> { StorageLot.FloorAt(0) };
            for (int floor = 1; floor < StorageLot.MostFloors; floor++) built.AddRange(StorageLot.WayUpTo(floor));
            foreach (var s in built)
                for (float x = s.X0; x <= s.X1 + 0.01f; x += (s.X1 - s.X0) / 8)
                    for (float z = s.Z0; z <= s.Z1 + 0.01f; z += (s.Z1 - s.Z0) / 4)
                    {
                        var at = middle + new Vector2(x, z);
                        Assert.That(Road.IsTarmac(at, 0.3f), Is.False, $"in the road at {x:0.0}, {z:0.0} in square {square}");
                        for (int lot = 0; lot < perSide * 2; lot++)
                        {
                            var (corner, _) = Road.Lot(lot);
                            if (Vector2.Distance(corner, at) > 60) continue;
                            var inLot = Road.InLot(lot, at.X, at.Y);
                            Assert.That(inLot.X > 0 && inLot.X < HouseLayout.LotSize && inLot.Y > 0 && inLot.Y < HouseLayout.LotSize, Is.False, $"on lot {lot} at {x:0.0}, {z:0.0} in square {square}");
                        }
                    }
            // Vans have room, and the first of them don't get sent out to the road.
            var parked = new List<(Vector2 at, float yaw)>();
            for (int van = 0; van < 6; van++)
            {
                var (along, left) = Road.From(middle.X, middle.Y + 10);
                var spot = Parking.Near(along, left, 180, parked);
                var at = Road.At(spot.along, spot.left);
                Assert.That(StorageLot.SquareAt(at.X, at.Y), Is.EqualTo(square), $"van {van}");
                Assert.That(StorageLot.IsPaved(at), $"van {van} in square {square}");
                parked.Add((at, spot.yaw));
            }
        }
    }

    [Test]
    public void EveryDoorUpstairsCanBeWalkedTo()
    {
        const float wide = 0.4f, tall = 1.85f; // somebody with a TV in their arms
        var surfaces = Enumerable.Range(0, StorageLot.MostFloors).Select(StorageLot.FloorAt).ToList();
        for (int floor = 1; floor < StorageLot.MostFloors; floor++) surfaces.AddRange(StorageLot.WayUpTo(floor));
        for (int unit = 0; unit < StorageLot.PerSquare; unit++)
        {
            var way = StorageLot.WayTo(unit);
            for (int i = 0; i + 1 < way.Count; i++)
                for (float t = 0; t <= 1; t += 0.02f)
                {
                    var p = Vector3.Lerp(way[i], way[i + 1], t);
                    foreach (var off in new[] { Vector2.Zero, new(wide, 0), new(-wide, 0) })
                    {
                        // Something underfoot, no more than a step up or down, and nothing at the height of the rest of them. The ground's everywhere.
                        var here = surfaces.Where(s => s.Holds(p.X + off.X, p.Z)).Select(s => s.At(p.Z)).ToList();
                        Assert.That(p.Y < 0.3f || here.Any(y => Math.Abs(y - p.Y) < 0.25f), $"nothing under them on the way to {unit}, at {p}");
                        Assert.That(here.Any(y => y - 0.15f > p.Y + 0.25f && y - 0.15f < p.Y + tall), Is.False, $"they'd hit their head on the way to {unit}, at {p}");
                    }
                }
            Assert.That(way[^1].Y, Is.EqualTo(StorageLot.FloorOf(unit) * StorageLot.RowHeight));
            for (int i = 0; i + 1 < way.Count; i++) // a slope somebody can get up
            {
                float flat = new Vector2(way[i + 1].X - way[i].X, way[i + 1].Z - way[i].Z).Length(), up = Math.Abs(way[i + 1].Y - way[i].Y);
                Assert.That(MathF.Atan2(up, flat) * 180 / MathF.PI, Is.LessThan(40));
            }
        }
    }

    // Who's got which

    [Test]
    public void ThereIsAlwaysAUnitUntilTheWholeTownsFull()
    {
        var (floors, taken) = (new[] { 1, 1, 1 }, new HashSet<int>());
        (int unit, int? grows) Next(int square, int likes = 0)
        {
            var pick = StorageLot.Pick(square, likes, floors.Length, taken, s => floors[s], _ => false);
            Assert.That(pick, Is.Not.Null);
            if (pick.Value.grows is { } grown) floors[grown]++;
            Assert.That(taken.Add(pick.Value.unit), "somebody's already");
            Assert.That(StorageLot.FloorOf(pick.Value.unit), Is.LessThan(floors[StorageLot.SquareOf(pick.Value.unit)]), "it isn't built");
            return pick.Value;
        }
        Assert.That(Next(0, 5), Is.EqualTo((5, (int?)null)), "the one they had");
        Assert.That(Next(0, 5).unit, Is.Not.EqualTo(5));
        for (int i = 2; i < 8; i++) Assert.That(StorageLot.SquareOf(Next(0).unit), Is.EqualTo(0));
        Assert.That(StorageLot.SquareOf(Next(0).unit), Is.EqualTo(1), "the next square over, before anything's built");
        for (int i = 9; i < 24; i++) Assert.That(Next(0).grows, Is.Null);
        Assert.That(Next(1).grows, Is.EqualTo(1), "a floor where the next player lives");
        for (int i = 25; i < 72; i++) Next(i % 3);
        Assert.That(floors, Is.All.EqualTo(StorageLot.MostFloors));
        Assert.That(StorageLot.Pick(0, 0, 3, taken, s => floors[s], _ => false), Is.Null);
        Assert.That(StorageLot.Pick(0, 0, 1, Enumerable.Range(0, 8).ToList(), _ => 1, _ => true), Is.Null, "not while somebody's looking");
    }

    [Test]
    public void EverybodyHasTheirOwnUnit()
    {
        using var server = new TestServer();
        var players = Enumerable.Range(0, 16).Select(i => server.Join($"P{i:00}")).ToList();
        var units = players.Select(UnitOf).ToList();
        Assert.That(units, Is.Unique.And.All.GreaterThanOrEqualTo(0));

        // It stays theirs, whoever comes and goes.
        server.Stop();
        server.Start();
        Assert.That(players.Select(UnitOf), Is.EqualTo(units));
        players[3].Need("POST", "/me/delete", new { name = "P03" });
        Assert.That(Convert.ToInt32(server.Sql("SELECT COUNT(*) FROM units")[0][0]), Is.EqualTo(15), "a deleted account's is free");
        var late = server.Join("Late");
        Assert.That(units.Except([units[3]]), Has.No.Member(UnitOf(late)));
        Assert.That(players.Where((_, i) => i != 3).Select(UnitOf), Is.EqualTo(units.Where((_, i) => i != 3)));
    }

    /// <summary>The street gets longer when somebody moves in past the end of it, and nobody who was here already is moved.</summary>
    [Test]
    public void NobodysUnitMovesWhenTheresANewSquare()
    {
        using var server = new TestServer();
        int Lots() => server.Join("Counts " + Guid.NewGuid().ToString("N")[..6]).Need("GET", "/street").GetProperty("floors").GetArrayLength();
        var players = Enumerable.Range(0, 6).Select(i => server.Join($"P{i}")).ToList();
        var units = players.Select(UnitOf).ToList();
        int before = Lots();
        Assert.That(before, Is.LessThan(Road.MostSquares), "there's no room for another square");

        // Moved in the database, so the server's started again to be sure of it.
        var far = server.Join("Far away");
        server.Stop();
        server.Sql("UPDATE houses SET lot = $0 WHERE account = $1", before * Road.PerSquare * 2, far.Id); // the first lot past the end
        server.Start();
        Assert.That(Lots(), Is.EqualTo(before + 1), "no square was added");
        Assert.That(players.Select(UnitOf), Is.EqualTo(units));

        // Whoever comes next gets one of their own, and so on from there.
        var late = server.Join("Late");
        Assert.That(units, Has.No.Member(UnitOf(late)));
        Assert.That(players.Select(UnitOf), Is.EqualTo(units));
    }

    [Test]
    public void ANewFloorWaitsUntilNobodysThere()
    {
        using var server = new TestServer();
        var amy = server.Join("Amy");
        int mine = UnitOf(amy), squares = amy.Need("GET", "/street").GetProperty("floors").GetArrayLength();
        // The rest of the first floors, all over town, go to people who aren't here.
        int id = 1000;
        foreach (int unit in Enumerable.Range(0, squares * StorageLot.PerSquare).Where(u => StorageLot.FloorOf(u) == 0 && u != mine))
        {
            server.Sql("PRAGMA foreign_keys = OFF; INSERT INTO units VALUES ($0, $1)", id++, unit);
        }
        for (int square = 0; square < squares; square++) At(amy, new Vector3(StorageLot.Middle(square).X, 0, StorageLot.Middle(square).Y + 8));
        if (squares == 1)
        {
            var early = server.Join("Early");
            Assert.That(UnitOf(early), Is.EqualTo(-1), "a building going up in front of Amy");
            At(amy, Away);
            Assert.That(StorageLot.FloorOf(UnitOf(early)), Is.EqualTo(1));
        }
        At(amy, Away);
        var ben = server.Join("Ben");
        Assert.That(StorageLot.FloorOf(UnitOf(ben)), Is.EqualTo(1));
        Assert.That(ben.Need("GET", "/street").GetProperty("floors").EnumerateArray().Count(f => f.GetInt32() == 2), Is.EqualTo(1));
        Assert.That(UnitOf(amy), Is.EqualTo(mine));
    }

    // Being in it

    [Test]
    public void NobodyVanishesInTheirUnit()
    {
        using var server = new TestServer();
        var (amy, ben) = (server.Join("Amy"), server.Join("Ben"));
        int unit = UnitOf(amy);
        server.Sql("UPDATE money SET storage = 'jewelry_box 9,tv_crt 2' WHERE account = $0", amy.Id);
        var (room, step) = (StorageLot.Room(unit), StorageLot.Doorstep(unit));
        At(amy, step, up: true);
        var watching = step - Vector3.UnitZ * 6;
        var seen = Sees(At(ben, watching));
        Assert.That(seen.GetProperty("unit").GetInt32(), Is.EqualTo(unit + 1));
        int key = seen.GetProperty("key").GetInt32(), stock = seen.GetProperty("stock").GetInt32();
        Assert.That(stock, Is.Not.Zero);
        var shelves = ben.Need("GET", "/storage/" + key);
        Assert.That(shelves.GetProperty("best").GetString(), Does.Contain("jewelry_box 4").And.Contain("tv_crt 2"), "no more of each than there's room for");
        Assert.That(shelves.GetProperty("number").GetInt32(), Is.EqualTo(stock));

        At(amy, room, up: true);
        seen = Sees(At(ben, watching));
        Assert.That(seen.GetProperty("how").GetString(), Is.EqualTo("foot"));
        Assert.That(Vector2.Distance(Road.At(seen.GetProperty("x").GetSingle(), seen.GetProperty("z").GetSingle()), new(room.X, room.Z)), Is.LessThan(0.1f));

        // There's more on the shelves, so whoever's watching knows to ask again.
        server.Sql("UPDATE money SET storage = 'jewelry_box 9,tv_crt 3' WHERE account = $0", amy.Id);
        At(amy, room, up: true);
        Assert.That(Sees(At(ben, watching)).GetProperty("stock").GetInt32(), Is.Not.EqualTo(stock));

        // Down, and it's nobody's business. Nor is it from the other end of town.
        At(amy, room);
        Assert.That(Sees(At(ben, watching)).GetProperty("unit").GetInt32(), Is.Zero);
        Assert.That(ben.Ask("GET", "/storage/" + key).status, Is.EqualTo(400));
        At(amy, room, up: true);
        At(ben, Away);
        Assert.That(ben.Ask("GET", "/storage/" + key).status, Is.EqualTo(400));
    }

    [Test]
    public void NobodyElseCanGoIn()
    {
        using var server = new TestServer();
        var (amy, ben) = (server.Join("Amy"), server.Join("Ben"));
        int unit = UnitOf(amy);
        var (room, step) = (StorageLot.Room(unit), StorageLot.Doorstep(unit));
        At(amy, step, up: true);
        At(ben, room, up: true);
        var seen = Sees(At(amy, step, up: true));
        var at = Road.At(seen.GetProperty("x").GetSingle(), seen.GetProperty("z").GetSingle());
        Assert.That(StorageLot.UnitAt(at, 0), Is.EqualTo(-1));
        Assert.That(Vector2.Distance(at, new(step.X, step.Z)), Is.LessThan(0.1f));
        Assert.That(seen.GetProperty("unit").GetInt32(), Is.Zero, "and it isn't Ben's door that's up");
    }

    [Test]
    public void EverythingStoredIsStillThere()
    {
        using var server = new TestServer();
        var amy = server.Join("Amy");
        server.Sql("UPDATE money SET storage = 'jewelry_box 9,tv_crt 2' WHERE account = $0", amy.Id);
        server.Stop();
        server.Sql("DELETE FROM units"); // the way it was before there were any
        server.Start();
        Assert.That(UnitOf(amy), Is.EqualTo(StorageLot.SquareOf(UnitOf(amy)) * StorageLot.PerSquare + StorageLot.DoorOf(amy.Lot) - 1), "the door they've always had");
        Assert.That(amy.Need("GET", "/money").GetProperty("storage").GetString(), Does.Contain("jewelry_box 9").And.Contain("tv_crt 2"));
    }

    [Test]
    public void OnlyTheBestIsOnShow()
    {
        var all = Catalog.All.Where(d => Shop.WorthOf(d.Id) > 0).ToDictionary(d => d.Id, _ => 9);
        var purse = new Purse();
        purse.ReadStorage(StorageLot.BestOf(all));
        Assert.That(purse.Storage.Values.Sum(), Is.EqualTo(StorageLot.MostShown));
        Assert.That(purse.Storage.Values, Is.All.LessThanOrEqualTo(StorageLot.MostOfEach));
        Assert.That(purse.Storage.Keys.Min(Shop.WorthOf), Is.GreaterThanOrEqualTo(all.Keys.Except(purse.Storage.Keys).Max(Shop.WorthOf)));
    }

    [Test]
    public void PaintStaysOnTheOldLot()
    {
        const float back = StorageLot.FrontAt + StorageLot.RowDepth;
        var tag = Graffiti.Place(null, Graffiti.Storage, new Vector3(0, 1.5f, back), 0, 1);
        var map = Graffiti.OnMap(tag.Lot, tag.At);
        Assert.That(map.X, Is.EqualTo(tag.At.X - StorageLot.Length / 2).Within(0.01f));
        Assert.That(map.Y, Is.EqualTo(tag.At.Z).Within(0.01f));
        for (int square = 1; square < Squares; square++)
        {
            var other = Graffiti.Place(null, Graffiti.StorageIn(square), new Vector3(0, 1.5f, back), 0, 1);
            Assert.That(Graffiti.Stands(null, other));
            var at = Graffiti.OnMap(other.Lot, other.At);
            Assert.That(StorageLot.SquareAt(at.X, at.Y), Is.EqualTo(square));
        }
    }

    // The police

    static Vector3 OnMap(Vector3 p, int square) => p + new Vector3(StorageLot.Middle(square).X, 0, StorageLot.Middle(square).Y);

    [TestCase(0)]
    [TestCase(1)]
    public void ACopTakesTheStairs(int square)
    {
        for (int floor = 0; floor < StorageLot.MostFloors; floor++)
            for (int door = 0; door < StorageLot.Doors; door++)
                foreach (var start in new[] { new Vector3(4, 0, 8), OnMapless(1, 6), OnMapless(2, 1) })
                {
                    int unit = square * StorageLot.PerSquare + floor * StorageLot.Doors + door;
                    var (at, goal) = (OnMap(start, square), StorageLot.Doorstep(unit));
                    float walked = 0;
                    while (Vector3.Distance(at, goal) > 0.6f && walked < 120)
                    {
                        var to = new Vector2(goal.X, goal.Z);
                        var was = at;
                        if (StorageLot.Climb(at, goal, 0.4f, ref to) is { } up) at = up;
                        else
                        {
                            Assert.That(at.Y, Is.LessThan(0.31f), "off the edge");
                            var way = to - new Vector2(at.X, at.Z);
                            if (way.Length() > 0.01f) way *= Math.Min(1, 0.4f / way.Length());
                            at = new Vector3(at.X + way.X, 0, at.Z + way.Y);
                        }
                        Assert.That(Vector3.Distance(was, at), Is.LessThan(0.75f), "no jumping");
                        walked += 0.4f;
                    }
                    Assert.That(Vector3.Distance(at, goal), Is.LessThan(0.7f), $"from {start} to unit {unit}, they got to {at - OnMap(default, square)}");
                }
        Vector3 OnMapless(int floor, int door) => new(StorageLot.DoorX(door), floor * StorageLot.RowHeight, StorageLot.FrontAt - 0.8f);
    }

    [Test]
    public void ACopUnderTheWalkwayHasntGotYou()
    {
        const long you = 5;
        int unit = StorageLot.Doors + 5;
        var step = StorageLot.Doorstep(unit);
        var chases = new StreetChases { HeightOf = _ => step.Y };
        var cop = new Officer { Id = 7, Kind = PatrolKind.OnFoot, X = step.X, Z = step.Z - 6, Yaw = 0, Heading = 0 };
        var (now, caughtAt, highest) = (new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc), -1f, 0f);
        for (float t = 0; t < 40 && caughtAt < 0; t += 0.1f)
        {
            chases.Run(now = now.AddSeconds(0.1), false, [cop], t < 20 ? [(you, new Vector2(step.X, step.Z))] : [], _ => new Vector2(step.X, step.Z), _ => false, _ => caughtAt = t, [(you, new Vector2(step.X, step.Z))], _ => default);
            foreach (var chase in chases.Now) highest = Math.Max(highest, chase.Y);
        }
        Assert.That(highest, Is.GreaterThan(StorageLot.RowHeight - StreetChases.ReachesUp), "they never went up");
        Assert.That(caughtAt, Is.GreaterThan(3), "that's through the floor");
    }
}
