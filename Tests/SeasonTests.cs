using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Christmas on the houses we keep.</summary>
public sealed class SeasonTests
{
    [Test]
    public void ItsUpForDecemberAndNewYearsDay()
    {
        foreach (var day in new[] { "2026-12-01", "2026-12-25", "2027-01-01T23:59" }) Assert.That(Season.IsChristmas(DateTime.Parse(day)), day);
        foreach (var day in new[] { "2026-11-30T23:59", "2027-01-02", "2027-07-04" }) Assert.That(Season.IsChristmas(DateTime.Parse(day)), Is.False, day);
    }

    [Test]
    public void MostPeopleDoSomethingAndTheresPlentyOfBothKinds()
    {
        var all = Enumerable.Range(0, 1000).Select(l => Season.Of(l, 2026)).ToList();
        Assert.That(all.Count(s => s.Any), Is.InRange(740, 860));
        foreach (var piece in Season.Nice.Concat(Season.Naughty)) Assert.That(all.Count(s => s.Lawn?.Model == piece.Model), Is.GreaterThan(25), piece.Model);
        Assert.That(Season.Of(7, 2026), Is.EqualTo(Season.Of(7, 2026)), "it's the same for everybody who walks by");
        Assert.That(Enumerable.Range(0, 50).Count(l => Season.Of(l, 2026).Equals(Season.Of(l, 2027))), Is.LessThan(30));
    }

    [Test]
    public void NothingOnALawnIsInsideAnythingElse()
    {
        var yard = new[] { (1.2f, -0.9f, 0.6f), (2.4f, -1.1f, 0.6f) }.Concat(FrontYard.Trees(new HouseLayout()).Select(t => (t.at.X, t.at.Y, 0.5f))).ToArray();
        foreach (var piece in Season.Nice.Concat(Season.Naughty))
            for (float door = 1.5f; door < 15; door++)
            {
                var taken = yard.Append((door, -1.55f, 0.75f)).ToList();
                var spot = Season.RoomFor(piece, taken);
                Assert.That(spot, Is.Not.Null, $"{piece.Model} with the door at {door}");
                foreach (var (x, _, room) in taken) Assert.That(Math.Abs(spot!.Value.x - x), Is.GreaterThan(piece.Half + room), $"{piece.Model} with the door at {door}");
            }
        var behind = Season.RoomFor(Season.Nice[1], Enumerable.Range(0, 17).Select(x => ((float)x, -2f, 0.45f)).ToList());
        Assert.That(behind!.Value.z, Is.GreaterThan(-1.2f), "in the yard, and not in the fence");
        Assert.That(Season.RoomFor(Season.Nice[0], Enumerable.Range(0, 17).Select(x => ((float)x, 0f, 3f)).ToList()), Is.Null, "a yard that's full stays as it is");
    }

    [Test]
    public void ItSnowsInWinterWhenItWouldHaveRained()
    {
        var december = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        bool snowed = false, rained = false;
        for (int minute = 0; minute < 60 * 24 * 7; minute += 2)
        {
            var winter = december.AddMinutes(minute);
            Assert.That(Weather.RainAt(winter) + Weather.WetAt(winter), Is.Zero, "never rain in the snow");
            Assert.That(Weather.SnowAt(winter), Is.EqualTo(Weather.FallAt(winter)));
            snowed |= Weather.SnowAt(winter) > 0.5f;
            var summer = winter.AddMonths(-6);
            Assert.That(Weather.SnowAt(summer), Is.Zero);
            rained |= Weather.RainAt(summer) > 0.5f;
        }
        Assert.That(snowed && rained, Is.True, "within a week");
        Assert.That(Season.IsSnowy(new DateTime(2027, 1, 31)) && !Season.IsSnowy(new DateTime(2027, 2, 1)), Is.True);
        var built = Enumerable.Range(0, 60).Select(l => Season.BuiltOn(l, 2026)?.Model).ToList();
        Assert.That(built.Distinct().Count(), Is.EqualTo(Season.Built.Length + 1), "some of everything, and some with nothing");
    }

    [Test]
    public void ChristmasCanBeBoughtSavedAndStolen()
    {
        var all = Catalog.All.Where(c => c.Group == Catalog.Christmas).ToList();
        Assert.That(all.All(c => Shop.PriceOf(c.Id) > 0), Is.True);
        var house = DemoHouse.Create();
        int before = house.Furniture.Count + house.Loot.Count(l => !l.InVault);
        foreach (var item in all) item.Place(house, new System.Numerics.Vector3(2, item.Outdoors ? -0.03f : 0, item.Outdoors ? -2 : 6), 0);
        house.RoofLights = true;
        string text = HouseFile.Write(house);
        var back = HouseFile.Read(text);
        Assert.That(back.Furniture.Count + back.Loot.Count(l => !l.InVault), Is.EqualTo(before + all.Count));
        Assert.That(HouseFile.Write(back), Is.EqualTo(text));
        Assert.That(back.RoofLights && HouseFile.Read(HouseFile.Write(Outside.Of(back))).RoofLights, Is.True, "everybody can see them");
        house.RoofLights = false;
        Assert.That(HouseFile.WithoutLook(HouseFile.Write(house)), Is.EqualTo(HouseFile.WithoutLook(text)), "putting them up doesn't mean proving the house again");
        Assert.That(HouseFile.Read(HouseFile.Write(house)).RoofLights, Is.False);
        Assert.That(back.Loot.Count(l => l.Name == "Present"), Is.EqualTo(5));
        Assert.That(back.Appliances.Count(a => a.Id.StartsWith("tree_") && Appliance.StateOf(a) == Appliance.On), Is.EqualTo(2), "lit when they go up");
    }
}
