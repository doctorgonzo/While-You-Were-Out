using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Money, dogs, uniforms, and the things that keep the game honest.</summary>
public sealed class RulesTests
{
    static Dictionary<string, int> Has(params (string id, int n)[] things) => things.ToDictionary(t => t.id, t => t.n);

    [Test]
    public void TakingABoughtThingOutRefundsAllOfIt()
    {
        var purse = new Purse { Vault = 5000 };
        purse.ReadBought("");
        int price = Shop.PriceOf("tv_crt");
        Assert.That(purse.TryRebuild(Has(), Has(("tv_crt", 1)), out int bill) && bill == price && purse.Cash == 5000 - price);
        Assert.That(purse.TryRebuild(Has(("tv_crt", 1)), Has(), out bill) && bill == -price && purse.Cash == 5000);
    }

    [Test]
    public void AStolenThingIsNeverRefunded()
    {
        var purse = new Purse { Vault = 100 };
        purse.ReadBought("");
        purse.Store("tv_crt", 1);
        Assert.That(purse.TryRebuild(Has(), Has(("tv_crt", 1)), out int bill) && bill == 0, "it comes out of storage for nothing");
        Assert.That(purse.TryRebuild(Has(("tv_crt", 1)), Has(), out bill) && bill == 0);
        Assert.That((purse.Cash, purse.Stored("tv_crt")), Is.EqualTo((100, 1)), "and goes back there, not into cash");
    }

    [Test]
    public void NothingChangesIfTheyCantAffordIt()
    {
        var purse = new Purse { Vault = 1 };
        Assert.That(purse.TryRebuild(Has(), Has(("tv_crt", 1)), out _), Is.False);
        Assert.That((purse.Cash, purse.InVan), Is.EqualTo((1, 0)));
    }

    /// <summary>However somebody shuffles their house about, they never end up with more than they started with.</summary>
    [Test]
    public void NobodyMakesMoneyByRebuilding()
    {
        var luck = new Random(3);
        string[] ids = { "tv_crt", "vcr", "watch", "couch", Shop.PieceOf(EdgeKind.Wall), Shop.PieceOf(EdgeKind.LockedDoor) };
        for (int round = 0; round < 300; round++)
        {
            var purse = new Purse { Vault = 3000 };
            purse.ReadBought("");
            var house = new Dictionary<string, int>();
            int Worth() => purse.Cash + house.Sum(t => t.Value * Shop.PriceOf(t.Key)) + purse.Storage.Sum(t => t.Value * Shop.PriceOf(t.Key));
            int start = Worth();
            for (int i = 0; i < 25; i++)
            {
                var next = ids.ToDictionary(id => id, _ => luck.Next(3)).Where(t => t.Value > 0).ToDictionary(t => t.Key, t => t.Value);
                if (purse.TryRebuild(house, next, out _)) house = next;
                Assert.That(Worth(), Is.LessThanOrEqualTo(start));
                Assert.That(purse.Vault, Is.GreaterThanOrEqualTo(0));
            }
        }
    }

    [Test]
    public void StorageAndBeltComeBackTheSameFromTheirText()
    {
        var purse = new Purse();
        purse.Store("tv_crt", 2);
        purse.Store("watch", 1);
        var again = new Purse();
        again.ReadStorage(purse.WriteStorage());
        Assert.That(again.WriteStorage(), Is.EqualTo(purse.WriteStorage()));
        var belt = new Dictionary<string, int>();
        foreach (var tool in Toolbelt.All) Toolbelt.Add(belt, tool.Id, 1);
        var read = new Dictionary<string, int>();
        Toolbelt.Read(Toolbelt.Write(belt), read);
        Assert.That(read, Is.EquivalentTo(belt));
    }

    static HouseLayout OneRoom(bool dog = true)
    {
        var house = new HouseLayout { Proved = true };
        for (int x = 3; x < 11; x++)
            for (int z = 3; z < 11; z++) house.Floors.Add(new Tile(x, z));
        for (int i = 3; i < 11; i++)
        {
            house.Edges.Add(new Edge(i, 3, true, i == 7 ? EdgeKind.FrontDoor : EdgeKind.Wall));
            house.Edges.Add(new Edge(i, 11, true, EdgeKind.Wall));
            house.Edges.Add(new Edge(3, i, false, EdgeKind.Wall));
            house.Edges.Add(new Edge(11, i, false, EdgeKind.Wall));
        }
        Catalog.Find("coffee_table").Place(house, new Vector3(7, 0, 8), 0);
        Catalog.Find("watch").Place(house, new Vector3(7, 0.45f, 8), 0);
        if (dog)
        {
            Catalog.Find(Dogs.Bed).Place(house, new Vector3(5, 0, 9.5f), 0);
            house.Dog = new DogDef(Dogs.Coats[0].id, "Rex");
        }
        house.Settle();
        return house;
    }

    /// <summary>The burglar's by the table in a uniform, with the owner in the room.</summary>
    static BreakIn Visit(float ownerYaw, bool steals, bool shoves, Action<BreakIn> before = null)
    {
        var job = new BreakIn(OneRoom()) { StartHour = 12, PoliceTake = 300 };
        job.GoUndercover("gas");
        job.OtherArrives(new Vector3(7, 0, 5), ownerYaw);
        bool done = false;
        for (float t = 0; t < 6; t += 0.05f)
        {
            job.MoveRobber(new Vector3(7, 0, 7.2f), 0, 0, 0, 0.05f);
            job.MoveOther(new Vector3(7, 0, t > 1 ? 5.9f : 5), ownerYaw, 0, 0, 0.05f);
            job.Look();
            if (t > 1.5f && !done) before?.Invoke(job);
            if (t <= 2 || done) continue;
            done = steals ? job.TryTake(0) : !shoves || job.TryShove();
        }
        return job;
    }

    [Test]
    public void AMeterReaderCantBeGrabbed()
    {
        var job = Visit(0, false, false);
        Assert.That((job.Undercover, job.WasMade, job.OtherGrabs()), Is.EqualTo((true, false, false)));
        Assert.That(job.TimesBitten, Is.Zero, "the dog leaves them alone too");
    }

    [Test]
    public void StealingInFrontOfTheOwnerBlowsIt()
    {
        var job = Visit(0, true, false, j => Assert.That(j.OtherGrabs(), Is.False, "not yet"));
        Assert.That((job.Undercover, job.WasMade, job.OtherGrabs()), Is.EqualTo((false, true, true)));
    }

    [Test]
    public void StealingBehindTheirBackDoesnt()
    {
        var job = Visit(180, true, false);
        Assert.That((job.Undercover, job.StateOf(EntityKind.Loot, 0)), Is.EqualTo((true, LootState.Pocketed)));
    }

    [Test]
    public void ShovingTheOwnerBlowsIt() => Assert.That(Visit(0, false, true).WasMade);

    /// <summary>The burglar stands by the table in a uniform for a while, with the owner watching them the whole time.</summary>
    static BreakIn Linger(float seconds, RobberFlags flags = 0, Action<HouseLayout> furnish = null)
    {
        var house = OneRoom(dog: false);
        furnish?.Invoke(house);
        var job = new BreakIn(house) { StartHour = 12, PoliceTake = 300 };
        job.GoUndercover("gas");
        job.OtherArrives(new Vector3(7, 0, 5), 0);
        for (float t = 0; t < seconds; t += 0.05f)
        {
            job.MoveRobber(new Vector3(7, 0, 7.2f), 0, 0, flags, 0.05f);
            job.MoveOther(new Vector3(7, 0, 5.9f), 0, 0, 0, 0.05f);
            job.Look();
        }
        return job;
    }

    [Test]
    public void HangingAroundWhereTheJobIsntBlowsIt()
    {
        Assert.That(Linger(BreakIn.DoubtIn * 0.6f).Undercover, Is.True, "not straight away");
        var job = Linger(BreakIn.DoubtIn + 2);
        Assert.That((job.Undercover, job.WasMade), Is.EqualTo((false, true)));
    }

    [Test]
    public void TheClipboardKeepsThemBelieving()
    {
        var job = Linger(BreakIn.DoubtIn + 2, RobberFlags.Checking);
        Assert.That((job.Undercover, job.Doubt), Is.EqualTo((true, 0f)));
    }

    [Test]
    public void NobodyWondersAboutTheGasManAtTheStove()
    {
        var job = Linger(BreakIn.DoubtIn + 2, furnish: h => Catalog.Find("stove").Place(h, new Vector3(8, 0, 8), 0));
        Assert.That((job.Undercover, job.WorkOrder), Is.EqualTo((true, "the stove")));
    }

    [Test]
    public void ItsQuickerInTheBedroom()
    {
        var job = Linger(BreakIn.PrivateDoubtIn + 1, furnish: h => Catalog.Find("bed").Place(h, new Vector3(5, 0, 8), 0));
        Assert.That(job.WasMade);
    }

    [Test]
    public void WithNothingToLookAtItsTheMeter() => Assert.That(Linger(0.1f).WorkOrder, Is.EqualTo("the meter by the front door"));

    [Test]
    public void ADogCatchesSomebodyWhoStandsThere()
    {
        var job = new BreakIn(OneRoom()) { StartHour = 12, PoliceTake = 300 };
        for (float t = 0; t < 90 && job.TimesBitten == 0; t += 0.05f)
        {
            float way = t % 2 < 1 ? 1 : -1;
            job.MoveRobber(new Vector3(7 + way * (t % 1), 0, 5), way * 90, 0, 0, 0.05f);
        }
        Assert.That(job.TimesBitten, Is.GreaterThan(0));
        Assert.That(job.Outcome, Is.Not.EqualTo(Outcome.Died), "nobody dies of it");
    }

    /// <summary>Two minutes of the dog's day in every house of ours, with a dog put in it.</summary>
    [Test]
    public void ADogStaysInsideTheLot()
    {
        for (int i = 0; i < StandIns.All.Count; i++)
        {
            var house = StandIns.All[i]();
            Catalog.Find(Dogs.House).Place(house, new Vector3(1.5f, 0, 1.5f), 0);
            house.Dog = new DogDef(Dogs.Coats[0].id, "Rex");
            house.Settle();
            var job = new BreakIn(house) { StartHour = 12, PoliceTake = 300 };
            if (!job.HasDog) continue;
            for (float t = 0; t < 120; t += 0.1f)
            {
                job.MoveRobber(new Vector3(7, 0, -4.5f), 0, 0, 0, 0.1f);
                var at = job.States[job.DogId].Position;
                Assert.That(at.X is > -4 and < 20 && at.Z is > -4 and < 20 && float.IsFinite(at.Y), $"house {i}, at {t:0.0} seconds, it was at {at}");
            }
        }
    }

    [Test]
    public void AnUpdateHasToBeSignedByUs()
    {
        Assert.That(Signed.IsOurs("9.9.9", new string('0', 64), 1, ""), Is.False);
        Assert.That(Signed.IsOurs("9.9.9", new string('0', 64), 1, Convert.ToBase64String(new byte[384])), Is.False);
        Assert.That(Signed.IsOurs("9.9.9", new string('0', 64), 1, "not base64!"), Is.False);
    }

    [Test]
    public void ACrashReportSaysNothingAboutWhoSentIt()
    {
        string said = Scrub.Clean("at C:\\Users\\Maria Lopez\\AppData\\x.log and C:/Users/Maria/y, /home/maria/z, https://my.house/a?token=1, 10.0.0.7:5180, m@house.com, " +
            "abcdefghij0123456789ABCDEFGHIJKLMNOPQRSTUV, 123456789012345678, " + Environment.MachineName);
        foreach (string secret in new[] { "maria", "lopez", "my.house", "10.0.0", "house.com", "abcdefghij", "1234567890", Environment.MachineName }) Assert.That(said.ToLowerInvariant(), Does.Not.Contain(secret.ToLowerInvariant()));
        string stack = "WhileYouWereOut.Play.Builder.Update () (at <0f3a2b>:0)\n0x00007FFB5C2D1234 (UnityPlayer) UnityMain";
        Assert.That(Scrub.Clean(stack), Is.EqualTo(stack), "and leaves the useful part alone");
    }

    [Test]
    public void ARadioPlaysOneOfItsStationsAndOldTapesKeepTheirNumbers()
    {
        var house = OneRoom();
        var at = house.Start + new Vector3(0, 0, 1);
        Catalog.Find("boombox").Place(house, at, 0);
        house.Settle();
        var job = new BreakIn(house, living: true);
        job.States[0].Position = at;
        int radio = job.Appliances.FindIndex(a => a.Id == "boombox");
        Assert.That(radio, Is.EqualTo(job.Appliances.Count - 1), "radios come last");
        Assert.That(job.TryUse(radio), Is.True, "turns on");
        for (int station = 0; station < Appliance.Stations; station++) Assert.That(job.TryChangeChannel(radio, station), Is.True, $"station {station}");
        Assert.That(job.TryChangeChannel(radio, Appliance.Stations), Is.False, "there's no fifth station");
        Assert.That(Appliance.Of("boombox").CanBe(Appliance.OnChannel(Appliance.Stations - 1)), Is.True);
        Assert.That(Appliance.Of("boombox").CanBe(Appliance.OnChannel(Appliance.Stations)), Is.False);
        Assert.That(Appliance.Of("stereo_system").IsRadio && Appliance.Of("stereo_system").Electric, Is.True);
        // On a tape from before, the boombox was only loot. Everything up to the dog's treat has the number it had then.
        int radios = job.Entities.Count(e => e.Kind == EntityKind.Appliance && job.KindOf(e.Index).IsRadio);
        Assert.That(job.TreatId, Is.EqualTo(job.Entities.Length - radios - 1), "the radios come after everything that was on the old tapes");
        Assert.That(job.Id(EntityKind.Appliance, radio), Is.GreaterThan(job.TreatId));
    }

    // The police who come when they're called (#14)

    /// <summary>Somebody in a house with the police called on them, at night, doing what this says until it's over or a while's gone by.</summary>
    static BreakIn Responded(Vector3 at, RobberFlags flags, float seconds = 120)
    {
        var job = new BreakIn(OneRoom(dog: false)) { StartHour = 2, PoliceTake = 300 };
        job.HearAlarm(0, 3);
        for (float t = 0; t < seconds && !job.Over; t += 0.05f) job.MoveRobber(at, 0, 0, flags, 0.05f);
        return job;
    }

    [Test]
    public void ThePoliceDontArrestAnybodyJustByPullingUp()
    {
        var job = Responded(new Vector3(7, 0, 7), 0, 4);
        Assert.That((job.Over, job.PoliceHere), Is.EqualTo((false, true)), "they've only just got here");
    }

    [Test]
    public void TheyComeInAndCuffSomebodyStandingInTheOpen()
    {
        var job = Responded(new Vector3(7, 0, 7), 0);
        Assert.That((job.Outcome, job.CauseOfDeath), Is.EqualTo((Outcome.Busted, BreakIn.Cuffed)));
        Assert.That(job.Time, Is.GreaterThan(5), "it takes them a moment to get out and come in");
        Assert.That(job.CopsOnTo);
        Assert.That(job.Log.Any(l => l.Text == "The police got here"));
    }

    [Test]
    public void SomebodyWhoStaysHiddenIsGivenUpOn()
    {
        // Crouched in the dark in a corner, out of reach of anybody's flashlight from the middle of the room.
        var job = Responded(new Vector3(3.4f, 0, 10.6f), RobberFlags.Crouched, 150);
        Assert.That(job.Outcome, Is.EqualTo(Outcome.InProgress), job.CauseOfDeath);
        Assert.That(job.PoliceGaveUp, "they searched, found nobody, and left");
        Assert.That(job.CopsOnTo, Is.False);
    }

    [Test]
    public void TheyOpenTheDoorsTheyComeTo()
    {
        var job = Responded(new Vector3(7, 0, 7), 0);
        int front = job.Doors.FindIndex(d => d.Kind == EdgeKind.FrontDoor);
        Assert.That(job.IsOpen(front), "the front door's open now");
    }

    [Test]
    public void OnlyWhoeverKeepsTheTimeSaysTheyCuffedSomebody()
    {
        var job = new BreakIn(OneRoom(dog: false)) { StartHour = 2 }; // a game that hears it from a server
        job.HearAlarm(0, 3);
        for (float t = 0; t < 60; t += 0.05f) job.MoveRobber(new Vector3(7, 0, 7), 0, 0, 0, 0.05f);
        Assert.That(job.Over, Is.False);
        Assert.That(job.Cops.Any(c => c.State == (int)CopMode.Cuffing), "they've got their hands on them, though");
    }

    [Test]
    public void YouCanWalkInTheFrontOfAnyShopThatsOpen()
    {
        foreach (var shop in Business.TheBanks)
        {
            var house = shop.Layout();
            house.WalkIn();
            Assert.That(house.TryGetFrontDoor(out var door, out _), shop.Id);
            Assert.That(house.IsInside(house.Start), Is.False, shop.Id + ": on the doorstep, not in the shop");
            Assert.That(new Vector3(house.Start.X - door.Center.X, 0, house.Start.Z - door.Center.Z).Length(), Is.LessThan(1.2f), shop.Id);
            var job = new BreakIn(house) { StartHour = shop.Opens + 1, PoliceTake = 300 };
            job.StartShift();
            job.MoveRobber(house.Start, 0, 0, 0, 0.05f);
            Assert.That(job.TryUseDoor(job.Doors.FindIndex(d => d.Kind == EdgeKind.FrontDoor)), shop.Id + ": the door opens from there");
        }
    }

    [Test]
    public void APatrolOnlySeesIntoAHouseFromCloseBy()
    {
        bool Sees(float back)
        {
            var house = OneRoom(dog: false);
            foreach (var edge in house.Edges.Where(e => e.AlongX && e.Z == 3 && e.X == 9).ToList())
            {
                house.Edges.Remove(edge);
                house.Edges.Add(new Edge(edge.X, 3, true, EdgeKind.Window));
            }
            house.Settle();
            var job = new BreakIn(house) { StartHour = 2, PoliceTake = 300 };
            job.PutOnBeat(0, new Patrols(4));
            job.MoveRobber(new Vector3(9.5f, 0, 6), 0, 0, RobberFlags.Light, 0.05f);
            // Straight out from the window, looking in, clear of their van.
            var (corner, lotYaw) = Road.Lot(0);
            float turn = -lotYaw * MathF.PI / 180;
            var spot = new Vector2(9.5f, 3 - back);
            var street = corner + new Vector2(spot.X * MathF.Cos(turn) - spot.Y * MathF.Sin(turn), spot.X * MathF.Sin(turn) + spot.Y * MathF.Cos(turn));
            var officer = new Officer { Kind = PatrolKind.OnFoot, X = street.X, Z = street.Y, Yaw = HouseLayout.YawOf(Vector3.UnitZ) + lotYaw };
            var sees = typeof(BreakIn).GetMethod("Sees", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            return (bool)sees.Invoke(job, new object[] { officer });
        }
        Assert.That(Sees(18), Is.False, "from most of a lot away (issue 23)");
    }
}
