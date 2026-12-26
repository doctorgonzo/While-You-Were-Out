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

    [Test]
    public void AnyDogCanBePettedUnlessItsAngry()
    {
        var job = new BreakIn(OneRoom()) { StartHour = 12, PoliceTake = 300 };
        var said = new List<string>();
        job.Did += said.Add;
        void Stand(float ahead) // this far in front of its nose, or behind it
        {
            var dog = job.Dog;
            var at = dog.Position + HouseLayout.Facing(dog.Yaw) * ahead;
            job.MoveRobber(at, HouseLayout.YawOf(dog.Position - at), 0, 0, 0.05f);
        }
        for (int i = 0; i < 1200 && (job.DogIs == DogMode.Asleep || job.DogThinks != BreakIn.DogMind.Round); i++) job.MoveRobber(new Vector3(-50, 0, -50), 0, 0, 0, 0.05f);
        Stand(-0.8f);
        Assert.That(job.TryPet(), "a stranger's dog");
        Assert.That((job.DogThinks, said.Contains("pet")), Is.EqualTo((BreakIn.DogMind.Pet, true)));
        for (int i = 0; i < 60; i++) Stand(0.8f);
        Assert.That((job.DogThinks, job.TimesBitten), Is.EqualTo((BreakIn.DogMind.Pet, 0)), "it's looking right at them, and doesn't mind");
        for (int i = 0; i < 300 && !job.DogIsAngry; i++) Stand(0.8f);
        Assert.That(job.DogIsAngry, "it doesn't last");
        Assert.That(job.CanPet, Is.False, "not now");

        job.HearDog(BreakIn.DogMind.Drugged, job.Dog, job.Dog.Position);
        Stand(0.8f);
        Assert.That(job.TryPet(), "asleep");
        Assert.That(job.DogThinks, Is.EqualTo(BreakIn.DogMind.Drugged), "and it stays asleep");
    }

    [Test]
    public void ADogBarksAtARingingPhoneAndStillSeesYou()
    {
        var house = OneRoom();
        Catalog.Find("phone_wall").Place(house, new Vector3(9, 1.4f, 3.1f), 0);
        house.Settle();
        var job = new BreakIn(house) { StartHour = 12, PoliceTake = 300 };
        var away = new Vector3(-50, 0, -50);
        void Wait(float seconds, bool rings, Action each = null)
        {
            for (float t = 0; t < seconds; t += 0.05f)
            {
                if (rings) job.PhoneRings();
                job.MoveRobber(away, 0, 0, 0, 0.05f);
                each?.Invoke();
            }
        }
        Wait(60, false, () => Assert.That(job.DogIs, Is.Not.EqualTo(DogMode.Barking)));
        for (int i = 0; i < 4000 && job.DogIs != DogMode.Asleep; i++) Wait(0.05f, false);
        Assert.That(job.DogIs, Is.EqualTo(DogMode.Asleep), "it never has a nap");

        var did = new HashSet<DogMode>();
        Wait(0.1f, true);
        var was = job.Dog.Position;
        Wait(Phones.RingsFor, true, () => did.Add(job.DogIs));
        Assert.That(did, Is.EquivalentTo(new[] { DogMode.Barking, DogMode.Sitting }), "it barks at each ring");
        Assert.That((job.Dog.Position, job.DogIsAngry), Is.EqualTo((was, false)));
        var phone = house.Loot.First(l => Catalog.IsPhone(l.Id)).Position;
        Assert.That(Vector3.Dot(HouseLayout.Facing(job.Dog.Yaw), Vector3.Normalize((phone - was) with { Y = 0 })), Is.GreaterThan(0.9f), "it isn't looking at the phone");
        Wait(4, false);
        Assert.That(job.DogThinks, Is.Not.EqualTo(BreakIn.DogMind.Bell), "it's stopped");
        Wait(40, false, () => Assert.That(job.DogIs, Is.Not.EqualTo(DogMode.Asleep), "that woke it up"));

        // Somebody right in front of it is more interesting than the phone.
        for (int i = 0; i < 100 && !job.DogIsAngry; i++)
        {
            job.PhoneRings();
            var at = job.Dog.Position + HouseLayout.Facing(job.Dog.Yaw) * 1.2f;
            job.MoveRobber(at, 0, 0, 0, 0.05f);
        }
        Assert.That(job.DogIsAngry);
        job.PhoneRings();
        Assert.That(job.DogIsAngry, "and it doesn't forget about them");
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
        Assert.That(job.TryChangeChannel(radio, Appliance.Stations), Is.False, "there's no station past the last one");
        Assert.That(Appliance.Of("boombox").CanBe(Appliance.OnChannel(Appliance.Stations - 1)), Is.True);
        Assert.That(Appliance.Of("boombox").CanBe(Appliance.OnChannel(Appliance.Stations)), Is.False);
        Assert.That(Appliance.Of("stereo_system").IsRadio && Appliance.Of("stereo_system").Electric, Is.True);
        // On a tape from before, the boombox was only loot. Everything up to the dog's treat has the number it had then.
        int radios = job.Entities.Count(e => e.Kind == EntityKind.Appliance && job.KindOf(e.Index).IsRadio);
        int rivals = BreakIn.MostRobbers - 1; // and then room for more burglars (issue 34)
        int all = job.Entities.Length - (BreakIn.MostPeople - BreakIn.MostRobbers); // and customers, after everything
        Assert.That(job.TreatId, Is.EqualTo(all - radios - rivals - 1 - 1), "the radios come after everything that was on the old tapes");
        Assert.That(job.Entities.Skip(all - rivals - 1).Take(rivals).All(e => e.Kind == EntityKind.Robber), "and the other burglars after them");
        Assert.That(job.Entities[all - 1].Kind, Is.EqualTo(EntityKind.PhoneLine), "and then the phone line, in a house with no alarm");
        Assert.That(job.Id(EntityKind.Appliance, radio), Is.GreaterThan(job.TreatId));
    }

    // The police who come when they're called (#14)

    /// <summary>Somebody in a house with the police called on them, at night, doing what this says until it's over or a while's gone by.</summary>
    internal static BreakIn Responded(Vector3 at, RobberFlags flags, float seconds = 120)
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

    /// <summary>A room on the ground with one over it, and a spiral up from the foot at (5, 5).</summary>
    static HouseLayout Spiral(int turn)
    {
        var house = OneRoom(dog: false);
        for (int x = 3; x < 11; x++)
            for (int z = 3; z < 11; z++) house.Floors.Add(new Tile(x, z, 1));
        house.Stairs.Add(new Stairs(new Tile(5, 5), turn, spiral: true));
        HouseRules.Tidy(house);
        return house;
    }

    [Test]
    public void SpiralStairsGoRoundASquareAndComeOutOverTheirFoot()
    {
        var stairs = new Stairs(new Tile(5, 5), 0, spiral: true);
        Assert.That(stairs.Tiles, Is.EqualTo(new[] { new Tile(5, 5), new Tile(5, 4), new Tile(6, 4), new Tile(6, 5) }));
        Assert.That(stairs.Entry, Is.EqualTo(new Tile(5, 6)));
        Assert.That(stairs.Exit, Is.EqualTo(new Tile(5, 5, 1)));
        var house = Spiral(0);
        Assert.That(house.Floors, Does.Contain(new Tile(5, 5, 1)), "the landing at the top stays");
        Assert.That(house.Floors, Does.Not.Contain(new Tile(6, 5, 1)), "the rest of it's open above");
        Assert.That(HouseFile.Read(HouseFile.Write(house)).Stairs.Single().Spiral, "it's still a spiral once it's saved");
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void SpiralStairsClimbAllTheWayRound(int turn)
    {
        var house = Spiral(turn);
        var stairs = house.Stairs.Single();
        var job = new BreakIn(house);
        var solids = (Solids)typeof(BreakIn).GetProperty("Solid", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(job);
        // On round, a little in from the rim, never higher than a step at a time.
        float was = 0;
        for (int degrees = 6; degrees < 360; degrees += 12)
        {
            var (x, z) = (MathF.Sin(-degrees * MathF.PI / 180) * 0.7f, MathF.Cos(-degrees * MathF.PI / 180) * 0.7f);
            var way = new Vector3(x, 0, z);
            for (int i = 0; i < turn; i++) way = new Vector3(way.Z, 0, -way.X);
            float height = solids.Support(stairs.Center + way + Vector3.UnitY * (was + 0.05f));
            Assert.That(height - was, Is.InRange(-0.01f, 0.25f), $"turn {turn}, {degrees} degrees round");
            was = height;
        }
        Assert.That(was, Is.GreaterThan(2.7f), "most of the way up a story");

        var mapType = typeof(BreakIn).Assembly.GetTypes().Single(t => t.Name == "DogMap");
        var map = Activator.CreateInstance(mapType, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, null, new object[] { job, solids, false }, null);
        var next = mapType.GetMethod("Next", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        IEnumerable<Tile> From(Tile t) => (IEnumerable<Tile>)next.Invoke(map, new object[] { t });
        var way2 = new List<Tile> { stairs.Entry }.Concat(stairs.Tiles).Append(stairs.Exit).ToList();
        for (int i = 0; i + 1 < way2.Count; i++)
        {
            Assert.That(From(way2[i]), Does.Contain(way2[i + 1]), $"turn {turn}: up from {way2[i]}");
            Assert.That(From(way2[i + 1]), Does.Contain(way2[i]), $"turn {turn}: down from {way2[i + 1]}");
        }
    }

    static string Says(Referee referee, Vector3 at, RobberFlags flags = RobberFlags.None, float dt = 0.1f) =>
        referee.Hear(FormattableString.Invariant($"move {dt} {at.X} {at.Y} {at.Z} 0 0 {(int)flags}\n"), 100);

    static Vector3 FeetOf(Referee referee) => referee.Job.States[referee.Job.Me.Id].Position;

    /// <summary>What's put down upstairs stays upstairs, unless there's a hole to drop it down.</summary>
    [Test]
    public void NothingGoesThroughTheFloorWhenItsPutDown()
    {
        var house = Spiral(0);
        Catalog.Find("vcr").Place(house, new Vector3(9.5f, 3, 9.5f), 0);
        house.Settle();
        int vcr = house.Loot.FindIndex(l => l.Id == "vcr");
        string Drop(float x, float y, float z, Vector3 from)
        {
            var referee = new Referee(house, false, 2, "", 600);
            referee.StartAt(from, 0);
            referee.Job.States[referee.Job.Id(EntityKind.Loot, vcr)].Position = from + new Vector3(0, 0, 0.6f);
            Assert.That(referee.Job.TryTake(vcr), "in hand");
            referee.Hear(FormattableString.Invariant($"drop {x} {y} {z} 0\n"), 100);
            var at = referee.Job.States[referee.Job.Id(EntityKind.Loot, vcr)].Position;
            return referee.Job.StateOf(EntityKind.Loot, vcr) == LootState.Loose ? FormattableString.Invariant($"{at.Y:0}") : "held";
        }
        var upstairs = new Vector3(9.5f, 3, 9.5f);
        Assert.That(Drop(9.5f, 0, 8.9f, upstairs), Is.EqualTo("held"), "not to the room underneath");
        Assert.That(Drop(9.5f, 3, 8.9f, upstairs), Is.EqualTo("3"));
        Assert.That(Drop(6.5f, 0, 5.5f, new Vector3(7.5f, 3, 5.5f)), Is.EqualTo("0"), "down the stairs is fine");
        Assert.That(Drop(9.5f, 0, 8.9f, upstairs with { Y = 0 }), Is.EqualTo("0"));
    }

    [Test]
    public void NobodyComesUpThroughACeiling()
    {
        var referee = new Referee(Spiral(0), false, 2, "", 600);
        var under = new Vector3(9.5f, 0, 9.5f); // in the room, well away from the stairs, with the floor of the one above overhead
        referee.StartAt(under, 0);
        Assert.That(Says(referee, under), Does.Not.Contain("back "));

        Assert.That(Says(referee, under + Vector3.UnitY * 3), Does.Contain("back "), "by saying they're standing on the floor above");
        Assert.That(Says(referee, under + Vector3.UnitY * 2.7f), Does.Contain("back "), "or near enough to step up onto it");
        // A bit at a time, with nothing under them.
        for (float up = 0.3f; up < 3.3f; up += 0.3f) Says(referee, under + Vector3.UnitY * up);
        Assert.That(FeetOf(referee).Y, Is.Zero, "or by floating up");
        // In a jump that goes on going up.
        float highest = 0;
        for (int i = 0; i < 40; i++)
        {
            Says(referee, under + Vector3.UnitY * 2, RobberFlags.Airborne, 0.02f);
            highest = Math.Max(highest, FeetOf(referee).Y);
        }
        Assert.That(highest, Is.InRange(0.5f, 1.25f), "a jump is a jump, and no more");

        // Off the top of something tall, a jump would get their feet to within a step of it. There'd be no room for the rest of them.
        referee = new Referee(Spiral(0), false, 2, "", 600);
        referee.StartAt(under + Vector3.UnitY * 1.6f, 0);
        for (int i = 0; i < 15; i++) Says(referee, under + Vector3.UnitY * 2.62f, RobberFlags.Airborne, 0.02f);
        Assert.That(FeetOf(referee).Y, Is.InRange(2, 3 - Solids.StepUp - 0.04f), "up, and not that far up");
        Assert.That(Says(referee, under + Vector3.UnitY * 2.7f, RobberFlags.Airborne, 0.02f), Does.Contain("back "), "so there's no landing on it");
        Assert.That(Says(referee, under + Vector3.UnitY * 3), Does.Contain("back "), "and no stepping up onto it from there");
        Assert.That(FeetOf(referee).Y, Is.LessThan(3 - Solids.StepUp));
    }

    /// <summary>Whoever lives there is held to the same walls and ceilings as whoever's robbing them.</summary>
    [Test]
    public void NeitherDoesTheOwner()
    {
        Referee Home(HouseLayout house, Vector3 at)
        {
            var home = new Referee(house, false, 2, "", 600);
            home.WalkIn(at, 0);
            return home;
        }
        string Move(Referee referee, Vector3 to, float dt = 0.1f) => referee.HearOwner(FormattableString.Invariant($"move {dt} {to.X} {to.Y} {to.Z} 0 0 0\n"), dt, out _);

        var under = new Vector3(9.5f, 0, 9.5f);
        var referee = Home(Spiral(0), under);
        Assert.That(referee.Job.Other.Position, Is.EqualTo(under));
        Assert.That(Move(referee, under), Does.Not.StartWith("back"));
        Assert.That(Move(referee, under + Vector3.UnitY * 3), Does.StartWith("back"), "not up through the ceiling");
        Assert.That(referee.Job.Other.Position.Y, Is.LessThan(1.4f));

        referee = Home(Spiral(0), new Vector3(3.6f, 0, 8.5f));
        foreach (float x in new[] { 3.4f, 3.1f, 2.8f, 2.4f, 2f }) Move(referee, new Vector3(x, 3.2f, 8.5f));
        Assert.That(referee.Job.Other.Position.X, Is.GreaterThan(3), "or out through a wall that isn't there upstairs");

        // They still get upstairs, and can jump once they're there.
        var stairs = new Stairs(new Tile(5, 5), 0, spiral: true);
        var solids = new Solids(new BreakIn(Spiral(0)));
        referee = Home(Spiral(0), stairs.Entry.Center);
        var feet = stairs.Entry.Center;
        foreach (var next in stairs.Tiles.Select(t => t.Center).Append(new Vector3(5.5f, 3, 5.5f)).Append(new Vector3(4.5f, 3, 5.5f)))
            for (; (next with { Y = 0 } - feet with { Y = 0 }).Length() > 0.01f;)
            {
                var way = next with { Y = 0 } - feet with { Y = 0 };
                feet += way * Math.Min(1, 0.25f / way.Length());
                feet.Y = solids.Support(feet);
                Assert.That(Move(referee, feet), Does.Not.StartWith("back"), $"on the way up at {feet}");
            }
        Assert.That(referee.Job.Other.Position.Y, Is.EqualTo(3).Within(0.1f), "up the stairs is fine");
        for (int i = 0; i < 4; i++) Assert.That(Move(referee, feet + Vector3.UnitY * 0.25f * i, 0.05f), Does.Not.StartWith("back"), "and so is a jump");
    }

    [Test]
    public void SayingTheyreAStoryUpIsNoWayThroughAWallOrOntoTheRoof()
    {
        var referee = new Referee(Spiral(0), false, 2, "", 600);
        referee.StartAt(new Vector3(1.4f, 0, 8.5f), 0); // out in the yard, beside the house
        string told = "";
        foreach (float x in new[] { 1.4f, 1.9f, 2.4f, 2.9f, 3.4f }) told = Says(referee, new Vector3(x, 3.2f, 8.5f));
        Assert.That(told, Does.Contain("back "), "the wall's still there");
        Assert.That(FeetOf(referee).X, Is.LessThan(3), "so they're still outside it");
        Assert.That(FeetOf(referee).Y, Is.LessThan(0.1f), "and on the ground");
    }

    [Test]
    public void ClimbingThroughAWindowIsASwingOverTheSillAndNoWayUpstairs()
    {
        Referee AtTheWindow()
        {
            var house = Spiral(0);
            house.Edges.RemoveAll(e => e.X == 11 && e.Z == 8 && !e.AlongX);
            house.Edges.Add(new Edge(11, 8, false, EdgeKind.Window));
            house.Settle();
            var referee = new Referee(house, false, 2, "", 600);
            referee.StartAt(new Vector3(10.4f, 0, 8.5f), 0);
            Assert.That(referee.Hear("window 0\n", 100), Does.Not.Contain("back "), "it breaks");
            Assert.That(referee.Hear("climb 0\n", 100), Does.Not.Contain("back "), "and they start through it");
            return referee;
        }

        // The way a game does it: across in most of a second, up about a meter in the middle.
        var referee = AtTheWindow();
        for (int i = 1; i <= 8; i++)
            Assert.That(Says(referee, new Vector3(10.4f + 1.25f * i / 8, MathF.Sin(i / 8f * MathF.PI) * 0.98f, 8.5f), RobberFlags.Airborne), Does.Not.Contain("back "), $"step {i} of the climb");
        Assert.That(FeetOf(referee).X, Is.GreaterThan(11.5f), "they're outside");
        Assert.That(FeetOf(referee).Y, Is.LessThan(0.2f), "and on the ground");

        // Saying they're on the floor upstairs in the middle of it gets them nowhere.
        referee = AtTheWindow();
        Assert.That(Says(referee, new Vector3(10.5f, 3, 8.5f), RobberFlags.Airborne), Does.Contain("back "), "not up through the ceiling");
        Assert.That(Says(referee, new Vector3(10.5f, 3, 8.5f)), Does.Contain("back "), "however they say it");
        Assert.That(FeetOf(referee).Y, Is.LessThan(1.2f), "a climb only goes as high as a climb goes");
    }

    [Test]
    public void ABinAClimbAndAJumpTogetherAreNoWayUpFromTheYard()
    {
        // Each of these is believed by itself: there are bins to stand on outside, a climb swings anybody up a meter, and a jump is a jump.
        // One on top of the other used to add up to the floor upstairs.
        var yard = new Vector3(11.6f, 0, 8.5f);
        Referee HangingInTheWindow()
        {
            var house = Spiral(0);
            house.Edges.RemoveAll(e => e.X == 11 && e.Z == 8 && !e.AlongX);
            house.Edges.Add(new Edge(11, 8, false, EdgeKind.Window));
            house.Settle();
            var referee = new Referee(house, false, 2, "", 600);
            referee.StartAt(yard, 0);
            Assert.That(Says(referee, yard + Vector3.UnitY * 1.39f, dt: 0.05f), Does.Not.Contain("back "), "up on a bin");
            Assert.That(referee.Hear("window 0\n", 100), Does.Not.Contain("back "));
            Assert.That(referee.Hear("climb 0\n", 100), Does.Not.Contain("back "));
            for (int i = 0; i < 5; i++) Says(referee, yard + Vector3.UnitY * 2.49f, dt: 0.3f); // at the top of the swing until the climb's over
            return referee;
        }

        var referee = HangingInTheWindow();
        var upstairs = new Vector3(10.5f, 3, 8.5f);
        Assert.That(Says(referee, upstairs, RobberFlags.Airborne, 0.25f), Does.Contain("back "), "a jump in through the window, onto the floor upstairs");
        Assert.That(Says(referee, upstairs), Does.Contain("back "), "or just saying they're stood on it");
        Assert.That(FeetOf(referee).Y, Is.LessThan(3 - Solids.StepUp));

        // Nor straight up beside the wall, to come down on top of the house.
        referee = HangingInTheWindow();
        for (int i = 0; i < 3; i++) Says(referee, yard + Vector3.UnitY * 3.3f, RobberFlags.Airborne, 0.1f);
        Assert.That(FeetOf(referee).Y, Is.LessThan(3 - Solids.StepUp), "a jump after a climb starts from where the climb did");
        Says(referee, new Vector3(10.5f, 3.3f, 8.5f), RobberFlags.Airborne, 0.1f);
        Says(referee, upstairs);
        Assert.That(FeetOf(referee).Y, Is.LessThan(3 - Solids.StepUp), "so there's no coming down on it");
    }

    [Test]
    public void TheSideOfTheStairsIsNoWayOntoTheFloorUpstairs()
    {
        var plain = Spiral(0);
        var stairs = plain.Stairs.Single();
        Vector3 Round(int degrees) => stairs.Center + new Vector3(MathF.Sin(-degrees * MathF.PI / 180) * 0.7f, 0, MathF.Cos(-degrees * MathF.PI / 180) * 0.7f);
        (Referee referee, Vector3 at) OnTheStairs(HouseLayout house, float lowest, float highest, float lookFrom)
        {
            var referee = new Referee(house, false, 2, "", 600);
            var solids = (Solids)typeof(BreakIn).GetProperty("Solid", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(referee.Job);
            for (int degrees = 6; degrees < 360; degrees += 2)
            {
                var at = Round(degrees);
                at.Y = solids.Support(at + Vector3.UnitY * lookFrom);
                if (at.Y < lowest || at.Y > highest) continue;
                referee.StartAt(at, 0);
                return (referee, at);
            }
            throw new InvalidOperationException("the stairs are never that high");
        }

        // Halfway up, a hop sideways used to end on the floor beside the top of the stairs: the stairwell has no ceiling to stop it.
        var (referee, from) = OnTheStairs(plain, 1.5f, 1.8f, 1.6f);
        var beside = new Vector3(from.X < stairs.Center.X ? 4.5f : 7.5f, 3, from.Z);
        Assert.That(plain.Floors, Does.Contain(Tile.At(beside)), "there's floor there to land on");
        Assert.That(Says(referee, beside, RobberFlags.Airborne, 0.25f), Does.Contain("back "), "a hop from halfway up");
        Assert.That(FeetOf(referee).Y, Is.LessThan(3 - Solids.StepUp));

        // From the last few steps it's a step up, as it is for anybody. A wall that's only built upstairs is still a wall.
        (referee, from) = OnTheStairs(plain, 2.66f, 2.78f, 2.6f);
        beside = new Vector3(from.X < stairs.Center.X ? 4.5f : 7.5f, 3, from.Z);
        Assert.That(Says(referee, beside, dt: 0.25f), Does.Not.Contain("back "), "off the side of the top steps");
        Assert.That(FeetOf(referee).Y, Is.EqualTo(3).Within(0.01f));

        var walled = Spiral(0);
        walled.Edges.Add(new Edge(from.X < stairs.Center.X ? 5 : 7, (int)MathF.Floor(from.Z), false, EdgeKind.Wall, 1));
        walled.Settle();
        (referee, from) = OnTheStairs(walled, 2.66f, 2.78f, 2.6f);
        Assert.That(Says(referee, beside, dt: 0.25f), Does.Contain("back "), "through a wall that's only upstairs");
        Assert.That(Says(referee, new Vector3(beside.X, from.Y, beside.Z), dt: 0.25f), Does.Contain("back "), "however high they say they are");
        Assert.That(MathF.Floor(FeetOf(referee).X), Is.EqualTo(MathF.Floor(from.X)), "they're still on the stairs");
    }

    [Test]
    public void StairsStillTakeSomebodyUpAStoryEvenInOneLongStride()
    {
        var house = Spiral(0);
        var stairs = house.Stairs.Single();
        var referee = new Referee(house, false, 2, "", 600);
        var solids = (Solids)typeof(BreakIn).GetProperty("Solid", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(referee.Job);
        Vector3 Round(int degrees) => stairs.Center + new Vector3(MathF.Sin(-degrees * MathF.PI / 180) * 0.7f, 0, MathF.Cos(-degrees * MathF.PI / 180) * 0.7f);
        // Round the post the way a game goes: a little at a time, at whatever height the steps are there.
        referee.StartAt(stairs.Entry.Center, 0);
        for (int degrees = 6; degrees < 360; degrees += 6)
        {
            var next = Round(degrees);
            next.Y = solids.Support(next + Vector3.UnitY * (FeetOf(referee).Y + 0.05f));
            Assert.That(Says(referee, next), Does.Not.Contain("back "), $"{degrees} degrees round");
        }
        Assert.That(Says(referee, stairs.Exit.Center), Does.Not.Contain("back "));
        Assert.That(FeetOf(referee).Y, Is.EqualTo(3).Within(0.01f), "up on the landing");

        // A game that froze for a moment a third of the way up says where it is now, all at once.
        var partWay = Round(120);
        partWay.Y = solids.Support(partWay + Vector3.UnitY * 1.2f);
        Assert.That(partWay.Y, Is.InRange(0.9f, 1.3f));
        referee = new Referee(house, false, 2, "", 600);
        referee.StartAt(partWay, 0);
        Assert.That(Says(referee, new Vector3(4.5f, 3, 4.5f), dt: 0.3f), Does.Contain("back "), "the stairs don't go to the floor beside them");
        Assert.That(Says(referee, stairs.Exit.Center, dt: 0.3f), Does.Not.Contain("back "), "they go to the top of the stairs");
        Assert.That(FeetOf(referee).Y, Is.EqualTo(3).Within(0.01f));
    }

    [Test]
    public void AVaultShowsAStackForEveryThousandUpToTwenty() // issue 31
    {
        Assert.That(HouseLayout.StacksFor(0), Is.EqualTo(0));
        Assert.That(HouseLayout.StacksFor(-50), Is.EqualTo(0));
        Assert.That(HouseLayout.StacksFor(1), Is.EqualTo(1));
        Assert.That(HouseLayout.StacksFor(1000), Is.EqualTo(1));
        Assert.That(HouseLayout.StacksFor(1001), Is.EqualTo(2));
        Assert.That(HouseLayout.StacksFor(5_000_000), Is.EqualTo(20));
        var broke = new HouseLayout { VaultCash = 0 };
        Assert.That(broke.VaultEmpty, Is.True);
        broke.VaultShown = 3; // online, what the server says wins
        Assert.That(broke.VaultStacks, Is.EqualTo(3));
    }

    [Test]
    public void ShopsSellTheirOwnToolsForLessThanThePhone()
    {
        var hardware = Toolbelt.SoldAt(Business.Find("hardware", true)).ToList();
        Assert.That(hardware.Select(t => t.Id), Does.Not.Contain(Toolbelt.Steak).And.Not.Contain(Toolbelt.Charge).And.Contain(Toolbelt.Picks).And.Contain(Toolbelt.Brick));
        Assert.That(hardware, NUnit.Framework.Has.Count.EqualTo(Toolbelt.All.Length - 2));
        foreach (var food in new[] { Business.Grocery, Business.Gas })
            Assert.That(Toolbelt.SoldAt(food).Where(t => !t.IsSnack).Select(t => t.Id), Is.EqualTo(new[] { Toolbelt.Steak }), food.Name); // and their food (Issue 26)
        Assert.That(Toolbelt.SoldAt(Business.Find("barber", true)), Is.Empty);
        Assert.That(Toolbelt.SoldAt(null), Is.Empty);
        Assert.That(Toolbelt.All.All(t => Toolbelt.StorePrice(t) < t.Price && Toolbelt.StorePrice(t) > 0));
        var visit = new BreakIn(OneRoom(dog: false), shopping: true);
        Assert.That(visit.Shopping && visit.Living && visit.Proving && visit.HandsOff, "in to buy something, hands off");
    }

    [Test]
    public void ASmokeMachineFillsTheRoomAndBlindsWithoutHurting()
    {
        var house = OneRoom(dog: false);
        var plate = new Tile(5, 5);
        var smoke = new Gear(GearKind.Smoke, new Tile(10, 10), 0);
        house.Plates.Add(plate);
        house.Gears.Add(smoke);
        house.Wires.Add(new Wire(new Node(plate, Node.OnFloor), smoke.Node));
        house.Settle();
        Assert.That(smoke.Fills && !smoke.Sends && smoke.Listens);
        Assert.That(HouseFile.Read(HouseFile.Write(house)).Gears.Single().Kind, Is.EqualTo(GearKind.Smoke), "it's still a smoke machine once it's saved");

        var job = new BreakIn(house) { StartHour = 2 };
        for (float t = 0; t < 1; t += 0.05f) job.MoveRobber(plate.Center, 0, 0, 0, 0.05f);
        for (float t = 0; t < 25; t += 0.05f) job.MoveRobber(new Vector3(8.5f, 0, 8.5f), 0, 0, 0, 0.05f);
        Assert.That(job.InSmoke, "it got as far as the middle of the room");
        Assert.That(job.InGas, Is.False);
        Assert.That(job.Over, Is.False, "nobody chokes on it");
    }

    static HouseLayout WithSnare(out Tile snare)
    {
        var house = OneRoom(dog: false);
        house.Snares.Add(snare = new Tile(8, 8));
        house.Settle();
        return house;
    }

    static void Wait(BreakIn job, Vector3 at, float seconds, RobberFlags flags = RobberFlags.None)
    {
        for (float t = 0; t < seconds; t += 0.05f) job.MoveRobber(at, 0, 0, flags, 0.05f);
    }

    [Test]
    public void ASnareStringsSomebodyUpThenDropsThemAndIsDoneWith()
    {
        var house = WithSnare(out var tile);
        Assert.That(HouseFile.Read(HouseFile.Write(house)).Snares, Is.EqualTo(new[] { tile }), "it's saved with the house");
        Assert.That(house.UsesPower, Is.False);
        Assert.That(Shop.Count(house)["snare"], Is.EqualTo(1));
        var job = new BreakIn(house) { StartHour = 2 };
        int snare() => job.StateOf(EntityKind.Snare, 0);

        Wait(job, tile.Center, 0.2f, RobberFlags.Airborne);
        Assert.That(job.IsDown, Is.False, "jumped over it");
        Wait(job, tile.Center - new Vector3(0.45f, 0, 0), 0.2f);
        Assert.That(job.IsDown, Is.False, "stepped around it");
        Wait(job, tile.Center, 0.1f);
        Assert.That(job.IsStrungUp && job.IsDown, "up they go");
        Assert.That(snare(), Is.EqualTo(FloorState.On));
        Wait(job, tile.Center, 1.9f);
        Assert.That(job.IsStrungUp, "a couple of seconds of that");
        Wait(job, tile.Center, 0.7f);
        Assert.That((job.IsStrungUp, job.IsDown), Is.EqualTo((false, true)), "dropped");
        Assert.That(snare(), Is.EqualTo(FloorState.Spent));
        Wait(job, tile.Center, 1);
        Assert.That(job.IsDown, Is.False, "and back up, still standing in it, and not caught again");
        Assert.That(job.Over, Is.False, "nobody dies of it");
    }

    [Test]
    public void ASnareIsNoMatchForCuttersOrForWhoeverLivesThere()
    {
        var house = WithSnare(out var tile);
        var job = new BreakIn(house) { StartHour = 2 };
        Toolbelt.Add(job.Tools, Toolbelt.Cutters, 1);
        Wait(job, tile.Center - new Vector3(0.9f, 0, 0), 0.1f);
        Assert.That(job.TryCut(EntityKind.Snare, 0));
        Wait(job, tile.Center, 0.5f);
        Assert.That(job.IsDown, Is.False, "cut");

        var home = new BreakIn(house, living: true) { StartHour = 2 };
        Wait(home, tile.Center, 0.5f);
        Assert.That(home.IsDown, Is.False, "they know where it is");
        var off = new BreakIn(house) { StartHour = 2, Disarmed = true };
        Wait(off, tile.Center, 0.5f);
        Assert.That(off.IsDown, Is.False, "the traps are off");
    }

    [Test]
    public void TheServerAgreesAboutASnareAndAHouseWithoutOneKeepsItsNumbers()
    {
        var house = WithSnare(out var tile);
        var referee = new Referee(house, false, 2, "", 600);
        var at = referee.Job.States[0].Position = tile.Center + new Vector3(1.5f, 0, 1.5f); // inside already
        while ((tile.Center - at).Length() > 0.3f)
        {
            at += Vector3.Normalize(tile.Center - at) * Math.Min(0.3f, (tile.Center - at).Length());
            referee.Hear(Stand(at, 0.1f), 1);
        }
        referee.Hear(Stand(tile.Center, 0.2f), 1);
        Assert.That(referee.Job.IsStrungUp, $"at {referee.Job.States[0].Position}");
        var plain = new BreakIn(OneRoom(dog: false));
        var with = new BreakIn(house);
        Assert.That(with.Entities.Length, Is.EqualTo(plain.Entities.Length + 1));
        int customers = BreakIn.MostPeople - BreakIn.MostRobbers; // always last
        int before = plain.Entities.Length - customers - 1; // the phone line's newer still, so that's after both
        Assert.That(with.Entities.Take(before), Is.EqualTo(plain.Entities.Take(before)), "it goes after everything else");
        Assert.That(with.Entities.Skip(before).SkipLast(customers).Select(e => e.Kind), Is.EqualTo(new[] { EntityKind.Snare, EntityKind.PhoneLine }));
    }

    [TestCase(GearKind.Floodlight)]
    [TestCase(GearKind.Strobe)]
    [TestCase(GearKind.Beacon)]
    [TestCase(GearKind.Searchlight)]
    public void ALightThatsSetOffLeavesNowhereToHide(GearKind kind)
    {
        var house = OneRoom(dog: false);
        house.Lights.Clear();
        var plate = new Tile(5, 5);
        var light = new Gear(kind, new Tile(8, 10), 2);
        house.Plates.Add(plate);
        house.Gears.Add(light);
        house.Wires.Add(new Wire(new Node(plate, Node.OnFloor), light.Node));
        house.Settle();
        Assert.That(light.IsLight && light.Listens && !light.Sends && !light.Fills);
        Assert.That(HouseFile.Read(HouseFile.Write(house)).Gears.Single().Kind, Is.EqualTo(kind));
        Assert.That(Shop.Sells(Shop.PieceOf(kind)) && Shop.PriceOf(Shop.PieceOf(kind)) > 0);

        var job = new BreakIn(house) { StartHour = 2 };
        var ahead = light.Tile.Center + HouseLayout.Facing(light.Yaw) * 1.5f;
        Wait(job, ahead, 0.5f);
        bool dark = job.IsInShadow(ahead);
        Wait(job, plate.Center, 0.6f);
        Assert.That(job.StateOf(EntityKind.Gear, 0), Is.EqualTo(1), "it's on");
        Assert.That((dark, job.IsInShadow(ahead)), Is.EqualTo((true, false)), "dark before, lit now");
        Wait(job, ahead, job.LiveSeconds + 1);
        Assert.That(job.StateOf(EntityKind.Gear, 0), Is.EqualTo(0), "and off again");
    }

    [Test]
    public void AHatGoesWhereAMohawkWouldAndAFaceCanShowUnderIt()
    {
        foreach (string hat in Outfits.Hats)
        {
            Assert.That(Outfits.CanWear("male_dad+" + hat, "female_burglar+" + hat), hat);
            Assert.That(Outfits.IsFree("male_dad+" + hat, "male_burglar", null), Is.False, "with premium, like a mohawk");
        }
        Assert.That(Outfits.CanWear("male_dad+hat_fedora+mohawk_green", "male_burglar"), Is.False, "one or the other");
        Assert.That(Outfits.CanWear("male_dad+hat_propeller", "male_burglar"), Is.False);
        string bare = Outfits.Unmasked("male_burglar+hat_beanie", "");
        Assert.That(Outfits.Split(bare), Is.EqualTo(("male_burglar" + Outfits.Bare, "hat_beanie")));
        Assert.That((Outfits.Worn(bare), Outfits.Worn("male_burglar" + Outfits.Bare)), Is.EqualTo((bare, "male_burglar" + Outfits.Bare)), "not mistaken for somebody's dad");
        var residents = Enumerable.Range(0, 200).Where(l => Business.On(l) == null).Take(60).Select(Outfits.Resident).ToList();
        Assert.That(residents.All(r => Outfits.Worn(r) == r));
        Assert.That(residents.Count(r => Outfits.IsHat(Outfits.Split(r).hair)), Is.InRange(10, 25), "some of them, not all");
    }

    // Issue 34, step 3.2: two burglars in the one house

    static string Stand(Vector3 at, float seconds) =>
        string.Concat(Enumerable.Repeat(FormattableString.Invariant($"move 0.1 {at.X} {at.Y} {at.Z} 90 0 0\n"), (int)Math.Round(seconds / 0.1f)));

    [Test]
    public void TwoBurglarsShareOneHouseAndTheFirstHandOnItGetsIt()
    {
        var house = OneRoom(dog: false);
        var at = house.Start + new Vector3(1, 0, 0);
        Catalog.Find("vcr").Place(house, at, 0);
        house.Settle();
        var first = new Referee(house, false, 2, "", 600);
        int vcr = first.Job.House.Loot.FindIndex(l => l.Id == "vcr");
        first.Hear(Stand(house.Start, 1), 2);

        var second = new Referee(first, "", house.Start, 0);
        Assert.That(second.Robber, Is.EqualTo(1));
        Assert.That(first.Job.Robbers.Count(r => !r.Left), Is.EqualTo(2), "two of them in there");
        Assert.That(second.AsItIs().Split('\n').Where(l => l.Length > 0).All(l => !l.StartsWith($"{(int)EntityKind.Robber} ")), "a game coming in hears about the house, not the people");

        // Both of them go for it. The server heard from the first one first.
        string mine = first.Hear(Stand(house.Start, 0.5f) + $"take {vcr}\n", 1);
        Assert.That(first.Job.StateOf(EntityKind.Loot, vcr), Is.Not.EqualTo(LootState.Loose), "the first one got it");
        Assert.That(mine, Does.Contain("rival 1 "), "and can see the other one");
        int refusals = second.Refusals;
        string theirs = second.Hear(Stand(house.Start, 0.5f) + $"take {vcr}\n", 1);
        Assert.That(theirs, Does.Contain($"their {(int)EntityKind.Loot} {vcr} "), "the second one's told it's gone");
        Assert.That(second.Refusals, Is.EqualTo(refusals + 1), "and their game's put right");
        Assert.That(theirs, Does.Contain("rival 1 "), "and they can see the first one");

        second.Use();
        Assert.That(second.Job.Stolen, Is.Empty, "it's not theirs");
        first.Use();
        Assert.That(first.Job.Stolen.Select(l => l.Id), Does.Contain("vcr"), "it's the first one's");
    }

    [Test]
    public void TheHouseMovesOnWithWhoeversFurthestAlongAndOneLeavingDoesntEndItForTheOther()
    {
        var house = OneRoom(dog: false);
        var first = new Referee(house, false, 2, "", 600);
        first.Hear(Stand(house.Start, 2), 3);
        var second = new Referee(first, "", house.Start, 0);
        Assert.That(first.Job.Time, Is.EqualTo(2).Within(0.01f));

        second.Hear(Stand(house.Start, 1), 2);
        Assert.That(first.Job.Time, Is.EqualTo(3).Within(0.01f), "they came in at the house's time, so they move it on");
        Assert.That(second.Elapsed, Is.EqualTo(1).Within(0.01f));
        first.Hear(Stand(house.Start, 0.5f), 1);
        Assert.That(first.Job.Time, Is.EqualTo(3).Within(0.01f), "the first one's catching up");
        first.Hear(Stand(house.Start, 1), 2);
        Assert.That(first.Job.Time, Is.EqualTo(3.5f).Within(0.01f), "and now they're the ones moving it on");

        second.Abandon();
        second.Leave();
        second.Use();
        Assert.That(second.Job.Over, "the second one's out");
        first.Use();
        Assert.That(first.Job.Over, Is.False, "the first one's still in");
        Assert.That(first.Hear(Stand(house.Start, 2), 3), Does.Contain("rival 1 ").And.Contain("-100"), "and sees them gone");
        Assert.That(first.Job.Time, Is.EqualTo(5.5f).Within(0.01f), "the house keeps up with them again");
    }

    [Test]
    public void EveryToolInHandCanBeToldApart()
    {
        foreach (var tool in Toolbelt.All.Where(t => t.Flag != RobberFlags.None)) // the ski mask is worn, not held
            Assert.That(Toolbelt.InHand(tool.Flag | RobberFlags.Crouched)?.Id, Is.EqualTo(tool.Id), tool.Name);
        Assert.That(Toolbelt.InHand(RobberFlags.Crouched), Is.Null, "the crowbar");
    }

    [Test]
    public void ADriveThruWindowIsKeptAndGoesWithItsWindow()
    {
        var house = OneRoom(dog: false);
        house.Edges.RemoveAll(e => e.X == 11 && e.Z == 5 && !e.AlongX);
        house.Edges.Add(new Edge(11, 5, false, EdgeKind.Window));
        house.DriveThrus.Add((11, 5, 0, false));
        house.Settle();
        var back = HouseFile.Read(HouseFile.Write(house));
        Assert.That(back.IsDriveThru(back.Edges.First(e => e.X == 11 && e.Z == 5 && !e.AlongX)), "it's saved");

        back.Edges.RemoveAll(e => e.X == 11 && e.Z == 5 && !e.AlongX);
        back.Edges.Add(new Edge(11, 5, false, EdgeKind.Wall));
        back.Settle();
        Assert.That(back.DriveThrus, Is.Empty, "walled up, it's gone");
    }

    // Breaking through: a sledgehammer for doors, a torch for steel walls (docs/plan-unused-models.md)

    [Test]
    public void ASledgehammerSmashesADoorAndATorchCutsSteel()
    {
        var house = OneRoom(dog: false);
        house.Edges.Add(new Edge(7, 9, false, EdgeKind.SteelWall));
        house.Settle();
        var job = new BreakIn(house) { StartHour = 2 };
        Toolbelt.Add(job.Tools, Toolbelt.Sledge, 1);
        Toolbelt.Add(job.Tools, Toolbelt.Torch, 1);
        Toolbelt.Add(job.Tools, Toolbelt.Saw, 1);

        int door = job.Doors.FindIndex(d => d.Kind == EdgeKind.FrontDoor);
        job.MoveRobber(job.Doors[door].Center + new Vector3(0, -1, 0.6f), 0, 0, 0, 0.05f);
        Assert.That(job.TrySmash(door), "a few good swings");
        Assert.That(job.IsOpen(door), "and you can walk through");
        Assert.That(job.TryUseDoor(door), Is.False, "there's nothing left to shut");
        Assert.That(Toolbelt.Count(job.Tools, Toolbelt.Sledge), Is.EqualTo(1), "you keep the hammer");

        int steel = job.Walls.FindIndex(w => w.Kind == EdgeKind.SteelWall);
        job.MoveRobber(new Vector3(7.4f, 0, 9.5f), 0, 0, 0, 0.05f);
        Assert.That(job.CutsThrough(steel), Is.EqualTo(Toolbelt.Torch), "a saw won't do it");
        Assert.That(job.TrySaw(steel), "the torch does");
        Assert.That(Toolbelt.Count(job.Tools, Toolbelt.Torch), Is.EqualTo(0), "and it's out of gas");
        Assert.That(Toolbelt.Count(job.Tools, Toolbelt.Saw), Is.EqualTo(1), "the saw wasn't touched");
    }

    // Issue 34, step 4: off their property on foot

    [Test]
    public void ThePoliceStayOnTheRoadRoundTheBends()
    {
        for (int lot = 0; lot < 40; lot++)
        {
            var map = Road.OutOfLot(lot, 5, -2);
            var back = Road.InLot(lot, map.X, map.Y);
            Assert.That(back.X, Is.EqualTo(5).Within(0.01f));
            Assert.That(back.Y, Is.EqualTo(-2).Within(0.01f));
            Assert.That(Road.IsOnRoad(lot, 8, -8.5f), $"the middle of the road in front of lot {lot}");
            Assert.That(Road.IsOnRoad(lot, 8, 6), Is.False, $"lot {lot}'s own house");
        }
    }

    [Test]
    public void WalkingOffTheirPropertyIsGettingAway()
    {
        var job = new BreakIn(OneRoom(dog: false)) { StartHour = 2 };
        var at = job.House.Start;
        Assert.That(job.TryWalkOff(), Is.False, "still at the curb");
        for (; at.Z > job.House.Van.Z - BreakIn.WalkOffPastVan - 0.5f; at.Z -= 0.1f) job.MoveRobber(at, 180, 0, 0, 0.05f);
        Assert.That(job.TryWalkOff(), "across the road");
        Assert.That(job.Outcome, Is.EqualTo(Outcome.Escaped));
        Assert.That(job.WalkedOff);
    }

    // The rework of the police (docs/plan-cops.md)

    [Test]
    public void TheVanTakesAMomentToStartWithThePoliceThere()
    {
        var job = new BreakIn(OneRoom(dog: false)) { StartHour = 2, PoliceTake = 300 };
        void Stand(Vector3 at, float seconds) { for (float t = 0; t < seconds; t += 0.05f) job.MoveRobber(at, 0, 0, 0, 0.05f); }
        var away = job.House.Van + new Vector3(-12, 0, 0);
        float usual = job.VanTakes;
        job.HearAlarm(0, 3);
        Stand(away, 8);
        Assert.That(job.PoliceHere);
        Assert.That(job.VanTakes, Is.GreaterThan(usual));
        Stand(job.House.Van + new Vector3(-1, 0, 0), 1);
        Assert.That(job.TryDriveOff(), Is.False, "still starting it");
        Stand(away, 0.1f);
        Stand(job.House.Van + new Vector3(-1, 0, 0), 1);
        Assert.That(job.TryDriveOff(), Is.False, "walking off starts it over");
        Stand(job.House.Van + new Vector3(-1, 0, 0), 1);
        Assert.That(job.TryDriveOff());
        Assert.That(job.Outcome, Is.EqualTo(Outcome.Escaped));
    }

    [Test]
    public void ACopRightBehindYouDragsYouOutOfTheVan()
    {
        var job = new BreakIn(OneRoom(dog: false)) { StartHour = 2, PoliceTake = 300 };
        job.HearAlarm(0, 3);
        var at = new Vector3(7, 0, 7);
        for (float t = 0; t < 60 && !job.Chasing; t += 0.05f) job.MoveRobber(at, 0, 0, 0, 0.05f);
        Assert.That(job.Chasing);
        // At the van, with the cop two steps behind.
        at = job.House.Van + new Vector3(0, 0, 1.3f);
        job.Cops[0].Position = at + new Vector3(0, 0, 2);
        for (float t = 0; t < 4 && !job.Over; t += 0.05f)
        {
            job.MoveRobber(at, 0, 0, 0, 0.05f);
            job.TryDriveOff();
        }
        Assert.That((job.Outcome, job.CauseOfDeath), Is.EqualTo((Outcome.Busted, BreakIn.Cuffed)));
    }

    /// <summary>Somebody swinging a crowbar out front until a cop going by comes after them.</summary>
    static (BreakIn job, Vector3 at) SeenByAPatrol(PatrolKind kind)
    {
        var from = new DateTime(2026, 1, 5, 3, 0, 0, DateTimeKind.Utc);
        var job = new BreakIn(OneRoom(dog: false)) { StartHour = 12, PoliceTake = 60, StartedAt = from };
        job.PutOnBeat(0, new Patrols(4) { Fixed = (kind, from) });
        var at = new Vector3(7, 0, -1.5f);
        for (float t = 0; t < 900 && !job.BeatOut && !job.Over; t += 0.05f) job.MoveRobber(at, 180, 0, RobberFlags.Swinging, 0.05f);
        return (job, at);
    }

    [TestCase(PatrolKind.OnFoot)]
    [TestCase(PatrolKind.Car)]
    public void ACopGoingByComesAfterYouAndHasToCatchYou(PatrolKind kind)
    {
        var (job, at) = SeenByAPatrol(kind);
        if (job.LetGoBy != null) Assert.Ignore("this one has a dog");
        Assert.That(job.BeatOut, "somebody came by and saw it");
        Assert.That((job.Over, job.PoliceHere, job.HasCalled), Is.EqualTo((false, false, true)), "it isn't over, and they radioed it in");
        Assert.That(job.PoliceAt, Is.EqualTo(job.Time + 60).Within(0.1f));
        Assert.That(job.VanTakes, Is.GreaterThan(1), "long enough to be dragged out of it");
        Assert.That(job.TryWalkOff(), Is.False);
        float seen = job.Time;
        for (float t = 0; t < 30 && !job.Over; t += 0.05f) job.MoveRobber(at, 180, 0, 0, 0.05f);
        Assert.That((job.Outcome, job.CauseOfDeath), Is.EqualTo((Outcome.Busted, BreakIn.Cuffed)));
        Assert.That(job.Time - seen, Is.InRange(0.6f, 15), "a hand on them, and not from across the street");
        Assert.That(job.PoliceHere, Is.False, "before the others got here");
    }

    [Test]
    public void ACopWhoLosesYouWaitsForTheOthersAndThenGoesBackToTheirRound()
    {
        var (job, _) = SeenByAPatrol(PatrolKind.Car);
        Assert.That(job.BeatOut);
        var round = job.Officers.Single(o => o.Id == job.ChasedBy.Value.Id);
        // Gone, as far as anybody can tell.
        var away = new Vector3(3.4f, 0, 60);
        bool both = false;
        for (float t = 0; t < 400 && job.CopsAbout; t += 0.05f)
        {
            job.MoveRobber(away, 0, 0, 0, 0.05f);
            both |= job.PoliceHere && job.BeatOut;
        }
        Assert.That(both, "they were still looking when the car got here");
        Assert.That((job.CopsAbout, job.PoliceGaveUp, job.Over), Is.EqualTo((false, true, false)));
        Assert.That(job.Lateness[round.Id], Is.GreaterThan(60), "their round waited for them");
        var now = job.Officers.Single(o => o.Id == round.Id);
        Assert.That(new Vector2(now.X - round.X, now.Z - round.Z).Length(), Is.LessThan(8), "and carries on from where they left it");
        Assert.That(job.TryWalkOff());
    }

    [Test]
    public void TheBurglarsGameHearsAboutTheCopWhoWasGoingBy()
    {
        var (job, at) = SeenByAPatrol(PatrolKind.Car);
        // Their own game is in the same place at the same time, and doesn't decide anything itself.
        var theirs = new BreakIn(OneRoom(dog: false)) { StartHour = 12, StartedAt = job.StartedAt };
        theirs.PutOnBeat(0, new Patrols(4) { Fixed = (PatrolKind.Car, job.StartedAt.Value) });
        while (theirs.Time < job.Time) theirs.MoveRobber(at, 180, 0, RobberFlags.Swinging, 0.05f);
        Assert.That(theirs.BeatOut, Is.False);
        void Tell() => theirs.HearBeat(job.ChasedBy.Value.Id, job.CopThinks[BreakIn.Beat], job.Cops[BreakIn.Beat], job.CopGoal[BreakIn.Beat]);
        Tell();
        Assert.That((theirs.BeatOut, theirs.Chasing), Is.EqualTo((true, true)));
        for (int i = 0; i < 40 && !job.Over; i++)
        {
            job.MoveRobber(at, 180, 0, 0, 0.05f);
            theirs.MoveRobber(at, 180, 0, 0, 0.05f);
            if (i % 4 == 0) Tell();
        }
        Assert.That((theirs.Cops[BreakIn.Beat].Position - job.Cops[BreakIn.Beat].Position).Length(), Is.LessThan(2.5f));
        Assert.That(theirs.Over, Is.False, "only the server says who got caught");
        theirs.HearBeat(job.ChasedBy.Value.Id, BreakIn.CopMind.Gone, job.Cops[BreakIn.Beat], default);
        Assert.That(theirs.BeatOut, Is.False);
    }

    [TestCase(0, 0, 0, true, 150)]
    [TestCase(8000, 0, 0, true, 150, TestName = "TheFirstBustIsAlwaysTheSame")]
    [TestCase(1000, 0, 0, false, 400)]
    [TestCase(1000, 1, 0, false, 600)]
    [TestCase(1000, 2, 0, false, 800)]
    [TestCase(0, 3, 1, false, 300)]
    [TestCase(1000, 5, 3, false, 400)]
    public void ABustCostsMoreForABigHaulAndABadRecord(int haul, int record, int days, bool first, int fine) =>
        Assert.That(Shop.BustFine(haul, record, days, first), Is.EqualTo(fine));

    [Test]
    public void AHouseGetsThePoliceInAboutAMinute()
    {
        for (int lot = 0; lot < 200; lot++)
            foreach (double chance in new[] { 0, 0.5, 1 })
            {
                if (Business.On(lot) == null) Assert.That(Police.Response(lot, chance), Is.InRange(59.99f, 80.01f), $"lot {lot}");
                Assert.That(Police.Response(lot, chance, true), Is.LessThan(60));
            }
    }

    [Test]
    public void ARunningCopBeatsYouInAStraightLineAndLosesAtACorner()
    {
        const float sprint = 6;
        static float Ran(float seconds, Func<float, Vector2> way)
        {
            var stride = new Stride();
            for (float t = 0; t < 5; t += 0.05f) stride.Went(way(0), 0.05f); // already up to speed
            float far = 0;
            for (float t = 0; t < seconds; t += 0.05f) { far += stride.Toward(way(t)) * 0.05f; stride.Went(way(t), 0.05f); }
            return far;
        }
        Assert.That(Ran(5, _ => Vector2.UnitX), Is.GreaterThan(5 * sprint + 2));
        Assert.That(Ran(3, _ => Vector2.UnitX) - Ran(3, t => t < 1 ? Vector2.UnitX : Vector2.UnitY), Is.InRange(3f, 6f), "meters lost at one corner");
        Assert.That(Ran(3, t => t < 1 ? Vector2.UnitX : Vector2.UnitY), Is.LessThan(3 * sprint));
    }

    // Issue 34, step 3.4: an empty house runs by itself

    [Test]
    public void ThePoliceStillComeToAnEmptyHouseAndTheNextOneWalksIntoIt()
    {
        var job = new BreakIn(OneRoom(dog: false)) { StartHour = 2, PoliceTake = 300 };
        job.HearAlarm(0, 3);
        for (float t = 0; t < 1; t += 0.05f) job.MoveRobber(new Vector3(7, 0, 7), 0, 0, 0, 0.05f);
        job.Leave(0);
        Assert.That(job.Empty && job.StillGoing, "out, with the police on their way");

        job.Idle(10);
        Assert.That(job.PoliceHere, "they came anyway");
        Assert.That(job.Time, Is.GreaterThan(10), "and the house's clock went on");

        int next = job.Join(job.House.Start, 0);
        job.Acting = next;
        Assert.That(job.Empty, Is.False);
        Assert.That(job.Robbers[next].Time, Is.EqualTo(job.Time), "the next one comes in at the house's time");
        Assert.That(job.Over, Is.False);

        job.Leave(next);
        job.Idle(600);
        Assert.That(job.StillGoing, Is.False, "nobody there to find, so they gave up and left");
    }

    // Issue 34, step 3.3: threat tables, a crowd, and bodycams

    [Test]
    public void TheDogAndThePoliceGoAfterWhoeversLoudest()
    {
        var job = new BreakIn(OneRoom(dog: false)) { StartHour = 2, PoliceTake = 300 };
        var quiet = job.House.Start + new Vector3(3, 0, 3);
        var loud = job.House.Start + new Vector3(4, 0, 4);
        int other = job.Join(loud, 0);
        for (float t = 0; t < 20; t += 0.05f)
        {
            job.Acting = 0;
            job.MoveRobber(quiet, 0, 0, RobberFlags.Crouched, 0.05f);
            job.Acting = other;
            // Running back and forth.
            job.MoveRobber(loud + new Vector3(MathF.Sin(t * 3) * 0.3f, 0, 0), 0, 0, 0, 0.05f);
        }
        Assert.That(job.Robbers[other].CopThreat, Is.GreaterThan(job.Robbers[0].CopThreat + BreakIn.Sticky), "noise puts you up the list");
        Assert.That(job.CopsAreAfter, Is.EqualTo(other), "so they're the one the police want");
        Assert.That(job.DogIsAfter, Is.EqualTo(other), "and the dog");

        job.Acting = 0;
        Assert.That(job.Crowd, Is.EqualTo(2), "two of them, so the owner isn't taking them on");
    }

    /// <summary>A narrow camera on the east wall aimed at the west wall, and a burglar off to its side, out of its frame.</summary>
    static bool FilmedBeside(bool mirror)
    {
        var house = OneRoom(dog: false);
        if (mirror) Catalog.Find(Catalog.Mirror).Place(house, new Vector3(3.1f, 1.5f, 7.4f), 90);
        house.Cameras.Add(CameraDef.Indoor("Hall", 30, new Vector3(10.9f, 2.45f, 7), 270, new Vector3(3.1f, 1.5f, 7.4f)));
        var job = new BreakIn(house) { StartHour = 2, PoliceTake = 300 };
        var deck = new TapeDeck(job);
        for (float t = 0; t < 1; t += 0.05f) { job.MoveRobber(new Vector3(9.5f, 0, 7.8f), 0, 0, 0, 0.05f); deck.Watch(); }
        deck.Finish();
        return deck.Tapes.Single(t => t.Name == "Hall").Frames.Any(f => f.SawRobber);
    }

    [Test]
    public void AMirrorLetsACameraSeeWhatsBesideIt()
    {
        Assert.That(FilmedBeside(mirror: false), Is.False, "out of its frame");
        Assert.That(FilmedBeside(mirror: true), "but there in the mirror it's pointed at");
    }

    [Test]
    public void AMirrorOnlyShowsWhatsInFrontOfIt()
    {
        var mirror = new FurnitureDef { Id = Catalog.Mirror, Position = new Vector3(3.1f, 1.5f, 7), Yaw = 90, Box = Catalog.Find(Catalog.Mirror).Box };
        var eye = new Vector3(8, 1.5f, 7);
        Assert.That(Mirror.Shows(mirror, eye, new Vector3(6, 1.5f, 7), out _, out var seen), "straight back at you");
        Assert.That(seen.X, Is.LessThan(3.1f), "and it looks like it's behind the glass");
        Assert.That(Mirror.Shows(mirror, eye, new Vector3(1, 1.5f, 7), out _, out _), Is.False, "nothing behind the wall");
        Assert.That(Mirror.Shows(mirror, eye, new Vector3(8, 1.5f, 3), out _, out _), Is.False, "nor off to the side of the glass");
    }

    [Test]
    public void CamerasGoInCornersButNothingElseDoes()
    {
        var house = OneRoom(dog: false);
        house.Cameras.Add(CameraDef.Indoor("Corner", 75, new Vector3(3.1f, 2.45f, 10.9f), 135, new Vector3(7, 1, 7)));
        house.Cameras.Add(CameraDef.Indoor("Middle", 75, new Vector3(6.1f, 2.45f, 7.1f), 135, new Vector3(7, 1, 7)));
        Assert.That(HouseRules.InACorner(house, new Vector3(3.1f, 2.45f, 10.9f), 135), "the north-west corner, facing into the room");
        Assert.That(HouseRules.InACorner(house, new Vector3(3.1f, 2.45f, 10.9f), 45), Is.False, "not facing the walls");
        HouseRules.Tidy(house);
        Assert.That(house.Cameras.Where(c => c.Smashable).Select(c => c.Name), Is.EqualTo(new[] { "Corner" }), "a corner keeps its camera; the middle of the room doesn't");
    }

    [Test]
    public void EveryCopFilmsWhileTheyreOnTheCallAndItPlaysBack()
    {
        var job = new BreakIn(OneRoom(dog: false)) { StartHour = 2, PoliceTake = 300 };
        var deck = new TapeDeck(job);
        job.HearAlarm(0, 3);
        for (float t = 0; t < 2.5f; t += 0.05f) { job.MoveRobber(new Vector3(7, 0, 7), 0, 0, 0, 0.05f); deck.Watch(); }
        Assert.That(deck.Tapes.Any(t => t.IsBodycam), Is.False, "nothing on before they're here");
        for (float t = 0; t < 120 && !job.Over; t += 0.05f) { job.MoveRobber(new Vector3(7, 0, 7), 0, 0, 0, 0.05f); deck.Watch(); }
        deck.Finish();
        var cams = deck.Tapes.Where(t => t.IsBodycam).ToList();
        Assert.That(cams.Count, Is.EqualTo(BreakIn.Responders), "one each");
        Assert.That(cams.Any(t => t.Frames.Any(f => f.SawRobber)), "and they got the burglar on it");
        Assert.That(cams.All(t => t.Frames.All(f => f.Eye != null)), "every frame knows where the officer was");

        var back = Tape.Read(Tape.Write(deck.Tapes));
        var cam = back.First(t => t.IsBodycam && t.Frames.Count > 2);
        Assert.That(cam.Name, Is.EqualTo(Tape.BodycamName(cam.Cop)));
        var start = cam.PoseAt(job.House, cam.Frames[0].Time).Position;
        var end = cam.PoseAt(job.House, cam.Length).Position;
        Assert.That((end - start).Length(), Is.GreaterThan(0.5f), "the picture moves with them");
    }

    // Issue 38: bluffs and decoys

    static (BreakIn job, int index) WithLootBeside(string id)
    {
        var house = OneRoom(dog: false);
        var at = house.Start + new Vector3(1, 0, 0);
        Catalog.Find(id).Place(house, at, 0);
        house.Settle();
        var job = new BreakIn(house) { StartHour = 2 };
        for (float t = 0; t < 0.5f; t += 0.05f) job.MoveRobber(house.Start, 90, 0, 0, 0.05f);
        return (job, house.Loot.FindIndex(l => l.Id == id));
    }

    [Test]
    public void CardboardLooksRealTillItsPickedUp()
    {
        var (job, tv) = WithLootBeside("cardboard_tv");
        Assert.That(job.House.Loot[tv].Name, Is.EqualTo("TV"), "it's a TV, as far as anybody can tell");
        Assert.That(job.CanTake(tv));
        Assert.That(job.TryTake(tv), "it can be grabbed");
        Assert.That(job.IsFoundOut(tv) && !job.CanTake(tv), "and then it's known for cardboard");
        Assert.That(job.StateOf(EntityKind.Loot, tv), Is.EqualTo(LootState.Loose), "it stays where it was");
        Assert.That(job.StolenValue, Is.EqualTo(0));
        Assert.That(Catalog.Find("cardboard_tv").Shown, Does.Contain("Cardboard"), "the owner knows what it is");
    }

    [Test]
    public void AFakeSafePunchesAndThenGlittersOrSnaps()
    {
        foreach (var (id, mousetrap) in new[] { (Catalog.FakeSafe, false), (Catalog.FakeSafeMousetrap, true) })
        {
            var (job, safe) = WithLootBeside(id);
            Assert.That(job.House.Loot[safe].IsSafe && job.House.Loot[safe].StaysPut, "it's a safe, and it's not going anywhere");
            Assert.That(job.TryCrack(safe), id);
            Assert.That(job.IsDown, "the glove got them");
            Assert.That(job.IsSnapped, Is.EqualTo(mousetrap));
            Assert.That(job.Glittered, Is.EqualTo(!mousetrap));
            for (float t = 0; t < 3.5f; t += 0.05f) job.MoveRobber(job.States[0].Position, 90, 0, 0, 0.05f); // back up again
            Assert.That(job.IsDown, Is.False);
            Assert.That(job.CanSwing, Is.EqualTo(!mousetrap), "no tools with a mousetrap on your hand, for a bit");
        }
    }

    [Test]
    public void ACutoutCanBeKnockedOverButNotPutBack()
    {
        var kind = Appliance.Of("cutout_cop");
        Assert.That(kind, Is.Not.Null);
        Assert.That(kind.TurnOn, Is.Not.Null);
        Assert.That(kind.TurnOff, Is.Null, "it stays down");
        Assert.That(kind.Electric, Is.False);
        Assert.That(Shop.PriceOf("cutout_cop"), Is.GreaterThan(0));
        Assert.That(Catalog.Find("cutout_cop").IsLoot, Is.False);
    }

    [Test]
    public void GasWithAWayOutStillComesButClearsQuickly() // issue 37
    {
        var house = OneRoom(dog: false);
        var from = house.Rooms.First();
        Func<(int, int, int, bool), bool> everywhere = _ => true; // as if every wall were open
        Assert.That(Gas.Spread(house, from, 2, everywhere), Is.Not.Empty, "it still goes off");
        Assert.That(Gas.Spread(house, from, Gas.LeakyGas + 1, everywhere), Is.Empty, "and it's blown out soon after");
        Assert.That(Gas.Spread(house, from, Gas.LeakyGas + 1, everywhere, Gas.LeakySmoke), Is.Not.Empty, "smoke hangs about longer");
        Func<(int, int, int, bool), bool> nowhere = _ => false;
        Assert.That(Gas.Spread(house, from, Gas.Lasts - 1, nowhere), Is.Not.Empty, "shut in, it lasts");
    }

    [Test]
    public void ASmokeMachineStaysPutWhenTheHouseIsCleanedUp() // issue 32
    {
        var house = OneRoom(dog: false);
        var wall = house.Edges.First(e => e.IsWall && e.AlongX && e.Y == 0);
        // Facing into the room from a wall along X: whichever side has floor.
        var tile = new Tile(wall.X, house.Floors.Contains(new Tile(wall.X, wall.Z)) ? wall.Z : wall.Z - 1);
        foreach (int turn in new[] { 0, 1, 2, 3 })
        {
            var trial = new Gear(GearKind.Smoke, tile, turn);
            if (!HouseRules.TryGetEdgeBehind(house, trial.OnWall, trial.Yaw, EdgeKind.Wall, out _)) continue;
            house.Gears.Add(trial);
            break;
        }
        Assert.That(house.Gears, NUnit.Framework.Has.Count.EqualTo(1), "it found the wall");
        var again = HouseFile.Read(HouseFile.Write(house));
        HouseRules.Tidy(again);
        Assert.That(again.Gears.Select(g => g.Kind), Is.EqualTo(new[] { GearKind.Smoke }), "it's still there after tidying");
    }

    // Issue 26: food and drink

    [Test]
    public void EverySnackDoesSomethingAndOnlyShopsWithFoodSellIt()
    {
        foreach (var snack in Toolbelt.Snacks)
        {
            Assert.That(Food.Effects.ContainsKey(snack.Id), snack.Id);
            Assert.That(snack.IsSnack && snack.Room == 0 && snack.Price > 0, snack.Id);
            Assert.That(Toolbelt.Find(snack.Id), Is.SameAs(snack));
        }
        var sold = new[] { "grocery", "gas", "pizza", "donut", "diner" }.SelectMany(id => Toolbelt.SoldAt(Business.Find(id, true))).Concat(Toolbelt.SoldAt(Business.Buzzys)).Where(t => t.IsSnack).Select(t => t.Id).ToHashSet();
        Assert.That(sold, Is.EquivalentTo(Toolbelt.Snacks.Select(s => s.Id)), "everything's for sale somewhere");
        Assert.That(Toolbelt.SoldAt(Business.Find("hardware", true)).Any(t => t.IsSnack), Is.False);
        Assert.That(Toolbelt.SoldAt(Business.Find("jeweler", true)), Is.Empty);
    }

    [Test]
    public void ThePocketHoldsFourSnacksWithoutTakingBeltRoom()
    {
        var purse = new Purse();
        Toolbelt.Add(purse.Bench, "food_apple", 6);
        Toolbelt.Add(purse.Bench, Toolbelt.Saw, 3);
        for (int i = 0; i < 4; i++) Assert.That(purse.TryPack("food_apple", true));
        Assert.That(purse.TryPack("food_apple", true), Is.False, "the pocket's full");
        Assert.That(Toolbelt.RoomTaken(purse.Belt), Is.EqualTo(0));
        for (int i = 0; i < 3; i++) Assert.That(purse.TryPack(Toolbelt.Saw, true), "the belt's still empty");
        Assert.That(Toolbelt.Write(purse.Belt), Does.Contain("food_apple 4"));
        var back = new Dictionary<string, int>();
        Toolbelt.Read(Toolbelt.Write(purse.Belt), back);
        Assert.That(Toolbelt.Count(back, "food_apple"), Is.EqualTo(4), "it's saved and read back");
    }

    [Test]
    public void CoffeeMakesYouFasterForHalfAMinuteAndThenWearsOff()
    {
        var job = new BreakIn(OneRoom(dog: false)) { StartHour = 2 };
        Toolbelt.Read("drink_coffee_cup 1,food_chips_bag 1", job.Tools);
        var said = new List<string>();
        job.Did += said.Add;
        Assert.That(job.RunBoost, Is.EqualTo(1));
        Assert.That(job.CanEat("food_chips_bag"), Is.False, "chips are for throwing");
        Assert.That(job.TryEat("drink_coffee_cup"));
        Assert.That(job.RunBoost, Is.EqualTo(1.3f).Within(0.001f));
        Assert.That(Toolbelt.Count(job.Tools, "drink_coffee_cup"), Is.EqualTo(0), "it's drunk");
        Assert.That(said, Does.Contain($"eat {Food.IndexOf("drink_coffee_cup")}"), "the server's told");
        Assert.That(job.TryEat("drink_coffee_cup"), Is.False, "there's no more");
        var at = job.States[0].Position;
        for (float t = 0; t < 31; t += 0.1f) job.MoveRobber(at, 0, 0, 0, 0.1f);
        Assert.That(job.RunBoost, Is.EqualTo(1), "it wore off");
    }

    [Test]
    public void ACandyBarMakesPickingQuickerAndWaterHoldsYourBreath()
    {
        var job = new BreakIn(OneRoom(dog: false)) { StartHour = 2 };
        Toolbelt.Read("food_candy_bar 1,drink_water_bottle 1,food_pie_slice 1", job.Tools);
        Assert.That(job.TryEat("food_candy_bar") && job.TryEat("drink_water_bottle") && job.TryEat("food_pie_slice"));
        Assert.That(job.PickTakes, Is.LessThan(BreakIn.PickTime));
        Assert.That(job.SawTakes, Is.LessThan(BreakIn.SawTime));
        Assert.That(job.BreathLimit, Is.EqualTo(BreakIn.BreathSeconds + 5));
        Assert.That(job.Fed(Buff.QuickUp));
    }

    [Test]
    public void ADonutHoldsThePoliceUp()
    {
        var before = new BreakIn(OneRoom(dog: false)) { StartHour = 2, PoliceTake = 60 };
        Toolbelt.Read("food_donut 1", before.Tools);
        before.HearAlarm(1, 61);
        Assert.That(before.TryEat("food_donut"));
        Assert.That(before.PoliceAt, Is.EqualTo(71), "after the alarm, it pushes them back");
    }

    [Test]
    public void EveryExtraBurglarBringsThePoliceFifteenPercentSooner()
    {
        Assert.That(BreakIn.Noise(1), Is.EqualTo(1));
        Assert.That(1 / BreakIn.Noise(4), Is.EqualTo(0.69f).Within(0.01f), "a crew of four gets about two-thirds of the time");

        var job = new BreakIn(OneRoom(dog: false)) { StartHour = 2, PoliceTake = 100 };
        job.HearAlarm(0, 100);
        job.Join(job.House.Start, 0);
        Assert.That(job.PoliceAt, Is.EqualTo(100 / 1.15f).Within(0.01f), "somebody coming in after the alarm hurries them up");
        job.Join(job.House.Start, 0);
        Assert.That(job.PoliceAt, Is.EqualTo(100 / 1.3f).Within(0.01f));

        var quiet = new BreakIn(OneRoom(dog: false)) { StartHour = 2 };
        quiet.HearAlarm(0, 100);
        quiet.Join(quiet.House.Start, 0);
        Assert.That(quiet.PoliceAt, Is.EqualTo(100), "a game that's only told the time leaves it to the server");
    }

    [Test]
    public void ACaughtCrewmateTalksMoreTheLouderItGot()
    {
        Assert.That(CrewRules.TalkOdds(false, false, false), Is.EqualTo(0.05f), "a quiet job almost never comes back on the crew");
        Assert.That(CrewRules.TalkOdds(true, false, false), Is.EqualTo(0.25f).Within(1e-5f));
        Assert.That(CrewRules.TalkOdds(true, true, false), Is.EqualTo(0.45f).Within(1e-5f));
        Assert.That(CrewRules.TalkOdds(true, true, true), Is.EqualTo(0.60f).Within(1e-5f), "never a sure thing");

        var job = new BreakIn(OneRoom(dog: false)) { StartHour = 2, PoliceTake = 100 };
        Assert.That(CrewRules.TalkOdds(job), Is.EqualTo(0.05f));
        job.HearAlarm(0, 10);
        for (float t = 0; t < 45; t += 0.5f) job.MoveRobber(new Vector3(7, 0, 7), 0, 0, 0, 0.5f);
        Assert.That(job.Outcome, Is.EqualTo(Outcome.Busted));
        Assert.That(CrewRules.TalkOdds(job), Is.EqualTo(0.25f).Within(1e-5f), "the alarm went off, but standing there, they were caught the moment the police came: no chase");
    }

    [Test]
    public void AnOwnerWhoRunsFromACrewAndCallsGetsThePoliceThereFast()
    {
        var alone = new BreakIn(OneRoom(dog: false)) { StartHour = 2, PoliceTake = 100 };
        alone.OtherArrives(new Vector3(7, 0, 5), 0);
        alone.OtherRan();
        Assert.That(alone.PoliceAt, Is.EqualTo(float.MaxValue), "one burglar, they could have taken them on");

        var crewed = new BreakIn(OneRoom(dog: false)) { StartHour = 2, PoliceTake = 100 };
        crewed.Join(crewed.House.Start, 0);
        crewed.OtherArrives(new Vector3(7, 0, 5), 0);
        crewed.OtherRan();
        Assert.That(crewed.PoliceAt, Is.EqualTo(crewed.Time + 100 * BreakIn.RanAndCalled / BreakIn.Noise(2)).Within(0.01f));
        Assert.That(crewed.HasCalled);
    }


    [Test]
    public void ACrewmateCanHelpYouUpIfTheyHoldOnLongEnough()
    {
        var job = new BreakIn(OneRoom(dog: false)) { StartHour = 2 };
        var spot = new Vector3(7, 0, 7);
        job.MoveRobber(spot, 0, 0, 0, 0.05f);
        job.Me.Crew = 7;
        job.HearDown(job.DownSeconds); // as long as a paint can does it
        Assert.That(job.IsDown);
        int mate = job.Join(spot + new Vector3(1, 0, 0), 0), rival = job.Join(spot + new Vector3(0, 0, 1), 0);
        job.Robbers[mate].Crew = 7;

        job.Acting = rival;
        Assert.That(job.StartHelping(0), Is.False, "only a crewmate");

        job.Acting = mate;
        Assert.That(job.StartHelping(0));
        job.MoveRobber(spot + new Vector3(1, 0, 0), 0, 0, 0, 0.1f);
        Assert.That(job.TryHelpUp(0), Is.False, "they have to hold on");
        for (float t = 0; t < BreakIn.HelpTakes; t += 0.1f) job.MoveRobber(spot + new Vector3(1, 0, 0), 0, 0, 0, 0.1f);
        Assert.That(job.TryHelpUp(0));

        job.Acting = 0;
        Assert.That(job.IsDown, Is.False, "up sooner than they'd have got up alone");
        Assert.That(job.CanHelp(mate), Is.False, "nobody to help now");
    }

    [Test]
    public void ACrewmateWhoseGameNeverCameBackDropsWhatTheyHad()
    {
        var (job, jewelry) = WithLootBeside("jewelry_box");
        Assert.That(job.TryTake(jewelry));
        Assert.That(job.StateOf(EntityKind.Loot, jewelry), Is.Not.EqualTo(LootState.Loose));
        job.Bail();
        Assert.That(job.StateOf(EntityKind.Loot, jewelry), Is.EqualTo(LootState.Loose), "on the floor, for the crew to pick up");
        Assert.That(job.Over, "and they're out");
        Assert.That(job.Stolen, Is.Empty);
    }

    /// <summary>It's measured to the nearest part of something, not to the floor under it.</summary>
    [TestCase("fridge"), TestCase("arcade_cabinet"), TestCase("stove")]
    public void ABigThingIsInReachFromInFrontOfIt(string id)
    {
        var kind = Catalog.Find(id);
        var house = OneRoom(dog: false);
        kind.Place(house, new Vector3(7, 0, 9.5f), 180);
        house.Settle();
        var job = new BreakIn(house) { StartHour = 2 };
        bool From(float front)
        {
            job.MoveRobber(new Vector3(7, 0, 9.5f - kind.Box.Z / 2 - front), 0, 0, 0, 0.05f);
            return Enumerable.Range(0, job.Appliances.Count).Any(i => job.Appliances[i].Id == id && job.IsInReach(EntityKind.Appliance, i));
        }
        Assert.That(From(2.3f), "as far off as it can be pointed at");
        Assert.That(From(3f), Is.False, "but no further");
    }

    [Test]
    public void WhatsInADrawerIsAsNearAsTheDrawer()
    {
        var house = Business.Grocery.Layout();
        var job = new BreakIn(house) { StartHour = 2 };
        int till = house.Loot.FindIndex(l => l.Id == "till_cash");
        var register = house.Loot[till].Inside;
        job.MoveRobber(register.Position with { Y = 0 } + new Vector3(0, 0, -1.6f), 0, 0, 0, 0.05f);
        Assert.That(job.CanTake(till), Is.False, "it's shut");
        Assert.That(job.TryOpen(job.ApplianceOf(register)));
        Assert.That(job.TryTake(till));
    }

    // A crew's job, where dying isn't the end of it

    static (BreakIn job, int vcr, int watch) Carrying(HouseLayout house)
    {
        var job = new BreakIn(house);
        job.States[0].Position = new Vector3(7, 0, 7);
        int vcr = house.Loot.FindIndex(l => l.Id == "vcr"), watch = house.Loot.FindIndex(l => l.Id == "watch");
        Assert.That(job.TryTake(vcr) && job.TryTake(watch), "got them both");
        return (job, vcr, watch);
    }

    static HouseLayout WithVcr()
    {
        var house = OneRoom(dog: false);
        Catalog.Find("vcr").Place(house, new Vector3(7.8f, 0, 7), 0);
        house.Settle();
        return house;
    }

    [Test]
    public void WhatSomebodyWasCarryingIsOnTheFloorForTheirCrewWhenTheyDie()
    {
        var (job, vcr, watch) = Carrying(WithVcr());
        job.Abandon();
        job.DropForCrew();
        Assert.That(new[] { vcr, watch }.All(i => job.StateOf(EntityKind.Loot, i) == LootState.Loose), "both loose");
        Assert.That(new[] { vcr, watch }.All(i => (job.States[job.Id(EntityKind.Loot, i)].Position - new Vector3(7, 0, 7)).Length() < 0.6f), "by the body");
        Assert.That(job.Stolen, Is.Empty);
    }

    [Test]
    public void SomebodyWhoDiesDownAPitDropsItWhereTheirCrewCanGetAtIt()
    {
        var house = WithVcr();
        house.Pits.Add(new Tile(4, 4));
        var (job, vcr, _) = Carrying(house);
        job.States[job.Id(EntityKind.Pit, 0)].State = FloorState.On;
        job.States[0].Position = new Vector3(4.5f, -2, 4.5f);
        job.Abandon();
        job.DropForCrew();
        var at = job.States[job.Id(EntityKind.Loot, vcr)].Position;
        Assert.That(at.Y, Is.Zero);
        Assert.That(Tile.At(at), Is.Not.EqualTo(new Tile(4, 4)));
        Assert.That(house.Floors, Does.Contain(Tile.At(at)), "in the house, on the floor");
    }

    [Test]
    public void EndingTheJobPutsBackWhatsInTheirHandsAndKeepsWhatsInTheVan()
    {
        var (job, vcr, watch) = Carrying(WithVcr());
        var was = job.House.Loot[watch].Position;
        job.States[0].Position = job.House.Van;
        Assert.That(job.TryLoadVan());
        Assert.That(job.CallItOff(), Is.EqualTo(new[] { watch }));
        Assert.That((job.Outcome, job.Held), Is.EqualTo((Outcome.Escaped, -1)));
        Assert.That(job.States[job.Id(EntityKind.Loot, watch)].Position, Is.EqualTo(was), "back on the table");
        Assert.That(job.Stolen.Select(l => l.Id), Is.EqualTo(new[] { "vcr" }));
    }

    [Test]
    public void SomethingPassedFromOneToAnotherOnlyCountsForTheLastOfThem()
    {
        var (job, vcr, _) = Carrying(WithVcr());
        job.DropForCrew();
        job.Acting = job.Join(new Vector3(7, 0, 7), 0);
        Assert.That(job.TryTake(vcr));
        Assert.That((job.Robbers[0].Took.Contains(vcr), job.Robbers[1].Took.Contains(vcr)), Is.EqualTo((false, true)));
    }

    /// <summary>They die here with a VCR in their hands. Returns where it ended up.</summary>
    static Vector3 DiesHolding(HouseLayout house, Vector3 at)
    {
        var (job, vcr, _) = Carrying(house);
        job.States[0].Position = at;
        job.Abandon();
        job.LetGo(dropped: true);
        Assert.That(job.StateOf(EntityKind.Loot, vcr), Is.EqualTo(LootState.Loose));
        var landed = job.States[job.Id(EntityKind.Loot, vcr)].Position;
        // And somebody else can walk up and take it.
        job.Acting = job.Join(landed + new Vector3(0.6f, 0, 0), 0);
        Assert.That(job.TryTake(vcr), "it can be picked up again");
        return landed;
    }

    [Test]
    public void SomethingDroppedLandsOffEveryKindOfTrap()
    {
        var kinds = new (string name, Action<HouseLayout, Tile> put)[]
        {
            ("live floor", (h, t) => h.ElectricFloors.Add(t)), ("trapdoor", (h, t) => h.Trapdoors.Add(t)), ("plate", (h, t) => h.Plates.Add(t)),
            ("snare", (h, t) => h.Snares.Add(t)), ("pit", (h, t) => h.Pits.Add(t)),
        };
        foreach (var (name, put) in kinds)
        {
            var house = WithVcr();
            var bad = new List<Tile> { new Tile(5, 5), new Tile(6, 5), new Tile(5, 6), new Tile(4, 5), new Tile(5, 4) }; // the next ones over as well
            foreach (var t in bad) put(house, t);
            var landed = DiesHolding(house, new Vector3(5.5f, 0, 5.5f));
            Assert.That(bad, Does.Not.Contain(Tile.At(landed)), name);
            Assert.That(house.Floors, Does.Contain(Tile.At(landed)), name);
            Assert.That((landed - new Vector3(5.5f, 0, 5.5f)).Length(), Is.LessThan(2.1f), name + ": as near as it can");
        }
    }

    [Test]
    public void SomethingDroppedDoesntLandInTheFurnitureOrThroughAWall()
    {
        var house = WithVcr(); // with a coffee table at (7, 8)
        var landed = DiesHolding(house, new Vector3(7, 0.45f, 8));
        var table = house.Furniture.Single(f => f.Id == "coffee_table");
        Assert.That(Math.Abs(landed.X - 7) > table.Box.X / 2 || Math.Abs(landed.Z - 8) > table.Box.Z / 2, $"not in the table, but it's at {landed}");
        // In a corner that's all trap, it goes further into the room, not outside, though that's nearer.
        house = WithVcr();
        foreach (int x in new[] { 3, 4, 5 })
            foreach (int z in new[] { 3, 4, 5 }) house.ElectricFloors.Add(new Tile(x, z));
        Assert.That(house.Floors, Does.Contain(Tile.At(DiesHolding(house, new Vector3(3.3f, 0, 3.3f)))));
    }

    [Test]
    public void AnArrestPutsBackWhatTheyHadAndAPitDoesntEatWhatsPutDownOverIt()
    {
        var (job, vcr, watch) = Carrying(WithVcr());
        job.End(Outcome.Busted, BreakIn.Cuffed);
        job.LetGo(dropped: false);
        foreach (int i in new[] { vcr, watch })
            Assert.That((job.StateOf(EntityKind.Loot, i), job.States[job.Id(EntityKind.Loot, i)].Position), Is.EqualTo((LootState.Loose, job.House.Loot[i].Position)));

        var house = WithVcr();
        house.Pits.Add(new Tile(7, 5));
        (job, vcr, _) = Carrying(house);
        job.States[0].Position = new Vector3(7.5f, 0, 6.3f);
        Assert.That(job.TryDrop(new Vector3(7.5f, -3, 5.5f), 0));
        Assert.That(job.States[job.Id(EntityKind.Loot, vcr)].Position.Y, Is.Zero);
    }

    /// <summary>Where two walls meet, there's no gap to slip through, whichever way it's aimed and however it's split into steps.</summary>
    [Test]
    public void NobodySlipsThroughWhereWallsMeet()
    {
        var solids = new Solids(new BreakIn(OneRoom(dog: false)));
        foreach (var corner in new[] { new Vector3(3, 0, 3), new Vector3(11, 0, 3), new Vector3(3, 0, 11), new Vector3(11, 0, 11) })
        {
            var inward = new Vector3(corner.X < 7 ? 1 : -1, 0, corner.Z < 7 ? 1 : -1);
            foreach (float far in new[] { 0.1f, 0.25f, 0.3f, 0.4f })
                foreach (float lean in new[] { 0.5f, 0.9f, 1, 1.1f, 2 })
                {
                    var off = new Vector3(inward.X * far, 0, inward.Z * far * lean);
                    var (inside, outside) = (corner + off, corner - off);
                    foreach (var (from, to) in new[] { (inside, outside), (outside, inside) })
                    {
                        string way = $"from {from} to {to}";
                        Assert.That(solids.StopsWalking(from, to, -1), way);
                        Assert.That(solids.StopsWalking(from, corner, -1) || solids.StopsWalking(corner, to, -1), $"{way}, stopping on the corner");
                        Assert.That(solids.Hides(from + Vector3.UnitY, to + Vector3.UnitY, true, true), $"reaching {way}");
                    }
                }
        }
        // Right by a corner there's still room to walk, indoors and out.
        Assert.That(solids.StopsWalking(new Vector3(3.3f, 0, 4.2f), new Vector3(4.2f, 0, 3.3f), -1), Is.False);
        Assert.That(solids.StopsWalking(new Vector3(2.7f, 0, 3.5f), new Vector3(2.7f, 0, 2.5f), -1), Is.False);
        Assert.That(solids.StopsWalking(new Vector3(2.5f, 0, 3.2f), new Vector3(3.2f, 0, 2.5f), -1), Is.False);
    }
}
