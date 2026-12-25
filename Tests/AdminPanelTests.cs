using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>What whoever runs the server can do from the panel in the game, to try things out.</summary>
public sealed class AdminPanelTests
{
    static readonly float Along = Road.PlotStart(4) + 11;
    const int Lot = 8;

    static JsonElement Try(Player p, string what, string kind = null, float n = 0, bool on = false) => p.Need("POST", "/operator/test", new { what, kind, n, on });
    static string Said(JsonElement reply) => reply.GetProperty("said").GetString();

    static JsonElement Stand(Player p, string how = "foot", float left = -4.75f, float over = 0) =>
        p.Need("POST", "/street/here", new { how, time = Environment.TickCount64 / 1000.0, x = Along + over, y = 0, z = left, yaw = 90, pitch = 0, flags = 0, vanX = Along, vanZ = -3, vanYaw = 90, moves = 0 });

    static Body Rob(Player p, out JsonElement job, bool nextDoor = false)
    {
        Stand(p, over: nextDoor ? Road.PlotStart(5) - Road.PlotStart(4) : 0);
        job = p.Need("POST", $"/street/{(nextDoor ? Lot + 2 : Lot)}/rob");
        return new Body(p, "/robbery/" + job.GetProperty("id").GetString(), new Vector3(7, 0, -4.5f));
    }

    [Test]
    public void TheClockGoesWhicheverWaysShorter()
    {
        for (int minute = 0; minute < 60; minute += 7)
        {
            var now = new DateTime(2026, 1, 1, 5, minute, 11, DateTimeKind.Utc);
            for (float hour = 0; hour < 24; hour += 1.7f)
            {
                var shift = TownClock.ShiftTo(now, hour);
                Assert.That(Math.Abs(shift.TotalSeconds), Is.LessThanOrEqualTo(TownClock.DaySeconds / 2));
                Assert.That(Math.Abs((TownClock.HourAt(now + shift) - hour + 36) % 24 - 12), Is.LessThan(0.01f));
            }
        }
    }

    [Test]
    public void SomebodyWalkingKeepsNearWhereTheyWerePut()
    {
        var spot = Road.At(Along, -4);
        var extra = new Extra { X = spot.X, Z = spot.Y, Walks = true };
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var was = extra.At(now).at;
        float farthest = 0;
        for (float t = 0.1f; t < 60; t += 0.1f)
        {
            var (at, yaw, speed) = extra.At(now.AddSeconds(t));
            Assert.That(Vector2.Distance(at, was) / 0.1f, Is.LessThan(speed + 0.3f), "nobody jumps");
            var way = new Vector2(MathF.Sin(yaw * MathF.PI / 180), MathF.Cos(yaw * MathF.PI / 180));
            if (Vector2.Distance(at, was) > 0.13f) Assert.That(Vector2.Dot(Vector2.Normalize(at - was), way), Is.GreaterThan(0.95f), "and they face the way they're going");
            farthest = Math.Max(farthest, Vector2.Distance(at, spot));
            was = at;
        }
        Assert.That(farthest, Is.InRange(7, 10));
    }

    [Test]
    public void ADogCanMoveInToMostHouses()
    {
        int had = 0, all = 0;
        for (int lot = 0; lot < 40; lot++)
        {
            var house = StandIns.For(lot);
            if (house == null || house.Business != null || house.DogHome != null) continue;
            all++;
            if (!Dogs.MoveIn(house)) continue;
            had++;
            var again = HouseFile.Read(HouseFile.Write(house));
            Assert.That(again.DogHome?.Position, Is.EqualTo(house.DogHome.Position));
            Assert.That(again.Dog.Coat, Is.EqualTo(house.Dog.Coat));
        }
        Assert.That(all, Is.GreaterThan(0));
        Assert.That(had, Is.GreaterThanOrEqualTo(all * 0.8f), $"{had} of {all}");
    }

    [Test]
    public void OnlyWhoeverRunsItCanTryThings()
    {
        using var server = new TestServer();
        var (boss, friend) = (server.Join("Runs it"), server.Join("Friend"));
        foreach (string what in new[] { "look", "hour", "cop", "tool", "money", "clear" })
            Assert.That(friend.Ask("POST", "/operator/test", new { what, kind = "brick", n = 3 }).status, Is.EqualTo(404), what);
        Assert.That(Stand(friend).GetProperty("shift").GetInt64(), Is.Zero);
        Try(boss, "look");

        // The clock moves for everybody, and goes back.
        Assert.That(Said(Try(boss, "hour", n: 21.5f)), Does.Contain("9:30 PM"));
        long shift = Stand(friend).GetProperty("shift").GetInt64();
        Assert.That(shift, Is.Not.Zero);
        long time = friend.Need("GET", "/street").GetProperty("time").GetInt64();
        Assert.That(time - shift, Is.EqualTo(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()).Within(5000));
        Assert.That(TownClock.HourAt(DateTimeOffset.FromUnixTimeMilliseconds(time).UtcDateTime), Is.EqualTo(21.5f).Within(0.1f));
        Try(boss, "real");
        Assert.That(Stand(friend).GetProperty("shift").GetInt64(), Is.Zero);
    }

    [Test]
    public void ToolsGoStraightOnTheBelt()
    {
        using var server = new TestServer();
        var boss = server.Join("Runs it");
        Assert.That(Try(boss, "tool", Toolbelt.Torch, 1).GetProperty("belt").GetString(), Is.EqualTo("welding_torch 1"));
        Assert.That(Said(Try(boss, "tool", Toolbelt.Plank, 1)), Does.Contain("no room"));
        Try(boss, "tool", Toolbelt.Brick, 1);
        Assert.That(boss.Need("GET", "/money").GetProperty("belt").GetString(), Does.Contain("brick 1").And.Contain("welding_torch 1"));
        Try(boss, "tool", Toolbelt.Torch, -1);
        var money = boss.Need("GET", "/money");
        Assert.That(money.GetProperty("belt").GetString(), Is.EqualTo("brick 1"));
        Assert.That(money.GetProperty("bench").GetString(), Does.Contain("welding_torch 1"), "it isn't thrown away");

        // And in the middle of a job.
        Rob(boss, out _);
        var now = Try(boss, "tool", Toolbelt.Saw, 1);
        Assert.That(now.GetProperty("job").GetBoolean(), Is.True);
        Assert.That(now.GetProperty("belt").GetString(), Does.Contain("saw 1").And.Contain("brick 1"));
    }

    [Test]
    public void CopsCanBeBroughtOnTheStreet()
    {
        using var server = new TestServer();
        var (boss, friend) = (server.Join("Runs it"), server.Join("Friend"));
        Stand(boss);
        Try(boss, "cop", "dog");
        Try(boss, Extra.Person, "male_dad", on: true);
        Try(boss, Extra.Dog, "dog_terrier_white");
        var here = Stand(friend);
        var extras = here.GetProperty("extras").EnumerateArray().ToList();
        Assert.That(extras.Select(e => e.GetProperty("what").GetString()), Is.EqualTo(new[] { "cop", "person", "dog" }), "everybody sees them");
        Assert.That(extras[0].GetProperty("dog").GetBoolean(), Is.True);
        var at = new Vector2(extras[0].GetProperty("x").GetSingle(), extras[0].GetProperty("z").GetSingle());
        Assert.That(Vector2.Distance(at, Road.At(Along, -4.75f)), Is.InRange(3, 8));
        for (int i = 0; i < 10; i++)
        {
            here = Stand(boss);
            Thread.Sleep(60);
        }
        Assert.That(here.GetProperty("cops").EnumerateArray().Any(c => c.GetProperty("chasing").GetBoolean()), Is.False, "a friendly one leaves you alone");

        string before = boss.Need("GET", "/money").GetProperty("bank").ToString();
        Assert.That(Said(Try(boss, "cop", "foot", on: true)), Is.EqualTo("One's after you"));
        bool chased = false;
        for (int i = 0; i < 150 && here.GetProperty("fined").GetInt32() == 0; i++)
        {
            here = Stand(boss);
            chased |= here.GetProperty("heat").GetInt32() == 3;
            Thread.Sleep(60);
        }
        Assert.That((chased, here.GetProperty("fined").GetInt32()), Is.EqualTo((true, 1)));
        Assert.That(boss.Need("GET", "/money").GetProperty("bank").ToString(), Is.EqualTo(before), "it was only a test");

        Try(boss, "clear");
        here = Stand(friend);
        Assert.That((here.GetProperty("extras").GetArrayLength(), here.GetProperty("cops").GetArrayLength()), Is.EqualTo((0, 0)));
    }

    /// <summary>Pet its dog for too long and it follows you, and clearing the street lets you off. (Issue 78)</summary>
    [Test]
    public void ACopWhoseDogIsPettedTooMuchFollowsUntilTheStreetIsCleared()
    {
        using var server = new TestServer();
        var boss = server.Join("Runs it");
        Try(boss, "hour", n: 13);
        Stand(boss);
        Try(boss, "cop", "dog");
        var cop = Stand(boss).GetProperty("extras")[0];
        var (along, left) = Road.From(cop.GetProperty("x").GetSingle(), cop.GetProperty("z").GetSingle());
        JsonElement By(RobberFlags flags, float off = 1) =>
            boss.Need("POST", "/street/here", new { how = "foot", time = Environment.TickCount64 / 1000.0, x = along + off, y = 0, z = left, yaw = 90, pitch = 0, flags = (int)flags, vanX = Along, vanZ = -3, vanYaw = 90, moves = 0 });
        int Heat(JsonElement here) => here.GetProperty("heat").GetInt32();
        var began = DateTime.UtcNow;
        double watched = 0, followed = 0;
        while (followed == 0 && (DateTime.UtcNow - began).TotalSeconds < 25)
        {
            int heat = Heat(By(RobberFlags.Petting));
            double so = (DateTime.UtcNow - began).TotalSeconds;
            if (heat == 1 && watched == 0) watched = so;
            if (heat == 2) followed = so;
            Thread.Sleep(60);
        }
        Assert.That(watched, Is.InRange(0.01, 2), "they look around at once");
        Assert.That(followed, Is.InRange(5, 20), "and it takes a few pats before they come along");
        Try(boss, "clear");
        int last = 9;
        for (int i = 0; i < 10; i++)
        {
            last = Heat(By(RobberFlags.None, 60)); // and off somewhere else, the way it was in the game
            Thread.Sleep(60);
        }
        Assert.That(last, Is.Zero);
    }

    /// <summary>They're in there after the burglar, so there's nobody out front to mind.</summary>
    [Test]
    public void ACopWhoWentInAfterABurglarIsNotStillOnTheStreet([Values] bool wentIn)
    {
        using var server = new TestServer();
        var (boss, friend) = (server.Join("Runs it"), server.Join("Friend"));
        Try(boss, "hour", n: 13);
        Rob(boss, out _);
        Assert.That(Said(Try(boss, "cop", "dog", on: wentIn)), Is.EqualTo(wentIn ? "One's after you" : "There's one out front"));
        var cop = Stand(friend).GetProperty("extras")[0];
        var (along, left) = Road.From(cop.GetProperty("x").GetSingle(), cop.GetProperty("z").GetSingle());
        int most = 0;
        for (int i = 0; i < 40; i++)
        {
            var here = friend.Need("POST", "/street/here", new { how = "foot", time = Environment.TickCount64 / 1000.0, x = along + 1, y = 0, z = left, yaw = 90, pitch = 0, flags = (int)RobberFlags.Petting, vanX = Along, vanZ = -3, vanYaw = 90, moves = 0 });
            most = Math.Max(most, here.GetProperty("heat").GetInt32());
            Thread.Sleep(60);
        }
        Assert.That(most, wentIn ? Is.Zero : Is.GreaterThan(0));
    }

    [Test]
    public void AHostileCopChasesAVan()
    {
        using var server = new TestServer();
        var boss = server.Join("Runs it");
        Stand(boss, "van", -1);
        Assert.That(Said(Try(boss, "cop", "car", on: true)), Is.EqualTo("They're after your van"));
        JsonElement here = default;
        for (int i = 0; i < 10; i++)
        {
            here = Stand(boss, "van", -1);
            Thread.Sleep(60);
        }
        Assert.That((here.GetProperty("cars").GetArrayLength(), here.GetProperty("heat").GetInt32()), Is.EqualTo((1, 3)));
        Try(boss, "clear");
        Assert.That(Stand(boss, "van", -1).GetProperty("heat").GetInt32(), Is.Zero);
    }

    [Test]
    public void AJobCanHaveSomebodyHomeADogAndThePolice()
    {
        using var server = new TestServer();
        var boss = server.Join("Runs it");
        Assert.That(Said(Try(boss, "911")), Does.Contain("won't come"));
        Assert.That(Said(Try(boss, "home")), Does.Contain("not on a job"));
        bool hadDog = StandIns.For(Lot).DogHome != null;
        var body = Rob(boss, out var job);
        Assert.That(HouseFile.Read(job.GetProperty("house").GetString()).DogHome != null, Is.EqualTo(hadDog));
        body.Stay(0.3f);
        Assert.That(Said(Try(boss, "home")), Is.EqualTo("Somebody's home"));
        Assert.That(Said(Try(boss, "home")), Does.Contain("Nobody can"));
        Assert.That(Said(Try(boss, "911")), Does.Match(@"in \d+ seconds"));
        Assert.That(Said(Try(boss, "cop", "foot", on: true)), Is.EqualTo("One's after you"));
        body.Stay(0.5f);
        Assert.That(body.Heard, Has.Some.StartsWith("beat 21000000"));
        boss.Ask("DELETE", body.Path);

        Assert.That(Try(boss, "nexthome", on: true).GetProperty("home").GetBoolean(), Is.True);
        var next = Try(boss, "nextdog", on: true);
        Assert.That((next.GetProperty("home").GetBoolean(), next.GetProperty("dog").GetBoolean()), Is.EqualTo((true, true)));
        Try(boss, "clear");
        Rob(boss, out job, nextDoor: true);
        Assert.That(HouseFile.Read(job.GetProperty("house").GetString()).DogHome, Is.Not.Null);
        Assert.That(Said(Try(boss, "home")), Does.Contain("Nobody can"), "they're in already");
    }
}
