using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Cats with names, walking around your own shop, and what's remembered so it isn't worked out again.</summary>
public sealed class CatAndShopTests
{
    static Placed Bed(HouseLayout house) => house.Furniture.First(f => f.Id == Pets.CatBed);

    [Test]
    public void ACatKeepsItsNameAndItsCoat() // issue 79
    {
        var house = StandIns.For(2);
        Catalog.Find(Pets.CatBed).Place(house, new Vector3(5, 0, 9), 0);
        string plain = HouseFile.Write(house), coat = Pets.CoatOf(Bed(house));
        Pets.Name(Bed(house), "  Mr. Whiskers the Third<b> ");
        string named = HouseFile.Write(house);
        var read = HouseFile.Read(named);
        Assert.That(Bed(read).Called, Is.EqualTo("Mr. Whiskers"));
        Assert.That(HouseFile.Write(read), Is.EqualTo(named));
        Assert.That(HouseFile.WithoutLook(named), Is.EqualTo(HouseFile.WithoutLook(plain)), "nobody has to prove a house again for that");
        for (int x = 4; x < 9; x++)
        {
            Bed(read).Position = new Vector3(x, 0, 8);
            Assert.That(Pets.CoatOf(Bed(read)), Is.EqualTo(coat), "it's the same cat wherever its bed is");
        }
        Pets.Name(Bed(read), "<>");
        Assert.That(Bed(read).Called, Is.EqualTo("Mr. Whiskers"), "that isn't a name");
        Assert.Throws<FormatException>(() => HouseFile.Read(named.Replace("called " + coat, "called snake_black")));
        Assert.Throws<FormatException>(() => HouseFile.Read(plain.Replace("item cat_bed", "item couch") + "called cat_black Tom\n"));
    }

    [Test]
    public void GasGoesWhereItWouldHaveIfNobodyRememberedIt()
    {
        var house = DemoHouse.Create();
        var tile = house.Rooms.First(t => t.Y == 0 && house.Floors.Contains(t));
        house.Gears.Add(new Gear(GearKind.Gas, tile, 0, 0));
        int gear = house.Gears.Count - 1;
        var job = new BreakIn(house);
        var luck = new Random(7);
        var ways = Enumerable.Range(0, job.Entities.Length).Where(i => job.Entities[i].Kind is EntityKind.Door or EntityKind.Window or EntityKind.Wall).ToList();
        var seen = new HashSet<int>();
        for (int i = 0; i < 300; i++)
        {
            if (i % 3 == 0) job.States[ways[luck.Next(ways.Count)]].State ^= 1;
            float time = luck.Next(0, 12);
            var tiles = job.GasFrom(gear, time, job.States);
            Assert.That(tiles, Is.EqualTo(new BreakIn(house).GasFrom(gear, time, job.States)));
            seen.Add(tiles.Count);
        }
        Assert.That(seen, Has.Count.GreaterThan(3), "it did go different places");
    }

    [Test]
    public void TheClerkCarriesOnWithTheOwnerIn() // issue 72
    {
        var job = new BreakIn(Business.On(3).Layout(), living: false, shopping: true) { StartHour = 12 };
        job.WelcomeIn();
        job.StartShift();
        Assert.That(job.HasClerk);
        var places = new HashSet<Vector3>();
        for (int i = 0; i < 4000; i++)
        {
            job.MoveRobber(job.Other.Position + new Vector3(1, 0, 0), 0, 0, RobberFlags.Swinging, 0.05f);
            places.Add(job.Other.Position);
        }
        Assert.That(places, Has.Count.GreaterThan(5), "they get on with their work");
        Assert.That((job.ClerkKnows, job.Over, job.HasCalled), Is.EqualTo((false, false, false)), "it's only the owner");
    }

    [Test]
    public void NobodyRobsAShopWithItsOwnerWalkingAroundInIt() // issue 72
    {
        using var server = new TestServer(null, "--testHour", "12");
        var (owner, robber) = (server.Join("Owner"), server.Join("Robber"));
        const int lot = 3;
        server.Sql("UPDATE money SET bank = 10000000 WHERE account = $0", owner.Id);
        owner.Need("POST", "/shops/buy", new { lot });
        var (along, left) = Road.From(Road.Lot(lot).at.X, Road.Lot(lot).at.Y);
        void At(string how) => owner.Need("POST", "/street/here", new { how, time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0, x = along, y = 0, z = left, yaw = 0, pitch = 0, flags = 0, vanX = 0, vanZ = 0, vanYaw = 0 });
        At("in");
        Assert.That(owner.Ask("POST", "/shops/in").status, Is.EqualTo(400), "not from somewhere else");
        At("foot");
        owner.Need("POST", "/shops/in");
        owner.Need("POST", "/home?shop=true", new { home = true });
        At("in");
        owner.Need("GET", "/house"); // their own house is loaded again while they look around
        Assert.That(robber.Ask("POST", $"/street/{lot}/rob").text, Does.Contain("The owner's in there"));
        owner.Need("POST", "/shops/in"); // from the inside, to change something
        owner.Need("POST", "/home?shop=true", new { home = false });
        Assert.That(owner.Ask("POST", "/shops/in").status, Is.EqualTo(400), "they've left");
        Assert.That(robber.Ask("POST", $"/street/{lot}/rob").text, Does.Not.Contain("The owner's in there"));
    }

    [Test]
    public void WhatsRememberedIsNeverOutOfDate()
    {
        using var server = new TestServer();
        var who = server.Join("Before");
        string Name() => who.Need("GET", "/me").GetProperty("name").GetString();
        for (int i = 0; i < 3; i++) Assert.That(Name(), Is.EqualTo("Before"));
        for (int i = 0; i < 20; i++)
        {
            server.Sql("UPDATE accounts SET name = $0 WHERE id = $1", "After " + i, who.Id); // from outside, as a backup or a script would
            Assert.That(Name(), Is.EqualTo("After " + i), "it's noticed right away");
        }
        server.Sql("DELETE FROM sessions WHERE account = $0", who.Id);
        Assert.That(who.Ask("GET", "/me").status, Is.EqualTo(401), "signed out means now");
    }
}
