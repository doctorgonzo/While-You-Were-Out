using NUnit.Framework;
using WhileYouWereOut.Rules;
using WhileYouWereOut.Server;

/// <summary>Issue 34, step 1: a lot is how the last burglar left it.</summary>
public class ScenesTests
{
    string _path = "";

    [SetUp]
    public void Fresh() => _path = Path.Combine(Path.GetTempPath(), $"scenes-{Guid.NewGuid():N}.db");

    [TearDown]
    public void Gone()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { File.Delete(_path); } catch (IOException) { }
    }

    static int HouseLot() => Enumerable.Range(0, 60).First(i => Business.On(i) == null && StandIns.For(i).Loot.Any(l => !Catalog.IsCash(l.Id)));

    [Test]
    public void WhatWentStaysGoneTillItsBack()
    {
        var scenes = new Scenes(new Database(_path));
        int lot = HouseLot();
        var taken = StandIns.For(lot).Loot.First(l => !Catalog.IsCash(l.Id));
        scenes.After(lot, DateTime.UtcNow, new BreakIn(StandIns.For(lot)), [taken]);

        var next = scenes.Strip(lot, StandIns.For(lot));
        Assert.That(next.Loot.Any(l => Scenes.KeyOf(l) == Scenes.KeyOf(taken)), Is.False, "the next burglar doesn't find it");
        Assert.That(next.Loot.Count, Is.EqualTo(StandIns.For(lot).Loot.Count - 1 - StandIns.For(lot).Loot.Count(l => l.Inside == taken)), "and everything else is there");
        long back = scenes.Of(lot).Gone[Scenes.KeyOf(taken)] - Database.Now;
        Assert.That(back, Is.InRange(Scenes.BackSoonest - 5, Scenes.BackLatest), "it's back within the hour");

        scenes.Of(lot).Gone[Scenes.KeyOf(taken)] = Database.Now - 1;
        Assert.That(scenes.Strip(lot, StandIns.For(lot)).Loot.Count, Is.EqualTo(StandIns.For(lot).Loot.Count), "and then it's back");
    }

    [Test]
    public void AnAlarmThatsGoingIsStillGoingAndThenThePoliceTapeItOff()
    {
        var scenes = new Scenes(new Database(_path));
        int lot = HouseLot();
        var left = new BreakIn(StandIns.For(lot));
        left.HearAlarm(0, 40);
        scenes.After(lot, DateTime.UtcNow, left, []);

        Assert.That(scenes.HotFor(lot), Is.Not.Null, "the next one walks into it");
        Assert.That(scenes.HotFor(lot)!.Value.police, Is.InRange(38, 41), "with the police no further off than they were");
        Assert.That(scenes.Of(lot).Taped, Is.False);

        scenes.Of(lot).Police = Database.Now - 1; // and here they are
        Assert.That(scenes.HotFor(lot), Is.Null);
        Assert.That(scenes.Of(lot).Taped, "they taped the door off");

        var again = new Scenes(new Database(_path));
        Assert.That(again.Of(lot).Taped, "and it's still there after a restart");
        again.BreakTape(lot);
        Assert.That(again.Of(lot).Taped, Is.False, "till somebody opens the door");
        Assert.That(new Scenes(new Database(_path)).Of(lot).Taped, Is.False);
    }

    [Test]
    public void TapeComesDownWhenTheOwnersHomeOrAfterAWhileWhereNobodyIs()
    {
        var scenes = new Scenes(new Database(_path)) { IsNobodys = lot => lot == 1 };
        foreach (int lot in new[] { 1, 2 })
        {
            scenes.Of(lot).Police = Database.Now - Scenes.TapeLasts + 60;
            Assert.That(scenes.Of(lot).Taped, "the police have been, and not that long ago");
            scenes.Of(lot).TapedAt = Database.Now - Scenes.TapeLasts - 1;
        }
        Assert.That(scenes.Of(1).Taped, Is.False, "nobody's coming home to that one");
        Assert.That(scenes.Of(2).Taped, "and somebody is to this one");
        scenes.Tidy(2);
        Assert.That(scenes.Of(2).Taped, Is.False);
        Assert.That(new Scenes(new Database(_path)).Of(2).Taped, Is.False, "for good");

        scenes.Of(2).Police = Database.Now + 30;
        scenes.Tidy(2);
        Assert.That(scenes.Of(2).IsHot, Is.False, "the police don't tape up a house with its owner in it");
    }

    [Test]
    public void EverybodyIsToldAboutTheSameDoorsAndWindows()
    {
        int lot = Enumerable.Range(0, 60).First(i => Business.On(i) == null && new BreakIn(StandIns.For(i)).Windows.Count > 1);
        var plan = new BreakIn(StandIns.For(lot));
        string Window(int i) => Leftovers.KeyOf(EntityKind.Window, plan.States[plan.Id(EntityKind.Window, i)]);
        var broken = new EntityState { State = 1 };
        var scenes = new Scenes(new Database(_path));
        Assert.That(scenes.Of(lot).Marks, Is.Zero);
        scenes.Leave(lot, new() { [Window(0)] = broken, ["Window:99.0,1.5,99.0"] = broken, ["SafeDoor:1.0,0.0,1.0"] = broken });
        var (marks, left) = scenes.MarksOn(lot, StandIns.For(lot));
        Assert.That(left.Keys, Is.EqualTo(new[] { Window(0) }), "not what's inside, or what can't be seen from out here");
        Assert.That(marks, Is.Not.Zero);
        Assert.That(new Scenes(new Database(_path)).Of(lot).Marks, Is.EqualTo(marks), "it's the same after a restart");
        scenes.Leave(lot, new() { [Window(0)] = broken, [Window(1)] = broken });
        Assert.That(scenes.Of(lot).Marks, Is.Not.EqualTo(marks).And.Not.Zero);
        scenes.Repair(lot, Window(0));
        scenes.Repair(lot, Window(1));
        Assert.That(scenes.Of(lot).Marks, Is.Zero);
    }

    [Test]
    public void ATapeCutShortStartsWithThingsAsTheyWereByThen()
    {
        Tape.Sighting Saw(int thing, int state) => new(thing, new EntityState { State = state });
        var tape = new Tape { Camera = 0, Name = "Hall" };
        tape.Frames.Add(new Tape.Frame { Time = 1, Signal = true, SawRobber = true, Seen = { Saw(0, 0), Saw(5, 1) } });
        tape.Frames.Add(new Tape.Frame { Time = 9, Signal = true, Seen = { Saw(6, 1) } });
        tape.Frames.Add(new Tape.Frame { Time = 12, Signal = true, SawRobber = true, Seen = { Saw(2, 0) } });
        var cut = Tape.Since([tape], 10, id => id < 4).Single();
        Assert.That(cut.Frames.Select(f => f.Time), Is.EqualTo(new[] { 0f, 2f }));
        Assert.That(cut.Frames[0].Seen.Select(s => s.Entity), Is.EqualTo(new[] { 5, 6 }), "the door and the window, and not whoever did it");
        Assert.That(cut.Frames.Select(f => f.SawRobber), Is.EqualTo(new[] { false, true }));
        Assert.That(Tape.Since([tape], 0, _ => true).Single(), Is.SameAs(tape));
    }

    [Test]
    public void AQuietJobLeavesNothingHot()
    {
        var scenes = new Scenes(new Database(_path));
        int lot = HouseLot();
        scenes.After(lot, DateTime.UtcNow, new BreakIn(StandIns.For(lot)), []);
        Assert.That(scenes.HotFor(lot), Is.Null);
        Assert.That(scenes.Of(lot).Taped, Is.False);
        Assert.That(scenes.Strip(lot, StandIns.For(lot)).Loot.Count, Is.EqualTo(StandIns.For(lot).Loot.Count));
    }

    // Step 2: doors, windows and the rest stay how they were left.

    [Test]
    public void ARegisterThatsBackIsntStillOpenFromLastTime()
    {
        // Issue 73: it was stolen with its drawer open, and the one that replaced it couldn't be shut, emptied, or taken.
        int lot = Enumerable.Range(0, 200).First(i => Business.On(i)?.Id == "laundry");
        BreakIn Laundry() => new(StandIns.For(lot));
        int IndexOf(BreakIn job) => job.House.Loot.FindIndex(l => l.Id == "cash_register");
        int DrawerOf(BreakIn job) => job.Id(EntityKind.Appliance, job.ApplianceOf(job.House.Loot[IndexOf(job)]));
        var first = Laundry();
        var start = (EntityState[])first.States.Clone();
        first.States[DrawerOf(first)].State |= Appliance.Open;
        var open = Leftovers.Take(first, start);
        Assert.That(open.Keys.Single(), Does.StartWith("Appliance:"), "one that's only been opened stays open");
        Assert.That(Leftovers.IsLeftOpen(first.House.Loot[IndexOf(first)], open));
        var still = Laundry();
        Leftovers.Put(still, open);
        Assert.That(still.IsOpened(still.House.Loot[IndexOf(still)]));

        first.States[first.Id(EntityKind.Loot, IndexOf(first))].State = LootState.InVan;
        first.States[DrawerOf(first)].Position = new System.Numerics.Vector3(6.1f, 0.9f, -5.3f);
        Assert.That(Leftovers.Take(first, start), Is.Empty, "nothing's left of one that's gone");

        // What the server saved before this was fixed.
        var stale = new Dictionary<string, EntityState> { [open.Keys.Single()] = first.States[DrawerOf(first)] };
        var next = Laundry();
        next.House.FillSafes(Catalog.UnknownSlot);
        Assert.That(Leftovers.Put(next, stale), Is.Empty);
        Assert.That(Leftovers.IsLeftOpen(next.House.Loot[IndexOf(next)], stale), Is.False);
        Assert.That(next.IsOpened(next.House.Loot[IndexOf(next)]), Is.False);
        next.States[next.Me.Id].Position = next.House.Loot[IndexOf(next)].Position with { Y = 0 } + new System.Numerics.Vector3(0, 0, 0.9f);
        Assert.That(next.CanTake(IndexOf(next)), "and it's there to take");
        Assert.That(next.CanUse(next.ApplianceOf(next.House.Loot[IndexOf(next)])), "or open");

        // Moved across the room with its drawer open, it's the same one.
        var moves = Laundry();
        moves.States[moves.Id(EntityKind.Loot, IndexOf(moves))].Position += new System.Numerics.Vector3(1, 0, 0);
        moves.States[DrawerOf(moves)].Position += new System.Numerics.Vector3(1, 0, 0);
        moves.States[DrawerOf(moves)].State |= Appliance.Open;
        var after = Laundry();
        Leftovers.Put(after, Leftovers.Take(moves, start));
        Assert.That(after.IsOpened(after.House.Loot[IndexOf(after)]));
    }

    [Test]
    public void TheNextBurglarFindsItHowTheLastOneLeftIt()
    {
        int lot = Enumerable.Range(0, 60).First(i => Business.On(i) == null && new BreakIn(StandIns.For(i)).Windows.Count > 0 && StandIns.For(i).Loot.Count(l => l.Inside == null && l.Id != Catalog.Vault) > 1);
        var first = new BreakIn(StandIns.For(lot));
        var start = (EntityState[])first.States.Clone();
        int window = first.Id(EntityKind.Window, 0);
        first.States[window].State = 1; // smashed
        int moved = first.House.Loot.FindIndex(1, l => l.Inside == null && l.Id != Catalog.Vault);
        first.States[first.Id(EntityKind.Loot, moved)].Position += new System.Numerics.Vector3(0.5f, 0, 0); // put down over there
        var left = Leftovers.Take(first, start);
        Assert.That(left, Has.Count.EqualTo(2), "only what changed");

        var scenes = new Scenes(new Database(_path));
        scenes.Leave(lot, left);
        var again = new Scenes(new Database(_path)); // after a restart

        // Something went missing first, so everything after it in the list moved up one.
        var house = StandIns.For(lot);
        house.Loot.RemoveAt(0);
        var next = new BreakIn(house);
        string told = Leftovers.Put(next, again.LeftIn(lot));
        Assert.That(next.StateOf(EntityKind.Window, 0), Is.EqualTo(1), "the window's still smashed");
        Assert.That(next.States[next.Id(EntityKind.Loot, moved - 1)].Position, Is.EqualTo(first.States[first.Id(EntityKind.Loot, moved)].Position), "and that's still over there");

        var game = new BreakIn(house);
        Leftovers.Read(game, told);
        Assert.That(game.StateOf(EntityKind.Window, 0), Is.EqualTo(1), "in the burglar's game too");

        string windowKey = left.Keys.Single(k => Leftovers.KindOf(k) == EntityKind.Window);
        again.Tidy(lot);
        Assert.That(again.LeftIn(lot).Keys, Is.EqualTo(new[] { windowKey }), "the owner put things back, but the window's still broken");
        again.Leave(lot, left);
        again.Of(lot).LeftAt = Database.Now - Scenes.BackLatest - 1;
        Assert.That(again.LeftIn(lot).Keys, Is.EqualTo(new[] { windowKey }), "and later on, it still is");

        Assert.That(again.Repair(lot, "Loot:1,2,3"), Is.False, "nothing to fix there");
        Assert.That(again.Repair(lot, windowKey), "until the owner takes a hammer to it");
        Assert.That(new Scenes(new Database(_path)).LeftIn(lot), Is.Empty, "and it stays fixed");
    }

    [Test]
    public void APlaceWithNoOwnerGetsFixedByItself()
    {
        // Issues 75 and 87: shops stayed smashed up for good, with the safe standing open and nothing to be seen in it.
        const int lot = 6;
        const string door = "Door:8.5,1.0,9.0", window = "Window:12.5,1.5,15.0", safe = "SafeDoor:13.6,0.3,9.6";
        var broken = new EntityState { State = DoorState.Smashed };
        var open = new EntityState { State = 1 };
        var scenes = new Scenes(new Database(_path));
        scenes.Leave(lot, new() { [door] = broken, [safe] = open }, mends: true);
        foreach (long at in scenes.Of(lot).Mends.Values) Assert.That(at - Database.Now, Is.InRange(Scenes.BackSoonest - 5, Scenes.BackLatest));
        Assert.That(scenes.LeftIn(lot), Has.Count.EqualTo(2), "but not right away");

        // Robbed again before then: what was broken already doesn't start over.
        long due = scenes.Of(lot).Mends[safe] = Database.Now + 60;
        scenes.Leave(lot, new() { [door] = broken, [safe] = open, [window] = open }, mends: true);
        Assert.That(scenes.Of(lot).Mends[safe], Is.EqualTo(due));
        Assert.That(scenes.Of(lot).Mends, Has.Count.EqualTo(3));

        var again = new Scenes(new Database(_path)); // after a restart
        Assert.That(again.Of(lot).Mends[safe], Is.EqualTo(due));
        bool looked = false;
        again.Changed = _ => looked = true;
        again.Of(lot).Mends[safe] = Database.Now - 1;
        Assert.That(again.LeftIn(lot).Keys, Is.EquivalentTo(new[] { door, window }), "the safe's shut again, and the rest is still to do");
        Assert.That(looked, "and the street hears about it");
        Assert.That(new Scenes(new Database(_path)).LeftIn(lot), Has.Count.EqualTo(2), "and it stays fixed");
    }

    [Test]
    public void ARegisterFillsUpAgainHoweverManyPeopleComeIn()
    {
        // Issues 73 and 75: every visit started the hour over, so in a busy shop it stayed empty for good.
        const int lot = 6;
        const string register = "Appliance:4.0,1.0,6.0", lamp = "Appliance:2.0,1.0,2.0";
        Dictionary<string, EntityState> Left() => new() { [register] = new EntityState { State = Appliance.Open }, [lamp] = new EntityState { State = 1 } };
        var scenes = new Scenes(new Database(_path));
        scenes.Leave(lot, Left(), true, DateTime.UtcNow);
        long due = scenes.Of(lot).Mends[register];
        Assert.That(due - Database.Now, Is.InRange(Scenes.BackSoonest - 5, Scenes.BackLatest));
        Assert.That(scenes.Of(lot).Mends, Has.Count.EqualTo(1), "a lamp that's on isn't anything to fix");
        due = scenes.Of(lot).Mends[register] = Database.Now + 60;
        scenes.Leave(lot, Left(), true, DateTime.UtcNow);
        Assert.That(scenes.Of(lot).Mends[register], Is.EqualTo(due), "somebody else coming in doesn't start it over");

        // Somebody was in there when it was filled, and it's still open to them.
        var cameIn = DateTime.UtcNow.AddMinutes(-3);
        scenes.Of(lot).Mends[register] = Database.Now - 1;
        Assert.That(scenes.LeftIn(lot).Keys, Is.EqualTo(new[] { lamp }));
        scenes.Leave(lot, Left(), true, cameIn);
        Assert.That(scenes.LeftIn(lot).Keys, Is.EqualTo(new[] { lamp }), "it stays full when they leave");
        scenes.Leave(lot, Left(), true, DateTime.UtcNow.AddSeconds(2));
        Assert.That(scenes.LeftIn(lot), Has.Count.EqualTo(2), "until the next one empties it");

        scenes.Leave(lot, Left());
        Assert.That(scenes.Of(lot).Mends, Is.Empty, "a player's own shop waits for them");
    }

    [Test]
    public void WhatWasBrokenBeforeAnythingGotFixedByItselfIsFixedToo()
    {
        const int lot = 6;
        const string window = "Window:12.5,1.5,15.0";
        var scenes = new Scenes(new Database(_path));
        scenes.Leave(lot, new() { [window] = new EntityState { State = 1 } });
        Assert.That(scenes.Of(lot).Mends, Is.Empty, "a player's place waits for its owner");
        scenes.Of(lot).LeftAt = Database.Now - Scenes.BackLatest - 1;
        Assert.That(scenes.LeftIn(lot), Has.Count.EqualTo(1));
        scenes.LeaveToMend(lot);
        Assert.That(scenes.LeftIn(lot), Is.Empty, "and one with no owner is long overdue");
    }

    [Test]
    public void OnlyWhatsBrokenNeedsAHammer()
    {
        var smashed = new EntityState { State = DoorState.Smashed };
        Assert.That(Leftovers.IsDamage("Door:1.0,0.0,2.0", smashed), "a smashed door");
        Assert.That(Leftovers.IsDamage("Door:1.0,0.0,2.0", new EntityState { State = DoorState.Open }), Is.False, "not one left open");
        Assert.That(Leftovers.IsDamage("Window:1.0,0.0,2.0", new EntityState { State = 1 }), "a broken window");
        Assert.That(Leftovers.IsDamage("Appliance:1.0,0.0,2.0", new EntityState { State = 1 }), Is.False, "not a lamp left on");
        Assert.That(Leftovers.RepairCost(Leftovers.KindOf("Wall:1.0,0.0,2.0")), Is.GreaterThan(0), "and fixing costs something");

        var damage = new Dictionary<string, EntityState> { ["Door:1.0,0.0,2.0"] = smashed };
        Assert.That(Leftovers.ReadLines(Leftovers.Write(damage))["Door:1.0,0.0,2.0"].State, Is.EqualTo(DoorState.Smashed), "and it gets to the owner's game");
    }

    [Test]
    public void AWindowTheOwnerFixesLooksFixed()
    {
        int lot = Enumerable.Range(0, 60).First(i => Business.On(i) == null && new BreakIn(StandIns.For(i)).Windows.Count > 0);
        var home = new BreakIn(StandIns.For(lot));
        var built = (EntityState[])home.States.Clone(); // before hearing what the burglar did
        int window = home.Id(EntityKind.Window, 0);
        home.States[window].State = 1;
        var damage = Leftovers.DamageIn(Leftovers.Take(home, built));
        Assert.That(Leftovers.Show(home, built, damage).Keys, Is.EqualTo(new[] { window }));
        damage.Clear();
        Assert.That(Leftovers.Show(home, built, damage), Is.Empty);
        Assert.That(home.States[window].State, Is.EqualTo(0));
    }

    [Test]
    public void EverythingThatBreaksCanBeLookedAtToFixIt()
    {
        // A smashed door, a sawn wall, an open trapdoor, and a fallen piano left nothing to look at, and looking at a safe didn't count as looking at its lock.
        var stillThere = new[] { EntityKind.Window, EntityKind.Camera, EntityKind.PhoneLine, EntityKind.AlarmWire };
        var seen = new HashSet<EntityKind>();
        for (int lot = 0; lot < 60; lot++)
        {
            var layout = StandIns.For(lot);
            var tile = layout.Rooms.First();
            layout.Trapdoors.Add(tile);
            layout.Hangings.Add(new Hanging(HangingKind.Piano, tile, 90));
            layout.Hangings.Add(new Hanging(HangingKind.Cans, tile, 0));
            var home = new BreakIn(layout);
            foreach (var (kind, index, id) in home.Everything())
            {
                string key = Leftovers.KeyOf(kind, home.States[id]);
                if (!Leftovers.IsDamage(key, new EntityState { State = DoorState.Smashed })) continue;
                seen.Add(kind);
                var broken = new Dictionary<int, string> { [id] = key };
                if (kind == EntityKind.SafeDoor)
                {
                    Assert.That(Leftovers.LookedAt(home, broken, home.Id(EntityKind.Loot, index)), Is.EqualTo(key), "looking at a safe is looking at its lock");
                    continue;
                }
                Assert.That(Leftovers.LookedAt(home, broken, id), Is.EqualTo(key));
                if (stillThere.Contains(kind)) continue;
                Assert.That(Leftovers.GapOf(home, id), Is.Not.Null, $"a {kind} that's gone has to leave somewhere to look");
                var (center, size, _) = Leftovers.GapOf(home, id)!.Value;
                var from = home.States[id].Position - center;
                Assert.That(new System.Numerics.Vector2(from.X, from.Z).Length(), Is.LessThan(0.01f), $"where the {kind} was");
                Assert.That(center.Y + size.Y / 2, Is.GreaterThan(home.States[id].Position.Y - 3).And.LessThan(home.States[id].Position.Y + 3));
            }
        }
        Assert.That(seen, Is.SupersetOf(new[] { EntityKind.Door, EntityKind.Wall, EntityKind.SafeDoor, EntityKind.Trapdoor, EntityKind.Hanging }), "all of them came up");
        Assert.That(Leftovers.LookedAt(new BreakIn(StandIns.For(0)), new Dictionary<int, string>(), -1), Is.Null, "the van, say");
    }

    [Test]
    public void FixingSaysToHoldTheKey()
    {
        Assert.That(Leftovers.HoldPrompt(EntityKind.Window), Is.EqualTo("Hold to fix the window, $20"));
        Assert.That(Leftovers.HoldPrompt(EntityKind.Hanging), Is.EqualTo("Hold to hang it back up, $25"));
    }
}
