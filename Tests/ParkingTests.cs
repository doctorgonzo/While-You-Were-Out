using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Vans never end up inside each other.</summary>
public sealed class ParkingTests
{
    static readonly DateTime Began = DateTime.UtcNow;

    static (Vector2 at, float yaw) On(float along, float left, float yaw) => (Road.At(along, left), yaw);

    /// <summary>Parks this many, one after another, all wanting the same spot, and checks none of them touch.</summary>
    static List<(Vector2 at, float yaw)> Fill(float along, float left, float yaw, int count)
    {
        var parked = new List<(Vector2 at, float yaw)>();
        for (int i = 0; i < count; i++)
        {
            var free = Parking.Near(along, left, yaw, parked);
            var van = On(free.along, free.left, free.yaw);
            foreach (var other in parked) Assert.That(Parking.Overlap(van.at, van.yaw, other.at, other.yaw), Is.False, $"van {i} at {van.at} is in the one at {other.at}");
            parked.Add(van);
        }
        return parked;
    }

    [Test]
    public void VansThatCrossOverlapAndOnesSideBySideDont()
    {
        Assert.That(Parking.Overlap(Vector2.Zero, 0, new(0, 3.9f), 0));
        Assert.That(Parking.Overlap(Vector2.Zero, 0, new(0, 4.1f), 0), Is.False);
        Assert.That(Parking.Overlap(Vector2.Zero, 0, new(1.9f, 0), 180), Is.False);
        Assert.That(Parking.Overlap(Vector2.Zero, 0, new(1, 1), 90), "a cross, with no corner of either one in the other");
        Assert.That(Parking.Overlap(Vector2.Zero, 45, new(2.5f, 2.5f), 45), "nose to tail on a slant");
        Assert.That(Parking.Overlap(Vector2.Zero, 45, new(1.6f, -1.6f), 45), Is.False, "side by side on a slant");
    }

    [Test]
    public void NobodyMovesIfTheSpotsFree() => Assert.That(Parking.Near(30, 3, 91, [On(60, 3, 90)]), Is.EqualTo((30f, 3f, 91f)));

    [Test]
    public void ParkedCarsAreOutOfEverybodysWay()
    {
        var cars = ParkedCars.On(32).ToList();
        Assert.That(cars, Has.Count.GreaterThan(9));
        Assert.That(cars.Take(6).Select(c => c.Model).Distinct().Count(), Is.EqualTo(6));
        foreach (int spot in Enumerable.Range(0, 64).Where(ParkedCars.IsAt)) Assert.That(Crews.BoxAt(spot), Is.Null, $"the box at gap {spot}");
        foreach (var car in cars)
        {
            var (at, yaw) = (Road.At(car.Along, car.Left), Road.Turned(car.Along, car.Yaw));
            bool IsIn(Vector2 other, float turned, float gap = 0) => ParkedCars.IsInTheWay(other, turned, gap);
            Assert.That(IsIn(at, yaw), $"{car.Model} is where it is");
            foreach (int end in new[] { -1, 1 }) Assert.That(Road.YawAt(car.Along + end * car.HalfLong), Is.EqualTo(Road.YawAt(car.Along)).Within(0.01f), $"{car.Model} at {car.Along}: not on a bend");
            // A patrol car going by, on its own side and down the other one.
            for (float by = -8; by < 8; by += 0.5f)
                Assert.That(IsIn(Road.At(car.Along + by, Math.Sign(car.Left)), yaw), Is.False, $"{car.Model}: a car going by");
            for (int lot = 0; lot < 64; lot++)
            {
                var (van, vanYaw) = Parking.Outside(lot);
                Assert.That(IsIn(van, vanYaw, 0.5f), Is.False, $"{car.Model} and the van outside {lot}");
                var police = Suspicion.Across(lot); // which is where a car that's been sent stops, too
                foreach (float end in new[] { -0.4f, 0.4f })
                {
                    float turn = police.Heading * MathF.PI / 180;
                    Assert.That(IsIn(new Vector2(police.X, police.Z) + end * new Vector2(MathF.Sin(turn), MathF.Cos(turn)), police.Heading), Is.False, $"{car.Model} and the police across from {lot}");
                }
            }
            // Somebody who left their van there before there was a car.
            var moved = Parking.Near(car.Along, car.Left, yaw, []);
            Assert.That(IsIn(Road.At(moved.along, moved.left), moved.yaw), Is.False);
            Assert.That(Math.Abs(moved.along - car.Along), Is.LessThan(20));
        }
    }

    [Test]
    public void AWholeStreetCanWantTheSameSpotOutsideAnyHouse([Values(0, 1, 7, 12, 23, 40)] int lot)
    {
        var (at, yaw) = Parking.Outside(lot);
        var (along, left) = Road.From(at.X, at.Y);
        var parked = Fill(along, left, yaw, 12);
        Assert.That(parked[0].at, Is.EqualTo(at).Using<Vector2>((a, b) => Vector2.Distance(a, b) < 0.01f ? 0 : 1));
        Assert.That(Vector2.Distance(parked[1].at, at), Is.LessThan(25), "the second one's still outside, or next door");
        foreach (var van in parked) Assert.That(Math.Abs(Road.From(van.at.X, van.at.Y).left), Is.LessThan(Road.Half));
    }

    [Test]
    public void AVanOnlyCountsForTheHouseItsOutside()
    {
        for (int lot = 0; lot < 40; lot++)
        {
            var (at, _) = Parking.Outside(lot);
            Assert.That(Parking.IsOutside(lot, at), $"right outside {lot}");
            for (int other = 0; other < 40; other++)
                if (other != lot) Assert.That(Parking.IsOutside(other, at), Is.False, $"outside {lot}, robbing {other}");
        }
        // Measured from the edge of the yard: anywhere along the front will do, and a bit past either end.
        Assert.That(Parking.IsOutside(5, Road.OutOfLot(5, 18, -5.5f)));
        Assert.That(Parking.IsOutside(5, Road.OutOfLot(5, 19 + 4.9f, 0)));
        Assert.That(Parking.IsOutside(5, Road.OutOfLot(5, 19 + 5.1f, 0)), Is.False);
        Assert.That(Parking.IsOutside(5, Road.OutOfLot(5, 4, -11.5f)), Is.False, "across the road");
    }

    [Test]
    public void TheStorageLotFillsUpBeforeAnybodysSentToTheRoad()
    {
        var parked = Fill(-14, 10, 180, 9);
        Assert.That(parked.All(v => StorageLot.Contains(v.at.X, v.at.Y) && v.at.Y > Road.Half));
        Fill(-14, 10, 180, 30); // and nobody's ever stuck without a spot
    }

    [TestCase(0f)]
    [TestCase(90f)]
    [TestCase(270f)]
    [TestCase(37f)]
    public void TheOnlyWayIntoAVanIsTheBack(float yaw)
    {
        var van = new Vector2(12, -7);
        float turn = yaw * MathF.PI / 180;
        // Across is how far to the right of the middle of the van, and along is how far in front of it.
        bool Reaches(float across, float along, float facing = 0) => Parking.AtTheBack(van, yaw,
            van + new Vector2(MathF.Cos(turn), -MathF.Sin(turn)) * across + new Vector2(MathF.Sin(turn), MathF.Cos(turn)) * along, yaw + facing);

        foreach (float across in new[] { -0.8f, 0, 0.8f }) Assert.That(Reaches(across, -2.5f), $"{across} across");
        foreach (float side in new[] { -1.3f, 1.3f })
            for (float along = -2; along <= 2.5f; along += 0.25f)
                for (int facing = 0; facing < 360; facing += 15) Assert.That(Reaches(side, along, facing), Is.False, $"through the side, {along} along, facing {facing}");
        for (int facing = 0; facing < 360; facing += 15) Assert.That(Reaches(0, 2.5f, facing), Is.False, "through the front");
        Assert.That(Reaches(0, -2.5f, 180), Is.False, "with their back to it");
        Assert.That(Reaches(0, -4), Is.False, "too far back");
    }

    [Test]
    public void EverybodySeesTheBackOfAVanLeftOpen()
    {
        using var server = new TestServer();
        var (amy, ben) = (server.Join("Amy"), server.Join("Ben"));
        var house = StandIns.Starters.First(h => h.name == "Rental").house;
        house.Proved = true;
        amy.MoveIn(HouseFile.Write(house)); // or she has nowhere to be indoors
        bool Seen(string how, bool doors)
        {
            amy.Need("POST", "/street/here", new { how, time = (DateTime.UtcNow - Began).TotalSeconds, x = 30, y = 0, z = 5, yaw = 0, pitch = 0, flags = 0, vanX = 30, vanZ = 3, vanYaw = 270, doors });
            return Here(ben, "foot", 45, 3, 270).GetProperty("others").EnumerateArray().Single().GetProperty("doors").GetBoolean();
        }
        Assert.That(Seen("foot", false), Is.False);
        Assert.That(Seen("foot", true));
        amy.Need("POST", "/home", new { home = true });
        Assert.That(Seen("home", true), "gone indoors with something, and left it open");
        Assert.That(Seen("van", true), Is.False, "nobody drives with it open");
        Here(amy, "foot", 30, 3, 270);
        Assert.That(Here(ben, "foot", 45, 3, 270).GetProperty("others").EnumerateArray().Single().GetProperty("doors").GetBoolean(), Is.False, "a game from before this");
    }

    static JsonElement Here(Player p, string how, float along, float left, float yaw, int moves = 0) =>
        p.Need("POST", "/street/here", new { how, time = (DateTime.UtcNow - Began).TotalSeconds, x = along, y = 0, z = left + 2, yaw = 0, pitch = 0, flags = 0, vanX = along, vanZ = left, vanYaw = yaw, moves });

    static (Vector2 at, float yaw) VanSeen(JsonElement here) => VansSeen(here).Single();
    static IEnumerable<(Vector2 at, float yaw)> VansSeen(JsonElement here) =>
        here.GetProperty("others").EnumerateArray().Select(o => On(o.GetProperty("vanX").GetSingle(), o.GetProperty("vanZ").GetSingle(), o.GetProperty("vanYaw").GetSingle()));

    [Test]
    public void TheServerMovesWhoeverParksInSomebodyElsesVan()
    {
        using var server = new TestServer();
        var (amy, ben) = (server.Join("Amy"), server.Join("Ben"));
        Here(amy, "foot", 30, 3, 270);
        var moved = Here(ben, "foot", 31, 3, 270).GetProperty("put");
        Assert.That(moved.ValueKind, Is.EqualTo(JsonValueKind.Object), "that one's taken");
        var bens = VanSeen(Here(amy, "foot", 30, 3, 270));
        Assert.That(Parking.Overlap(Road.At(30, 3), 270, bens.at, bens.yaw), Is.False);
        Assert.That(Here(amy, "foot", 30, 3, 270).GetProperty("put").ValueKind, Is.EqualTo(JsonValueKind.Null), "whoever was there first stays");

        // His game catches up, and it stays put after that.
        float F(string name) => moved.GetProperty(name).GetSingle();
        Assert.That(Here(ben, "foot", F("x"), F("z"), F("yaw"), moved.GetProperty("moves").GetInt32()).GetProperty("put").ValueKind, Is.EqualTo(JsonValueKind.Null));

        // Driving through is his own game's business. Stopping there isn't.
        int moves = moved.GetProperty("moves").GetInt32();
        Assert.That(Here(ben, "van", 30, 3, 270, moves).GetProperty("put").ValueKind, Is.EqualTo(JsonValueKind.Null));
        Assert.That(Here(ben, "foot", 30, 3, 270, moves).GetProperty("put").ValueKind, Is.EqualTo(JsonValueKind.Object));
    }

    [Test]
    public void ARobbersVanGoesOutsideTheHouseAndTheOwnersMakesRoom()
    {
        using var server = new TestServer();
        var (owner, robber, second) = (server.Join("Owner"), server.Join("Robber"), server.Join("Second"));
        const int lot = 5; // nobody's, but the owner's left theirs outside it
        var (at, yaw) = Parking.Outside(lot);
        var (along, left) = Road.From(at.X, at.Y);
        Here(owner, "foot", along, left, yaw);
        foreach (var each in new[] { robber, second })
        {
            Here(each, "van", along + 20, -2, 90);
            var (status, text) = each.Ask("POST", $"/street/{lot}/rob");
            Assert.That((int)status, Is.EqualTo(200), text);
            Here(each, "in", 0, 0, 0);
        }
        var put = Here(owner, "foot", along, left, yaw).GetProperty("put");
        Assert.That(put.ValueKind, Is.EqualTo(JsonValueKind.Object), "the owner's made room");
        var watcher = server.Join("Watcher");
        var vans = VansSeen(Here(watcher, "foot", along + 60, 3, 90)).ToList();
        Assert.That(vans, Has.Count.EqualTo(3));
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < i; j++) Assert.That(Parking.Overlap(vans[i].at, vans[i].yaw, vans[j].at, vans[j].yaw), Is.False, $"{vans[i]} and {vans[j]}");
        Assert.That(vans.Any(v => Vector2.Distance(v.at, at) < 0.1f), "the first robber's is right outside");
    }
}
