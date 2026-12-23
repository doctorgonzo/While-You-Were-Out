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
        Assert.That(back, Is.InRange(Scenes.BackSoonest - 5, Scenes.BackLatest), "it's back in a few hours");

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
        Assert.That(again.LeftIn(lot).Keys, Is.EqualTo(new[] { windowKey }), "and a few hours on, it still is");

        Assert.That(again.Repair(lot, "Loot:1,2,3"), Is.False, "nothing to fix there");
        Assert.That(again.Repair(lot, windowKey), "until the owner takes a hammer to it");
        Assert.That(new Scenes(new Database(_path)).LeftIn(lot), Is.Empty, "and it stays fixed");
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
    public void FixingSaysToHoldTheKey()
    {
        Assert.That(Leftovers.HoldPrompt(EntityKind.Window), Is.EqualTo("Hold to fix the window, $20"));
        Assert.That(Leftovers.HoldPrompt(EntityKind.Hanging), Is.EqualTo("Hold to hang it back up, $25"));
    }
}
