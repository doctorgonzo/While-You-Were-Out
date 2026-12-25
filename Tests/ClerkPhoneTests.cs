using System;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>A shop's phone rings, and whoever's working walks over and answers it. (0.8.11)</summary>
public sealed class ClerkPhoneTests
{
    const float Dt = 0.05f;
    static float Flat(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();

    static BreakIn Open(Business shop, float later = 0)
    {
        var job = new BreakIn(shop.Layout()) { StartHour = shop.Opens + 1 + later / TownClock.DaySeconds * 24, PoliceTake = 300 };
        job.StartShift();
        Assert.That(job.HasClerk);
        return job;
    }

    /// <summary>Nobody's in there but the clerk. The burglar's out by the road.</summary>
    static void Run(BreakIn job, float seconds, Func<bool> each = null)
    {
        for (float t = 0; t < seconds; t += Dt)
        {
            if (each?.Invoke() == true) return;
            job.MoveRobber(new Vector3(8, 0, -6), 0, 0, 0, Dt);
        }
    }

    [Test]
    public void TheyAlwaysGetToItBeforeItStopsRinging()
    {
        foreach (var shop in Business.TheBanks)
            for (float t = 0; t < 200; t += 0.25f)
            {
                var (at, _, _) = shop.Shift.At(t);
                Assert.That((shop.Shift.Place(shop.Shift.Along(t)).at - at).Length(), Is.LessThan(0.01f), $"{shop.Id} at {t}");
                Assert.That(shop.Shift.Answers(t), Is.InRange(Rules.Phones.Notices, Rules.Phones.RingsFor - 2), $"{shop.Id} at {t}");
            }
    }

    [Test]
    public void FromTheStreetTheyWalkOverStayOnItAndGoBackToWork()
    {
        foreach (var shop in Business.TheBanks)
            for (int start = 0; start < 50; start += 7)
            {
                float hour = shop.Opens + 1 + start / (float)TownClock.DaySeconds * 24, took = -1;
                var clerk = new ClerkOnCall();
                var last = clerk.Run(shop, hour, false, false, Dt).Value.Position;
                float should = shop.Shift.Answers(BreakIn.ShiftTime(hour));
                EntityState Step(float t, bool ringing, bool onIt)
                {
                    var now = clerk.Run(shop, hour + t / TownClock.DaySeconds * 24, ringing, onIt, Dt).Value;
                    Assert.That(Flat(now.Position, last), Is.LessThan(2 * Dt + 0.01f), $"{shop.Id} jumped at {t}");
                    last = now.Position;
                    return now;
                }
                float at = 0;
                for (; at < 20 && took < 0; at += Dt)
                    if (Flat(Step(at, true, false).Position, shop.Shift.Path[0]) < 0.001f && at > Rules.Phones.Notices) took = at;
                Assert.That(took, Is.EqualTo(should).Within(0.2f), $"{shop.Id}: the server says it's answered as they get there");
                for (float end = at + 15; at < end; at += Dt)
                    Assert.That((Flat(Step(at, false, true).Position, shop.Shift.Path[0]), clerk.Talking), Is.EqualTo((0f, true)), "they stay on it");
                bool back = false;
                for (float end = at + 90; at < end && !back; at += Dt)
                    back = Step(at, false, false).Position == BreakIn.ClerkAt(shop, hour + at / TownClock.DaySeconds * 24).Value.Position;
                Assert.That((back, clerk.Talking), Is.EqualTo((true, false)), $"{shop.Id} never went back to work");
            }
    }

    [Test]
    public void SomebodyWhosAlreadyOnItWhenYouGetThereIsTalking()
    {
        foreach (var shop in Business.TheBanks)
        {
            var clerk = new ClerkOnCall();
            var at = clerk.Run(shop, shop.Opens + 1, false, true, Dt).Value.Position;
            Assert.That((Flat(at, shop.Shift.Path[0]), clerk.Talking), Is.EqualTo((0f, true)), shop.Id);
        }
    }

    /// <summary>Smash one, and it's glass that breaks. (Issue 114)</summary>
    [Test]
    public void EveryShopSoundsLikeItself()
    {
        string[] all = ["shop_diner_inside", "shop_store_inside", "shop_arcade_inside", "shop_laundry_inside", "shop_quiet_inside"];
        Assert.That(Business.ToOpen.Select(b => b.Inside(true)), Is.All.AnyOf(all));
        Assert.That(all, Is.All.Matches<string>(s => Business.ToOpen.Any(b => b.Inside(true) == s)), "none of them goes unheard");
        Assert.That(Business.ToOpen.Select(b => b.Inside(false)), Is.All.EqualTo("shop_shut_inside"));
        Assert.That(Business.Find("diner").Inside(true), Is.EqualTo("shop_diner_inside"));
    }

    [Test]
    public void EveryShopHasOneGlassDoorAndNoHouseHasAny()
    {
        int shops = 0;
        for (int lot = 0; lot < 80; lot++)
        {
            if (StandIns.For(lot) is not { } house) continue;
            var glass = new BreakIn(house).Doors.Where(house.IsGlassDoor).ToList();
            Assert.That(glass.Count, Is.EqualTo(house.Business == null ? 0 : 1), $"lot {lot}");
            if (house.Business == null) continue;
            shops++;
            Assert.That(glass[0].Kind, Is.EqualTo(EdgeKind.FrontDoor));
        }
        Assert.That(shops, Is.GreaterThan(2));
    }

    [Test]
    public void DuringAJobTheyWalkOverAndStayTillItsOver()
    {
        foreach (var shop in Business.TheBanks)
        {
            var job = Open(shop, 30);
            var till = shop.Shift.Path[0];
            float fastest = 0;
            var last = job.Other.Position;
            Run(job, 18, () =>
            {
                fastest = Math.Max(fastest, Flat(job.Other.Position, last) / Dt);
                last = job.Other.Position;
                return job.ClerkPhone() == true;
            });
            Assert.That((job.ClerkIsOnPhone, Flat(job.Other.Position, till)), Is.EqualTo((true, 0f)), shop.Id);
            Assert.That(fastest, Is.LessThan(1.6f), "nobody runs to a phone");
            Run(job, 20, () => { Assert.That(job.ClerkPhone(), Is.True); return false; });
            Assert.That(Flat(job.Other.Position, till), Is.Zero, "they stay on it");
            if (shop.Shift.Path.Length < 2) continue;
            bool left = false;
            Run(job, 60, () => left |= Flat(job.Other.Position, till) > 0.5f);
            Assert.That((left, job.ClerkIsOnPhone), Is.EqualTo((true, false)), $"{shop.Id}: back to work");
        }
    }

    [Test]
    public void WhenThePowersCutTheyGoAndTurnItBackOn()
    {
        // Issue 42: all they did was get a light out. Every kind of shop, wherever its breaker box is.
        var seen = new HashSet<string>();
        for (int lot = 0; lot < 400; lot++)
        {
            if (Business.On(lot) is not { Shift: not null } shop || !seen.Add(shop.Id)) continue;
            foreach (bool decides in new[] { true, false })
            {
                var job = new BreakIn(StandIns.For(lot)) { StartHour = shop.Opens + 1, PoliceTake = decides ? 300 : null };
                job.StartShift();
                Run(job, 1);
                int breaker = job.House.Gears.FindIndex(g => g.Kind == GearKind.Breaker);
                var doors = Enumerable.Range(0, job.Doors.Count).Select(d => job.StateOf(EntityKind.Door, d)).ToArray();
                job.States[job.Id(EntityKind.Gear, breaker)].State = 1;
                Assert.That(job.Powered, Is.False);
                var last = job.Other.Position;
                float took = 0;
                bool Step()
                {
                    Assert.That((job.Other.Position - last).Length(), Is.LessThan(3.5f * Dt), $"{shop.Id} jumped");
                    last = job.Other.Position;
                    took += Dt;
                    return job.Powered;
                }
                Run(job, 60, Step);
                if (!decides)
                {
                    Assert.That(job.Powered, Is.False, "a burglar's game waits to hear it from the server");
                    continue;
                }
                Assert.That(job.Powered, $"{shop.Id} on lot {lot}: still dark");
                Assert.That(took, Is.InRange(2, 40), shop.Id);
                Assert.That((job.ClerkKnows, job.NeverRobbed), Is.EqualTo((false, true)), "and nobody's robbed anybody");
                var fixedAt = job.Other.Position;
                bool works = false;
                Run(job, 90, () => { Step(); return works = (job.Other.Position - fixedAt).Length() > 1 && job.Other.Position == shop.Shift.Path[0]; });
                Assert.That(works, $"{shop.Id}: back to the register");
                Run(job, 5, () => { Step(); return false; });
                Assert.That(Enumerable.Range(0, job.Doors.Count).Select(d => job.StateOf(EntityKind.Door, d)), Is.EqualTo(doors), $"{shop.Id}: and the doors are how they were");
            }
        }
        Assert.That(seen, Has.Count.GreaterThan(10));
    }

    [Test]
    public void TheySaySoWhenTheLightsGoOutAndComeBack()
    {
        int lot = Enumerable.Range(0, 400).First(l => Business.On(l) is { Shift: not null });
        BreakIn Dark()
        {
            var job = new BreakIn(StandIns.For(lot)) { StartHour = Business.On(lot)!.Opens + 1, PoliceTake = 300 };
            job.StartShift();
            Run(job, 1);
            Assert.That(job.ClerkSays, Is.Null, "nothing's happened");
            job.States[job.Id(EntityKind.Gear, job.House.Gears.FindIndex(g => g.Kind == GearKind.Breaker))].State = 1;
            return job;
        }

        var dark = Dark();
        var said = new List<string>();
        Run(dark, 60, () =>
        {
            if (dark.ClerkSays is { } line && line != said.LastOrDefault()) said.Add(line);
            return dark.Powered;
        });
        Run(dark, 1);
        Assert.That(said.Concat(new[] { dark.ClerkSays }).Distinct(), Is.EqualTo(new[] { "clerk_dark", "clerk_breaker", "clerk_lights_back" }).Or.EqualTo(new[] { "clerk_dark", "clerk_lights_back" }));

        var busy = Dark();
        busy.HearClerkPhone(true);
        Run(busy, 5);
        Assert.That(busy.ClerkSays, Is.Null, "they're on the phone");
    }

    [Test]
    public void TheyCanStillSeeYouAndDropItIfYouGiveThemAReason()
    {
        var shop = Business.Grocery;
        var job = Open(shop);
        Run(job, 18, () => job.ClerkPhone() == true);
        Assert.That(job.ClerkIsOnPhone);
        var infront = shop.Shift.Path[0] + HouseLayout.Facing(shop.Faces) * 2.2f;
        for (int i = 0; i < 20 && !job.ClerkKnows; i++) job.MoveRobber(infront, 0, 0, RobberFlags.Swinging, Dt);
        Assert.That(job.ClerkKnows);
        Assert.That((job.ClerkPhone(), job.ClerkIsOnPhone), Is.EqualTo(((bool?)null, false)), "they've got a call of their own to make");
    }

    [Test]
    public void TheBurglarsGameWalksThemOverToo()
    {
        var shop = Business.Grocery;
        var referee = new Referee(shop.Layout(), false, shop.Opens + 1, policeTake: 300);
        var game = Open(shop);
        var at = referee.Job.States[0].Position;
        string told = "";
        void Both(float seconds, bool ringing)
        {
            for (float t = 0; t < seconds; t += Dt)
            {
                if (ringing) referee.Job.ClerkPhone();
                string said = referee.Hear(FormattableString.Invariant($"move {Dt} {at.X} {at.Y} {at.Z} 0 0 0"), Dt);
                foreach (string line in said.Split('\n').Where(l => l.StartsWith("clerk "))) { told += line + ";"; game.HearClerkPhone(line == "clerk 1"); }
                game.MoveRobber(at, 0, 0, 0, Dt);
            }
        }
        Both(3, false);
        Both(15, true);
        Assert.That((told, game.ClerkIsOnPhone), Is.EqualTo(("clerk 1;", true)));
        Both(12, false);
        Assert.That(told, Is.EqualTo("clerk 1;clerk 0;"));
        Assert.That(Flat(game.Other.Position, referee.Job.Other.Position), Is.LessThan(0.3f), "they're in the same place in both");
    }

    [Test]
    public void YouCanKeepAClerkOnThePhoneWhileSomebodyRobsThePlace()
    {
        using var server = new TestServer(null, "--testHour", "12");
        server.Join("Runs it");
        var (caller, burglar) = (server.Join("Caller"), server.Join("Burglar"));
        caller.MoveIn(PhoneTests.House);
        PhoneTests.Home(caller);
        int shop = Enumerable.Range(0, 60).First(l => Business.On(l)?.IsOpenAt(12) == true);
        string State(out bool dropped)
        {
            var call = PhoneTests.Phone(caller).GetProperty("call");
            dropped = call.ValueKind != JsonValueKind.Null && PhoneTests.Said(PhoneTests.Phone(caller)).Contains("dropped");
            return call.ValueKind == JsonValueKind.Null ? "none" : call.GetProperty("state").GetString();
        }
        Assert.That(PhoneTests.Dial(caller, shop), Is.EqualTo("ringing"));
        for (var end = DateTime.UtcNow.AddSeconds(15); State(out _) != "talking" && DateTime.UtcNow < end;) System.Threading.Thread.Sleep(200);
        Assert.That(State(out _), Is.EqualTo("talking"));

        // Then somebody walks in on it, and they carry on talking.
        var job = burglar.Need("POST", $"/street/{shop}/rob");
        var body = new Body(burglar, "/robbery/" + job.GetProperty("id").GetString(), new Vector3(7, 0, -4.5f));
        for (int i = 0; i < 6; i++)
        {
            body.Stay(1);
            Assert.That((State(out bool dropped), dropped), Is.EqualTo(("talking", false)), $"after {i + 1} seconds");
        }
        Assert.That(body.Heard, Has.Some.EqualTo("clerk 1").And.None.EqualTo("clerk 0"));
        caller.Need("POST", "/phone/hangup");
        body.Stay(3);
        Assert.That(body.Heard, Has.Some.EqualTo("clerk 0"));
        burglar.Need("DELETE", body.Path);
    }
}
