using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Everybody on the street sees somebody's dog in the same place, whatever it's stopped for.</summary>
public sealed class DogsOutTests
{
    static JsonElement Say(Player p, string how, int lot, Vector2 inLot, int yard = 0, string dog = null)
    {
        var at = Road.OutOfLot(lot, inLot.X, inLot.Y);
        var (x, z) = Road.From(at.X, at.Y);
        return p.Need("POST", "/street/here", new { how, time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0, x, y = 0, z, yaw = 0, pitch = 0, flags = 0, vanX = 0, vanZ = 0, vanYaw = 0, yard, dog });
    }

    static JsonElement? DogOf(JsonElement here, int lot) => here.GetProperty("dogs").EnumerateArray().Where(d => d.GetProperty("lot").GetInt32() == lot).Select(d => (JsonElement?)d).SingleOrDefault();
    static string Text(Vector3 at) => FormattableString.Invariant($"11 0 0 0 {at.X} {at.Y} {at.Z} 90 0 {(int)DogMode.Sitting}");

    /// <summary>Indoors, where nobody could see it from outside.</summary>
    static IEnumerable<Tile> Dark(HouseLayout house) => house.Enclosed().Except(Outside.FloorSeen(house));

    static HouseLayout WithADog()
    {
        var house = DemoHouse.Create();
        Assert.That(Dogs.MoveIn(house) && BreakIn.RoundOf(house).Legs.Count > 0, "no room for a dog");
        house.Settle();
        TestContext.Out.WriteLine($"{house.Enclosed().Count} tiles indoors, {Dark(house).Count()} that can't be seen");
        return house;
    }

    [Test]
    public void TheStreetSeesYourDogWhereYouDo()
    {
        using var server = new TestServer();
        var (amy, ben) = (server.Join("Amy"), server.Join("Ben"));
        var plan = WithADog();
        ben.MoveIn(HouseFile.Write(plan));
        plan.TryGetFrontDoor(out var door, out var outward);
        var step = door.Center + outward * 1.2f;
        var yard = new Vector3(step.X, 0, step.Z);
        var dark = Dark(plan).First().Center;
        var road = new Vector2(8, -8);

        Assert.That(DogOf(Say(amy, "foot", ben.Lot, road), ben.Lot), Is.Null, "it's going about its day");
        ben.Need("POST", "/home", new { home = true });
        Say(ben, "home", ben.Lot, new Vector2(step.X, step.Z), 0, Text(yard));
        var dog = DogOf(Say(amy, "foot", ben.Lot, road), ben.Lot).Value;
        Assert.That(dog.GetProperty("hidden").GetBoolean(), Is.False);
        Assert.That(new Vector2(dog.GetProperty("x").GetSingle(), dog.GetProperty("z").GetSingle()), Is.EqualTo(new Vector2(yard.X, yard.Z)).Using<Vector2>((a, b) => Vector2.Distance(a, b) < 0.02f));
        Assert.That(dog.GetProperty("state").GetInt32(), Is.EqualTo((int)DogMode.Sitting));

        // Inside, where nobody could see it, nobody's told where.
        Say(ben, "home", ben.Lot, new Vector2(step.X, step.Z), 0, Text(dark));
        dog = DogOf(Say(amy, "foot", ben.Lot, road), ben.Lot).Value;
        Assert.That((dog.GetProperty("hidden").GetBoolean(), dog.GetProperty("x").GetSingle(), dog.GetProperty("z").GetSingle()), Is.EqualTo((true, 0f, 0f)));

        // She can't say it's somewhere else while he's got it, and he isn't told about his own.
        Say(amy, "foot", ben.Lot, road, ben.Lot + 1, Text(yard + Vector3.UnitX));
        Assert.That(DogOf(Say(ben, "home", ben.Lot, new Vector2(step.X, step.Z), 0, Text(yard)), ben.Lot), Is.Null);

        // Out he goes, and it's still his until it's back to its day.
        ben.Need("POST", "/home", new { home = false });
        Say(ben, "foot", ben.Lot, new Vector2(step.X, step.Z), ben.Lot + 1, Text(yard));
        Assert.That(DogOf(Say(amy, "foot", ben.Lot, road), ben.Lot), Is.Not.Null);
        Thread.Sleep(1600);
        Assert.That(DogOf(Say(amy, "foot", ben.Lot, road), ben.Lot), Is.Null, "nobody's said anything about it since");
    }

    [Test]
    public void OnlySomebodyByTheYardCanSay()
    {
        using var server = new TestServer();
        var (amy, ben) = (server.Join("Amy"), server.Join("Ben"));
        ben.MoveIn(HouseFile.Write(WithADog()));
        var (near, yard) = (new Vector2(8, -8), new Vector3(8, 0, -2));
        void Never(string why, Vector2 from, int lot, string dog)
        {
            Say(amy, "foot", ben.Lot, from, lot + 1, dog);
            Assert.That(DogOf(Say(ben, "foot", ben.Lot, near), ben.Lot), Is.Null, why);
        }
        Never("from down the road", new Vector2(90, -8), ben.Lot, Text(yard));
        Never("off the property", near, ben.Lot, Text(new Vector3(8, 0, -40)));
        Never("up in the air", near, ben.Lot, Text(new Vector3(8, 60, -2)));
        Never("nonsense", near, ben.Lot, "11 0 0 0 NaN 0 0 0 0 2");
        Never("no such lot", near, 100000, Text(yard));
        Never("no such lot", near, -7, Text(yard));
        Say(amy, "foot", ben.Lot, near, ben.Lot + 1, Text(yard));
        Assert.That(DogOf(Say(ben, "foot", ben.Lot, near), ben.Lot), Is.Not.Null, "she's petting it");
    }
}
