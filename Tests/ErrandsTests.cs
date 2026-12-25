using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>What people do with themselves when they aren't at work. (docs/plan-people.md, step 2)</summary>
public sealed class ErrandsTests
{
    const int PerSide = 32;

    /// <summary>The first day of a real one, in the summer and at Christmas.</summary>
    static readonly int[] Seasons = [Day(new DateTime(2026, 7, 10, 0, 0, 0, DateTimeKind.Utc)), Day(new DateTime(2026, 12, 25, 0, 0, 0, DateTimeKind.Utc))];

    static int Day(DateTime utc) => TownClock.DayAt(utc);
    static IEnumerable<int> Lots => Enumerable.Range(0, PerSide * 2).Where(l => Business.On(l) == null);
    static string Say(Outing o) => $"lot {o.Lot}, {o.What} at {TownClock.Show(Lives.HourOf(o.Leaves))}, day {(int)(o.Leaves / 3600)}";
    static IEnumerable<Outing> All(int days, Func<Errand, bool>? drawn = null) =>
        Seasons.SelectMany(first => Enumerable.Range(first, days)).SelectMany(day => Lots.SelectMany(lot => Errands.On(lot, day, drawn)));

    [Test]
    public void TheClockGoesBothWays()
    {
        var now = new DateTime(2026, 12, 25, 17, 23, 5, DateTimeKind.Utc);
        Assert.That((Lives.Utc(Lives.Clock(now)) - now).TotalSeconds, Is.EqualTo(0).Within(0.01));
    }

    [Test]
    public void TheSameDayAlwaysComesOutTheSame()
    {
        static string Said(int lot, int day) => string.Join("; ", Errands.On(lot, day).Select(o => $"{o.What} {o.Leaves:0.00} {o.Back:0.00} {o.Other}"));
        foreach (int lot in Lots)
        {
            string first = Said(lot, Seasons[0] + 3);
            Errands.On(lot + 2, Seasons[1]);
            Assert.That(Said(lot, Seasons[0] + 3), Is.EqualTo(first));
        }
    }

    [Test]
    public void NoTwoDaysInARowStartTheSame()
    {
        var picked = new Dictionary<Errand, int>();
        int busy = 0;
        foreach (int start in Seasons)
            foreach (int lot in Lots)
            {
                var last = Errand.None;
                for (int day = start; day < start + 20; day++)
                {
                    var today = Errands.On(lot, day);
                    var first = Errands.FirstOf(today);
                    if (first != Errand.None) Assert.That(first, Is.Not.EqualTo(last), $"lot {lot}, day {day}");
                    last = first;
                    if (today.Count > 0) busy++;
                    foreach (var o in today) picked[o.What] = picked.GetValueOrDefault(o.What) + 1;
                }
            }
        TestContext.Out.WriteLine($"{busy} days with something on; " + string.Join(", ", picked.OrderBy(p => p.Key).Select(p => $"{p.Key} {p.Value}")));
        foreach (var what in new[] { Errand.Mail, Errand.Shovel, Errand.Shop, Errand.Talk, Errand.Walk }) Assert.That(picked.GetValueOrDefault(what), Is.GreaterThan(20), $"{what} hardly ever happens");
        Assert.That(picked.Keys, Has.No.Member(Errand.Water).And.No.Member(Errand.Sweep), "there's nothing to see yet");
    }

    [Test]
    public void EverythingSuitsTheHourAndTheWeather()
    {
        var seen = new HashSet<Errand>();
        foreach (var o in All(24, _ => true))
        {
            seen.Add(o.What);
            Assert.That(o.Back, Is.GreaterThan(o.Leaves));
            for (double at = o.Leaves; at <= o.Back; at += 3)
            {
                var utc = Lives.Utc(at);
                float hour = Lives.HourOf(at), rain = Weather.RainAt(utc);
                bool lies = Season.IsSnowy(utc);
                Assert.That(hour, Is.InRange(7, 22.6), Say(o));
                if (o.What is Errand.Water or Errand.Sweep) Assert.That(rain == 0 && !lies, Say(o));
                if (o.What is Errand.Talk or Errand.Walk) Assert.That(rain, Is.EqualTo(0).Within(0.01), Say(o));
                if (o.What == Errand.Shovel) Assert.That(lies, Say(o));
                if (o.What == Errand.Shop) Assert.That(Business.On(o.Other).IsOpenAt(hour), $"{Say(o)}: {Business.On(o.Other).Name} is shut");
            }
        }
        Assert.That(seen, Is.EquivalentTo(Enum.GetValues<Errand>().Where(e => e != Errand.None)), "every one of them happens once it's drawn");
    }

    [Test]
    public void NobodysOutTwiceAtOnce()
    {
        foreach (int start in Seasons)
            foreach (int lot in Lots)
                for (int day = start; day < start + 20; day++)
                {
                    var all = Lives.Going(lot, day).Concat(Errands.On(lot, day, _ => true)).OrderBy(o => o.Leaves).ToList();
                    for (int i = 1; i < all.Count; i++)
                        Assert.That(all[i].Leaves - all[i - 1].Back, Is.GreaterThan(2 * Lives.GetsReady), $"{Say(all[i - 1])}, then {Say(all[i])}");
                }
    }

    [Test]
    public void TwoWhoTalkAreBothThereForAllOfIt()
    {
        int talks = 0;
        foreach (var o in All(12).Where(o => o.What == Errand.Talk))
        {
            var other = Errands.On(o.Other, (int)Math.Floor(o.Leaves / TownClock.DaySeconds)).Single(e => e.What == Errand.Talk);
            Assert.That((other.Other, other.Meets, other.Talks), Is.EqualTo((o.Lot, o.Meets, o.Talks)));
            for (double at = o.Meets + 0.2; at < o.Meets + o.Talks - 0.2; at += 2)
            {
                var (me, you) = (o.Seen(at, PerSide, out _)!.Value, other.Seen(at, PerSide, out _)!.Value);
                Assert.That((me.Doing, you.Doing), Is.EqualTo(("talk", "talk")), Say(o));
                Assert.That(Vector2.Distance(me.At, you.At), Is.InRange(0.9, 1.6), Say(o));
                float toward = Route.YawOf(you.At - me.At), off = ((me.Yaw - toward) % 360 + 540) % 360 - 180;
                Assert.That(MathF.Abs(off), Is.LessThan(20), $"{Say(o)}: they've got their back to them");
            }
            talks++;
        }
        Assert.That(talks, Is.GreaterThan(50));
    }

    [Test]
    public void TheyreWhereTheyShouldBeTheWholeTime()
    {
        var fastest = new Dictionary<Errand, float>();
        var doing = new Dictionary<Errand, float>();
        foreach (var o in All(8, _ => true))
        {
            var yard = Lives.WayOut(o.Lot);
            Vector2? last = null;
            float busy = 0;
            for (double at = o.Leaves; at < o.Back; at += 0.25)
            {
                Assert.That(o.Seen(at, PerSide, out _), Is.Not.Null, $"{Say(o)}: nobody can see them");
                var m = o.Seen(at, PerSide, out _)!.Value;
                if (last is { } was)
                {
                    float fast = Vector2.Distance(was, m.At) / 0.25f;
                    fastest[o.What] = Math.Max(fastest.GetValueOrDefault(o.What), fast);
                    Assert.That(fast, Is.LessThan(3.4f), $"{Say(o)}: that's no walk");
                }
                last = m.At;
                if (m.Doing != null) busy += 0.25f;
                Assert.That(MathF.Abs(m.At.Y), Is.GreaterThan(Road.Half), $"{Say(o)}: out in the road");
                Assert.That(m.At.Y > 0, Is.EqualTo(o.Lot % 2 == 0), $"{Say(o)}: the wrong side of it");
                if (Errands.IsOutFront(o.What) && o.What != Errand.Talk) Assert.That(Road.HouseAt(m.At.X), Is.EqualTo(o.Lot / 2), $"{Say(o)}: that's next door");
            }
            Assert.That(Vector2.Distance(o.Seen(o.Leaves, PerSide, out _)!.Value.At, yard[0]), Is.LessThan(0.1f), Say(o));
            Assert.That(Vector2.Distance(last!.Value, yard[0]), Is.LessThan(1), $"{Say(o)}: they don't get home");
            if (o.What != Errand.Walk) Assert.That(busy, Is.GreaterThan(3), $"{Say(o)}: they hardly did it");
            doing[o.What] = doing.TryGetValue(o.What, out float least) ? Math.Min(least, busy) : busy;
        }
        TestContext.Out.WriteLine(string.Join(", ", fastest.Select(f => $"{f.Key} up to {f.Value:0.0} m/s, at it for {doing[f.Key]:0} s or more")));
    }

    [Test]
    public void AShopsCustomersStayOnTheirSideOfTheCounter()
    {
        var shops = Enumerable.Range(0, 256).Where(l => Business.On(l) != null).GroupBy(l => Business.On(l).Id).Select(g => g.First()).ToList();
        foreach (int lot in shops)
        {
            var shop = Business.On(lot);
            var house = shop.Layout();
            var floor = ShopFloor.Of(shop);
            Assert.That(floor.WayIn, Has.Count.GreaterThan(1), $"{shop.Name}: no way in");
            Assert.That(floor.Stops, Is.Not.Empty, $"{shop.Name}: nothing to look at");
            var furniture = house.Furniture.Where(f => Catalog.Find(f.Id) is { Flat: false, OnWall: false, OnWindow: false } && f.Position.Y < 1).ToList();
            for (int a = -1; a < floor.Stops.Count; a++)
                for (int b = -1; b < floor.Stops.Count; b++)
                {
                    if (a == b) continue;
                    var from = a < 0 ? floor.WayIn[^1] : floor.Stops[a].at;
                    foreach (var to in floor.Way(a, b))
                    {
                        for (float t = 0; t <= 1; t += 0.05f)
                        {
                            var at = Vector2.Lerp(from, to, t);
                            Assert.That(shop.IsForStaff(new Vector3(at.X, 0, at.Y)), Is.False, $"{shop.Name}: behind the counter at {at}, from {a} to {b}");
                            foreach (var f in furniture)
                            {
                                var half = HouseRules.Footprint(f.Box, f.Yaw);
                                Assert.That(MathF.Abs(at.X - f.Position.X) < half.X - 0.05f && MathF.Abs(at.Y - f.Position.Z) < half.Z - 0.05f, Is.False, $"{shop.Name}: through the {f.Id} at {at}");
                            }
                        }
                        from = to;
                    }
                }
            TestContext.Out.WriteLine($"{shop.Name}: {floor.Stops.Count} stops");
        }
    }

    [Test, Explicit("a measurement")]
    public void HowLongItTakes()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        double Took() { double ms = watch.Elapsed.TotalMilliseconds; watch.Restart(); return ms; }
        double yards = 0, shops = 0, worst = 0;
        foreach (int lot in Lots.Skip(1)) { Took(); Lives.WayOut(lot); yards = Math.Max(yards, Took()); }
        foreach (int lot in Enumerable.Range(0, 64).Where(l => Business.On(l) != null)) { Took(); ShopFloor.Of(Business.On(lot)); shops = Math.Max(shops, Took()); }
        Took();
        Lives.FindWays(PerSide);
        double rest = Took();
        foreach (var o in All(3)) { Took(); o.Seen(o.Leaves + 5, PerSide, out _); worst = Math.Max(worst, Took()); }
        Took();
        foreach (int lot in Lots) Lives.IsHome(lot, Lives.Clock(Seasons[1] + 7, 12));
        TestContext.Out.WriteLine($"worst yard {yards:0.0} ms, worst shop {shops:0.0} ms, the mailboxes {rest:0} ms, worst errand after that {worst:0.00} ms, everybody's new day {Took():0.0} ms");
    }

    [Test]
    public void SomebodyWhoseShopOrNeighborIsGoneTakesAWalk()
    {
        foreach (var o in All(3).Where(o => o.Other >= 0))
            for (double at = o.Leaves; at < o.Back - 0.5; at += 1)
            {
                Assert.That(o.Seen(at, PerSide, out _, _ => false), Is.Not.Null, Say(o));
                Assert.That(o.Seen(at, PerSide, out _, _ => false)!.Value.Doing, Is.Null, Say(o));
                Assert.That(MathF.Abs(o.Seen(at, PerSide, out _, l => l != o.Other)!.Value.At.Y), Is.LessThan(Road.Edge + 20));
            }
    }

    [Test]
    public void SomebodyWhosLateLeavesLateToo()
    {
        var o = All(3).First(o => o.What == Errand.Mail);
        Assert.That(Lives.IsHome(o.Lot, o.Leaves + 5), Is.False);
        Assert.That(Lives.IsHome(o.Lot, o.Leaves + 5, 8), "they'd be nowhere at all otherwise");
        Assert.That(Lives.IsHome(o.Lot, o.Back + 5, 8), Is.False);
        Assert.That(Lives.IsSettled(o.Lot, o.Leaves + 5, 8), Is.False);
        Assert.That(Lives.IsSettled(o.Lot, o.Back + 40, 8), "and by then nobody can tell");
        Assert.That(Lives.IsSettled(o.Lot, o.Back + 40, 50), Is.False);
        Assert.That(Lives.IsOutFront(o.Lot, o.Leaves + 5) && !Lives.IsOutFront(o.Lot, o.Back + 5));
    }

    [Test]
    public void TheAlarmIsOffWhileTheyreOutFront()
    {
        int day = (int)(DateTime.Now.Date - DateTime.UnixEpoch).TotalDays;
        foreach (bool outFront in new[] { true, false })
        {
            // Somewhere with an alarm, while they're getting the mail, and while they're at work.
            var (lot, clock) = Lots.Where(l => l > 3 && StandIns.For(l).HasAlarmPanel).SelectMany(l => outFront ? Errands.On(l, day).Where(o => Errands.IsOutFront(o.What) && o.What != Errand.Talk).Select(o => (l, o.Leaves + 8))
                : Lives.Going(l, day).Where(o => !o.Stroll && !o.Away && Lives.OutNow(l, Lives.Clock(day, 12))?.Leaves == o.Leaves).Select(_ => (l, Lives.Clock(day, 12)))).First();
            using var server = new TestServer(null, "--testHour", FormattableString.Invariant($"{(clock - Lives.Clock(day, 0)) / Lives.Hour}"), "--testResidents", "true", "--rules:burglarHours", "0");
            var burglar = server.Join("Burglar");
            var job = burglar.Need("POST", $"/street/{lot}/rob");
            var start = StandIns.For(lot).Start;
            string reply = burglar.Need("POST", "/robbery/" + job.GetProperty("id").GetString(), new { number = 1, text = FormattableString.Invariant($"move 0.05 {start.X} {start.Y} {start.Z} 0 0 0") }).GetProperty("reply").GetString()!;
            Assert.That(reply, Does.Not.Contain("owner "), "they're outside");
            Assert.That(job.GetProperty("disarmed").GetBoolean(), Is.EqualTo(outFront), $"lot {lot}");
        }
    }
}
