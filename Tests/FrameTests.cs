using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Photos hung up in frames, for anybody who comes in to see.</summary>
public sealed class FrameTests
{
    static byte[] Photo(byte fill) => [0xFF, 0xD8, 0xFF, 0xE0, fill, fill, fill, 0xFF, 0xD9];

    /// <summary>Puts a frame up in their house and says what it's called.</summary>
    static string PutUpAFrame(TestServer server, Player owner)
    {
        var house = DemoHouse.Create();
        Catalog.Find(Catalog.Frame).Place(house, new Vector3(2, 1.5f, 0.5f), 0);
        owner.MoveIn(HouseFile.Write(house));
        return Appliance.NameOf(house.Furniture[^1]);
    }

    [Test]
    public void TheSnekPosterHangsOnAWallAndIsStillThereAfterSaving()
    {
        var house = DemoHouse.Create();
        Catalog.Find(Catalog.Snek).Place(house, new Vector3(4, 1.5f, 3.1f), 0);
        var saved = HouseFile.Read(HouseFile.Write(house));
        Assert.That(saved.Furniture.Count(f => f.Id == Catalog.Snek), Is.EqualTo(1));
        Assert.That(Shop.PriceOf(Catalog.Snek), Is.EqualTo(20));
        Assert.That(HouseRules.Problems(saved), Is.Empty);
    }

    [Test]
    public void AHungPhotoIsThereForAnybodyAndStaysInTheHouseFile()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        var (owner, guest) = (server.Join("Owner"), server.Join("Guest"));
        string frame = PutUpAFrame(server, owner);
        string at = "/frame?frame=" + Uri.EscapeDataString(frame);

        Assert.That(owner.AskBytes("POST", at, Photo(1)).status, Is.EqualTo(400), "only while you're home");
        owner.IsAt("home");
        owner.Need("POST", "/home", new { home = true });
        Assert.That(owner.AskBytes("POST", at, [1, 2, 3, 4, 5, 6]).status, Is.EqualTo(400), "not a photo");
        Assert.That(owner.AskBytes("POST", at, new byte[PhotoFrame.Biggest + 10]).status, Is.Not.EqualTo(200), "too big");
        Assert.That(owner.AskBytes("POST", "/frame?frame=nowhere", Photo(1)).status, Is.EqualTo(400), "no frame there");

        var (status, reply) = owner.AskBytes("POST", at, Photo(7));
        Assert.That(status, Is.EqualTo(200));
        int photo = JsonDocument.Parse(reply).RootElement.GetProperty("photo").GetInt32();
        Assert.That(guest.AskBytes("GET", "/frame/" + photo).bytes, Is.EqualTo(Photo(7)), "anybody can see it");
        Assert.That(guest.AskBytes("GET", "/frame/" + (photo % (PhotoFrame.Highest - 1) + 1)).status, Is.EqualTo(404));

        var saved = HouseFile.Read((string)server.Sql("SELECT house FROM houses WHERE account = $0", owner.Id)[0][0]);
        Assert.That(saved.Furniture.Single(f => f.Id == Catalog.Frame).Left, Is.EqualTo(photo), "the frame remembers which photo");
    }

    [Test]
    public void OnlyTheNewestFewOfEachPlayersPhotosAreKept()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        var owner = server.Join("Owner");
        string at = "/frame?frame=" + Uri.EscapeDataString(PutUpAFrame(server, owner));
        owner.IsAt("home");
        owner.Need("POST", "/home", new { home = true });
        var photos = Enumerable.Range(0, PhotoFrame.KeptEach + 2)
            .Select(i => JsonDocument.Parse(owner.AskBytes("POST", at, Photo((byte)i)).bytes).RootElement.GetProperty("photo").GetInt32()).ToList();
        Assert.That(owner.AskBytes("GET", "/frame/" + photos[^1]).status, Is.EqualTo(200));
        Assert.That(photos.Count(p => owner.AskBytes("GET", "/frame/" + p).status == 200), Is.EqualTo(PhotoFrame.KeptEach));
    }

    [Test]
    public void FlagsAndPostersCanBeBoughtHungAndSaved()
    {
        var all = Catalog.All.Where(c => c.Group is Catalog.Flags or Catalog.Posters).ToList();
        Assert.That(all, Has.Count.EqualTo(17 * 3 + 13));
        Assert.That(all.All(c => Shop.PriceOf(c.Id) > 0 && !c.IsLoot), Is.True);
        Assert.That(all.Where(c => c.Id.StartsWith("flag_yard")).All(c => c.Outdoors && !c.OnWall), Is.True);
        var house = DemoHouse.Create();
        int before = house.Furniture.Count;
        foreach (var item in all) item.Place(house, new Vector3(4, item.OnWall ? item.HangsAt : -0.03f, 3.1f), 0);
        string text = HouseFile.Write(house);
        var back = HouseFile.Read(text);
        Assert.That(back.Furniture, Has.Count.EqualTo(before + all.Count));
        Assert.That(HouseFile.Write(back), Is.EqualTo(text));
    }
}
