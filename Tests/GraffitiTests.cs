using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Spray paint: where it goes, how long it lasts, what it costs the owner, and who comes running. (0.8.10)</summary>
public sealed class GraffitiTests
{
    static int Of(string name) => Array.FindIndex(Graffiti.Pieces, p => p.Name == name);

    /// <summary>Ten meters of wall along the front at z 2 with a window in it, a room behind it, and a wall inside coming away from the front at x 6.</summary>
    static HouseLayout House(bool window = true)
    {
        var house = new HouseLayout();
        for (int x = 2; x < 12; x++)
            for (int z = 2; z < 8; z++) house.Floors.Add(new Tile(x, z));
        for (int x = 2; x < 12; x++)
        {
            house.Edges.Add(new Edge(x, 2, true, window && x == 9 ? EdgeKind.Window : EdgeKind.Wall));
            house.Edges.Add(new Edge(x, 8, true, EdgeKind.Wall));
        }
        for (int z = 2; z < 8; z++)
        {
            house.Edges.Add(new Edge(2, z, false, EdgeKind.Wall));
            house.Edges.Add(new Edge(12, z, false, EdgeKind.Wall));
            house.Edges.Add(new Edge(6, z, false, EdgeKind.Wall));
        }
        return house;
    }

    static Vector3 Front(float x, float y = 1.4f) => new(x, y, 2 - Graffiti.Face);

    [Test]
    public void APieceSlidesAndShrinksToFitBetweenWindowsAndCorners()
    {
        var house = House();
        var tag = Graffiti.Place(house, 0, Front(2.2f), 180, Of("Snek"));
        Assert.That(tag, Is.Not.Null);
        Assert.That(tag.At.X - tag.Width / 2, Is.GreaterThan(2.1f), "pushed in from the corner");
        Assert.That(tag.Scale, Is.EqualTo(1));
        Assert.That(tag.Inside, Is.False);
        tag = Graffiti.Place(house, 0, Front(8.9f), 180, Of("Snek"));
        Assert.That(tag.At.X + tag.Width / 2, Is.LessThan(9), "and away from the window");
        Assert.That(Graffiti.Place(house, 0, Front(9.5f), 180, Of("Snek")), Is.Null, "nothing goes on glass");
        tag = Graffiti.Place(house, 0, Front(11), 180, Of("Nobody Home"));
        Assert.That(tag.Scale, Is.InRange(0.5f, 0.75f), "two meters is all there is past the window");
        Assert.That(Graffiti.Place(house, 0, Front(11), 180, Of("While You Were Out")), Is.Null, "too small to read");
        Assert.That(Graffiti.Place(house, 0, Front(4) with { Z = 0 }, 180, 0), Is.Null, "there's no wall out here");
        Assert.That(Graffiti.Place(house, 0, Front(4), float.NaN, 0), Is.Null);
        Assert.That(Graffiti.Place(null, 0, Front(4), 180, 0), Is.Null);
        foreach (int i in Enumerable.Range(0, Graffiti.Pieces.Length))
            if (Graffiti.Place(house, 0, Front(5), 180, i) is { } any) Assert.That(any.At.Y + any.Height / 2 < 3 && any.At.Y - any.Height / 2 > 0, Graffiti.Pieces[i].Name);
    }

    [Test]
    public void IndoorsAPieceStaysInTheRoomAndOnItsOwnSide()
    {
        var house = House();
        var tag = Graffiti.Place(house, 0, new Vector3(5.8f, 1.4f, 2 + Graffiti.Face), 0, Of("Fresh"));
        Assert.That(tag.Inside);
        Assert.That(tag.At.X + tag.Width / 2, Is.LessThan(6), "the wall at x 6 is in the way in here, and not outside");
        var outside = Graffiti.Place(house, 0, Front(5.8f), 180, Of("Fresh"));
        Assert.That(outside.At.X + outside.Width / 2, Is.GreaterThan(6));
        Assert.That(Graffiti.Covers(tag, new[] { outside }), Is.Empty, "it's the other side of the wall");
    }

    [Test]
    public void CoveringIsSlowerAndAWallThatGoesTakesItsPaintAlong()
    {
        var house = House();
        var first = Graffiti.Place(house, 0, Front(4), 180, Of("Smile"));
        var over = Graffiti.Place(house, 0, Front(4.2f), 180, Of("Snek"));
        var beside = Graffiti.Place(house, 0, Front(6.5f), 180, Of("Smile"));
        Assert.That(Graffiti.Covers(over, new[] { first, beside }), Is.EqualTo(new[] { first }));
        foreach (var tag in new[] { first, over, Graffiti.Place(House(false), 0, Front(7), 180, Of("While You Were Out")) })
        {
            Assert.That(Graffiti.Seconds(tag, false), Is.InRange(5, 15));
            Assert.That(Graffiti.Seconds(tag, true), Is.GreaterThan(Graffiti.Seconds(tag, false) * 1.5f));
        }
        Assert.That(Graffiti.Stands(house, first));
        house.Edges.RemoveAll(e => e.AlongX && e.Z == 2 && e.X == 4);
        house.Edges.Add(new Edge(4, 2, true, EdgeKind.FrontDoor));
        Assert.That(Graffiti.Stands(house, first), Is.False);
        Assert.That(Graffiti.Stands(house, beside));
    }

    [Test]
    public void TheStorageLotHasThreeWallsAndEveryLotOnTheStreetTakesPaintSomewhere()
    {
        const float half = StorageLot.RowHalf, back = StorageLot.FrontAt + StorageLot.RowDepth;
        Assert.That(Graffiti.Place(null, Graffiti.Storage, new Vector3(0, 1.5f, back), 0, Of("While You Were Out")).Scale, Is.EqualTo(1));
        Assert.That(Graffiti.Place(null, Graffiti.Storage, new Vector3(half, 1.5f, back - 2), 90, Of("Fresh")), Is.Not.Null);
        Assert.That(Graffiti.Place(null, Graffiti.Storage, new Vector3(-half, 1.5f, back - 2), 270, Of("Fresh")), Is.Not.Null);
        Assert.That(Graffiti.Place(null, Graffiti.Storage, new Vector3(3, 1.5f, StorageLot.FrontAt), 180, 0), Is.Null, "those are doors");
        for (int lot = 0; lot < 24; lot++)
        {
            var house = StandIns.For(lot);
            int fits = 0;
            foreach (var e in house.Edges.Where(e => e.IsWall && e.Y == 0))
                foreach (int side in new[] { 1, -1 })
                {
                    float yaw = e.AlongX ? side > 0 ? 0 : 180 : side > 0 ? 90 : 270;
                    var tag = Graffiti.Place(house, lot, e.Center + e.Normal * side * Graffiti.Face + Vector3.UnitY * 1.4f, yaw, Of("Smile"));
                    if (tag == null) continue;
                    Assert.That(Graffiti.Stands(house, tag), $"lot {lot}");
                    if (!tag.Inside) fits++;
                }
            Assert.That(fits, Is.GreaterThan(3), $"lot {lot}");
        }
    }

    [Test]
    public void ItHurtsTheRichMore()
    {
        Assert.That(Graffiti.CutPercent(500, 1), Is.LessThan(Graffiti.CutPercent(2000, 1)));
        Assert.That(Graffiti.CutPercent(2000, 1), Is.LessThan(Graffiti.CutPercent(20000, 1)));
        Assert.That(Graffiti.CutPercent(20000, 99), Is.EqualTo(80), "and never all of it");
        Assert.That(Graffiti.CutPercent(20000, 0), Is.Zero);
    }

    [Test]
    public void TheCanIsFifteenDollarsAndNothingElseLooksLikeIt()
    {
        var can = Toolbelt.Find(Toolbelt.Can);
        Assert.That(Toolbelt.StorePrice(can), Is.EqualTo(15));
        Assert.That(Toolbelt.SoldAt(Business.Find("hardware", true)), Does.Contain(can));
        foreach (var tool in Toolbelt.All.Where(t => t.Flag != RobberFlags.None)) Assert.That(Toolbelt.InHand(tool.Flag), Is.EqualTo(tool));
    }

    [Test]
    public void EverybodyInTheHouseIsToldWhatColorOfCanItIs()
    {
        var first = new Referee(HouseFile.Read(ServerTests.House), false, 2, "", 600);
        var at = first.Job.House.Start;
        var other = first.Job.Robbers[new Referee(first, "", at, 0).Robber];
        string move = FormattableString.Invariant($"move 0.1 {at.X} {at.Y} {at.Z} 0 0 0\n");
        other.Can = 13;
        Assert.That(first.Hear(move, 1), Does.Not.Contain("can 1 "), "it's still on their belt");
        first.Job.States[other.Id].State |= (int)Toolbelt.Find(Toolbelt.Can).Flag;
        Assert.That(first.Hear(move, 1), Does.Contain("can 1 13\n"));
        Assert.That(first.Hear(move, 1), Does.Not.Contain("can 1 "), "once is enough");
        other.Can = 1;
        Assert.That(first.Hear(move, 1), Does.Contain("can 1 1\n"));
        Assert.That(Graffiti.CanFor(13), Is.EqualTo("green"));
        Assert.That(new[] { 0, -1, Graffiti.Pieces.Length + 1 }.Select(Graffiti.CanFor), Is.All.Null);
    }

    static Officer Cop(float x, float z, float yaw) => new() { Id = 7, Kind = PatrolKind.OnFoot, X = x, Z = z, Yaw = yaw, Heading = yaw };

    [Test]
    public void ACopWhoSeesItRunsThemDownUnlessTheyGetOutOfSight()
    {
        var chases = new StreetChases();
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var them = new Vector2(0, 15);
        int caught = 0;
        bool painting = true;
        void Run(float seconds, Func<Vector2, bool> solid = null, bool dark = false)
        {
            for (float t = 0; t < seconds; t += 0.1f)
                chases.Run(now = now.AddSeconds(0.1), dark, new[] { Cop(0, 0, 0) }, painting ? [(1L, them)] : [], _ => them, solid ?? (_ => false), _ => (caught, painting) = (caught + 1, false));
        }
        Run(2, dark: true);
        Assert.That(chases.IsQuiet, "too far off in the dark");
        Run(2, p => p.Y is > 5 and < 6);
        Assert.That(chases.IsQuiet, "there's a house in the way");
        Run(1);
        Assert.That(chases.Now, Has.Count.EqualTo(1));
        Assert.That(chases.LateBy(7), Is.GreaterThan(0), "their round waits");
        Run(4);
        Assert.That(caught, Is.EqualTo(1));
        Run(12);
        Assert.That(chases.Now, Is.Empty, "back where they were");
        Assert.That(caught, Is.EqualTo(1), "and only fined once");
        Run(60);
        Assert.That(chases.IsQuiet, "all caught up");

        painting = true;
        Run(0.6f);
        painting = false;
        for (int i = 0; i < 400 && chases.Now.Any(c => !c.GoingBack && !c.Caught); i++)
        {
            them.Y += 0.6f; // a sprint
            Run(0.1f);
        }
        Assert.That(caught, Is.EqualTo(2), "running in a straight line isn't enough");

        // Around the corners of a house, and out of sight.
        chases = new StreetChases();
        them = new Vector2(0, 15);
        painting = true;
        Run(0.6f);
        painting = false;
        bool House(Vector2 p) => p.X is > -20 and < -2 && p.Y is > 16 and < 34;
        foreach (var corner in new[] { new Vector2(-1, 35), new Vector2(-21, 35), new Vector2(-21, 15), new Vector2(-1, 15), new Vector2(-1, 35), new Vector2(-21, 35), new Vector2(-21, 15) })
            while (Vector2.Distance(them, corner) > 0.01f)
            {
                var way = corner - them;
                them += way / way.Length() * MathF.Min(0.6f, way.Length());
                Run(0.1f, House);
            }
        Assert.That(caught, Is.EqualTo(2), "corners are how you get away");
    }

    // On the server

    static JsonElement Stand(Player p, int lot, float x, float z)
    {
        var map = Road.OutOfLot(lot, x, z);
        var (along, left) = Road.From(map.X, map.Y);
        return CrewVanTests.Here(p, "foot", along, left, vanX: along);
    }

    static object Ask(int lot, string piece, Vector3 at, float yaw) => new { lot, piece = Of(piece), x = at.X, y = at.Y, z = at.Z, yaw };

    static JsonElement Paint(Player p, int lot, string piece, Vector3 at, float yaw = 180, float x = 5, float z = 1)
    {
        var started = p.Need("POST", "/graffiti/start", Ask(lot, piece, at, yaw));
        Assert.That(p.Ask("POST", "/graffiti/done").text, Does.Contain("not done"));
        started = p.Need("POST", "/graffiti/start", Ask(lot, piece, at, yaw));
        for (float left = started.GetProperty("takes").GetSingle(); left > 0; left -= 1)
        {
            Stand(p, lot, x, z);
            Thread.Sleep((int)(Math.Min(1, left) * 1000));
        }
        return p.Need("POST", "/graffiti/done");
    }

    static JsonElement[] Tags(Player p) => p.Need("GET", "/graffiti").GetProperty("tags").EnumerateArray().ToArray();

    [Test]
    public void OneCanPaintsOneWallAndOnlyTheOwnerCanScrubIt()
    {
        using var server = new TestServer();
        var owner = server.Join("Owner");
        var amy = server.Join("Amy");
        var house = House(false);
        house.Edges.RemoveAll(e => e.AlongX && e.X == 9 && e.Z == 2);
        house.Edges.Add(new Edge(9, 2, true, EdgeKind.FrontDoor)); // and every front door has a camera over it
        foreach (var (thing, x) in new[] { ("big_screen_tv", 3.5f), ("arcade_cabinet", 5), ("porcelain_cat", 7), ("fur_coat", 8.5f) }) Catalog.Find(thing).Place(house, new Vector3(x, 0, 5), 0);
        owner.MoveIn(HouseFile.Write(house));
        foreach (var p in new[] { owner, amy }) p.Need("GET", "/money");
        Stand(amy, owner.Lot, 5, 1);
        var at = Front(5);
        Assert.That(amy.Ask("POST", "/graffiti/start", Ask(owner.Lot, "Smile", at, 180)).text, Does.Contain("out of spray paint"));
        server.Sql("UPDATE money SET belt = 'spray_can 2' WHERE account = $0", amy.Id);
        Assert.That(amy.Ask("POST", "/graffiti/start", Ask(owner.Lot, "Smile", Front(11.5f), 0)).status, Is.EqualTo(400), "that side's inside");
        Assert.That(amy.Ask("POST", "/graffiti/start", Ask(owner.Lot, "Smile", new Vector3(5, 1.4f, 2 + Graffiti.Face), 0)).text, Does.Contain("That's inside"), "not through the wall from the yard");
        int nice = owner.Need("GET", "/money").GetProperty("nice").GetInt32(), before = Stand(owner, owner.Lot, 7, 0).GetProperty("paint").GetInt32();

        amy.Need("POST", "/graffiti/start", Ask(owner.Lot, "Smile", at, 180));
        Assert.That(Stand(owner, owner.Lot, 7, 0).GetProperty("sprays").GetArrayLength(), Is.EqualTo(1), "anybody nearby sees it going up");
        Assert.That(Stand(amy, owner.Lot, 5, 1).GetProperty("sprays").GetArrayLength(), Is.Zero);
        Stand(amy, owner.Lot, 5, -14);
        Assert.That(amy.Ask("POST", "/graffiti/done").text, Does.Contain("stopped"), "they walked off");
        Stand(amy, owner.Lot, 5, 1);
        var done = Paint(amy, owner.Lot, "Smile", at, x: 7, z: -1.5f);
        long id = done.GetProperty("tag").GetProperty("id").GetInt64();
        Assert.That(amy.Need("GET", "/money").GetProperty("belt").GetString(), Is.EqualTo("spray_can 1"));
        Assert.That(Tags(owner).Single().GetProperty("id").GetInt64(), Is.EqualTo(id));
        Assert.That(Stand(owner, owner.Lot, 7, 1).GetProperty("paint").GetInt32(), Is.Not.EqualTo(before));
        var money = owner.Need("GET", "/money");
        Assert.That(money.GetProperty("nice").GetInt32(), Is.EqualTo(nice - nice * 12 / 100).Within(1));
        Assert.That(money.GetProperty("paint").GetInt32(), Is.GreaterThan(0));
        Assert.That(money.GetProperty("news").GetString(), Does.Contain("got the face"));
        Assert.That(owner.Need("GET", "/street").GetProperty("lots").EnumerateArray().Single(l => l.GetProperty("lot").GetInt32() == amy.Lot).GetProperty("even").GetInt32(), Is.GreaterThan(0));
        var news = owner.Need("GET", "/news");
        Assert.That(news.GetProperty("news").GetString(), Does.Contain("SMILE").And.Not.Contain("AMY"));
        Assert.That(news.GetProperty("pieces")[0].GetInt32(), Is.EqualTo(Of("Smile") + 1));

        // Over the top of it, with a mask on.
        server.Sql("UPDATE money SET belt = 'spray_can 1,ski_mask 1' WHERE account = $0", amy.Id);
        done = Paint(amy, owner.Lot, "Snek", at, x: 7, z: -1.5f);
        Assert.That(done.GetProperty("covered")[0].GetInt64(), Is.EqualTo(id));
        Assert.That(owner.Need("GET", "/money").GetProperty("news").GetString(), Does.Contain("ski mask"));
        id = Tags(owner).Single().GetProperty("id").GetInt64();

        server.Stop();
        server.Start();
        Stand(owner, owner.Lot, 5, 1);
        Stand(amy, owner.Lot, 5, 1);
        Assert.That(Tags(owner), Has.Length.EqualTo(1), "it's still there after a restart");
        Assert.That(amy.Ask("POST", "/graffiti/clean", new { id }).text, Does.Contain("not your wall"));
        owner.Need("POST", "/graffiti/clean", new { id });
        Assert.That(Tags(owner), Is.Empty);
        Assert.That(owner.Need("GET", "/money").GetProperty("nice").GetInt32(), Is.EqualTo(nice));
    }

    [Test]
    public void ThereAreFiveToAPlaceAndTheOnesNobodyOwnsFade()
    {
        using var server = new TestServer();
        var amy = server.Join("Amy");
        amy.Need("GET", "/money");
        server.Sql("UPDATE money SET belt = 'spray_can 6' WHERE account = $0", amy.Id);
        const float back = StorageLot.FrontAt + StorageLot.RowDepth;
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        for (int i = 0; i < 5; i++)
            server.Sql("INSERT INTO graffiti (lot, piece, x, y, z, yaw, scale, inside, account, owner, at) VALUES (-1, 9, $0, 1.4, $1, 0, 1, 0, $2, NULL, $3)", -10 + i * 3, back, amy.Id, now - 60);
        server.Stop();
        server.Start();
        var (along, left) = Road.From(6 - StorageLot.Length / 2, back + 1);
        CrewVanTests.Here(amy, "foot", along, left);
        Assert.That(Tags(amy), Has.Length.EqualTo(5));
        Assert.That(amy.Ask("POST", "/graffiti/start", Ask(-1, "Smile", new Vector3(6, 1.4f, back), 0)).text, Does.Contain("no room left"));
        amy.Need("POST", "/graffiti/start", Ask(-1, "Smile", new Vector3(2.1f, 1.4f, back), 0)); // over the last one

        server.Stop();
        server.Sql("UPDATE graffiti SET at = $0", now - Graffiti.FadesAfter - 60);
        server.Start();
        CrewVanTests.Here(amy, "foot", along, left);
        Assert.That(Tags(amy), Is.Empty, "a day's as long as it lasts there");
    }

    [Test]
    public void OnAJobTheCanComesOffTheJobsOwnBelt()
    {
        using var server = new TestServer();
        var owner = server.Join("Owner");
        owner.MoveIn(ServerTests.House);
        var amy = server.Join("Amy");
        amy.Need("GET", "/money");
        server.Sql("UPDATE money SET belt = 'spray_can 1' WHERE account = $0", amy.Id);
        amy.IsAt("foot");
        var job = amy.Rob(owner);
        ServerTests.WalkIn(job);
        var house = HouseFile.Read(ServerTests.House);
        var (x, z) = (job.At.X, job.At.Z);
        var wall = house.Edges.Where(e => e.IsWall && e.Y == 0).SelectMany(e => new[] { 1, -1 }.Select(s => (yaw: e.AlongX ? s > 0 ? 0f : 180 : s > 0 ? 90f : 270, at: e.Center + e.Normal * s * Graffiti.Face + Vector3.UnitY * 1.4f)))
            .Where(w => Graffiti.Place(house, owner.Lot, w.at, w.yaw, Of("Smile"))?.Inside == true).OrderBy(w => new Vector2(w.at.X - x, w.at.Z - z).Length()).First();
        var started = amy.Need("POST", "/graffiti/start", Ask(owner.Lot, "Smile", wall.at, wall.yaw));
        for (float left = started.GetProperty("takes").GetSingle(); left > 0; left -= 0.5f) job.Stay(0.5f);
        amy.Need("POST", "/graffiti/done");
        Assert.That(Tags(amy).Single().GetProperty("inside").GetBoolean());
        Assert.That(amy.Ask("POST", "/graffiti/start", Ask(owner.Lot, "Snek", wall.at, wall.yaw)).text, Does.Contain("out of spray paint"));
        var eve = server.Join("Eve");
        CrewVanTests.Here(eve, "foot");
        Assert.That(Tags(eve), Is.Empty, "it's in there, and she isn't");
    }
}
