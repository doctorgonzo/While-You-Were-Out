using System.Numerics;
using System.Text;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Photos hung up in frames, for anybody who comes in to see.</summary>
public sealed class FrameTests
{
    /// <summary>Out on the street, this far along and to the left, facing this way.</summary>
    static void Stand(Player who, float x, float z, float yaw = 0, float vanX = 300, bool drone = false) => who.Need("POST", "/street/here", new
    {
        how = "foot", time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0, x, y = 0, z, yaw, pitch = 0, flags = 0, vanX, vanZ = 2, vanYaw = 0, drone, droneX = x, droneY = 5, droneZ = z, droneYaw = 0,
    });

    /// <summary>A photo of the neighborhood, as their game keeps it.</summary>
    static byte[] Shoot(Player who, float x, float z, float yaw = 0)
    {
        for (int i = 0; ; i++)
        {
            var (status, bytes) = who.AskBytes("POST", "/shot", JsonSerializer.SerializeToUtf8Bytes(new { x, y = 1.6f, z, yaw, pitch = 0, flash = false }), "application/json");
            if (status == 200) return bytes;
            Assert.That(i, Is.LessThan(20), Encoding.UTF8.GetString(bytes));
            Thread.Sleep(100); // it's winding on
        }
    }

    static JsonElement Inside(byte[] shot) => JsonDocument.Parse(Encoding.UTF8.GetString(shot).Split('\n', 2)[1]).RootElement;

    static void GoHome(Player who)
    {
        who.IsAt("home");
        who.Need("POST", "/home", new { home = true });
    }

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
        string at = "/frame?frame=" + Uri.EscapeDataString(PutUpAFrame(server, owner));
        Stand(owner, 0, 0);
        var shot = Shoot(owner, 0, 0);

        Assert.That(owner.AskBytes("POST", at, shot).status, Is.EqualTo(400), "only while you're home");
        GoHome(owner);
        Assert.That(owner.AskBytes("POST", "/frame?frame=nowhere", shot).status, Is.EqualTo(400), "no frame there");

        var (status, reply) = owner.AskBytes("POST", at, shot);
        Assert.That(status, Is.EqualTo(200));
        int photo = JsonDocument.Parse(reply).RootElement.GetProperty("photo").GetInt32();
        string seen = Encoding.UTF8.GetString(guest.AskBytes("GET", "/frame/" + photo).bytes);
        Assert.That(seen, Is.EqualTo(Encoding.UTF8.GetString(shot).Split('\n', 2)[1]), "anybody can see it");
        Assert.That(guest.AskBytes("GET", "/frame/" + (photo % (PhotoFrame.Highest - 1) + 1)).status, Is.EqualTo(404));

        var saved = HouseFile.Read((string)server.Sql("SELECT house FROM houses WHERE account = $0", owner.Id)[0][0]);
        Assert.That(saved.Furniture.Single(f => f.Id == Catalog.Frame).Left, Is.EqualTo(photo), "the frame remembers which photo");
    }

    [Test]
    public void NothingButAShotWeSignedGoesInAFrame()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        var (owner, other) = (server.Join("Owner"), server.Join("Other"));
        string at = "/frame?frame=" + Uri.EscapeDataString(PutUpAFrame(server, owner));
        Stand(owner, 0, 0);
        Stand(other, 0, 0);
        var (mine, theirs) = (Shoot(owner, 0, 0), Shoot(other, 0, 0));
        GoHome(owner);
        void Refused(byte[] what, string why) => Assert.That(owner.AskBytes("POST", at, what).status, Is.EqualTo(400), why);
        Refused([0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 0xFF, 0xD9], "a picture");
        Refused([], "nothing");
        Refused(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(mine) + " "), "one that's been changed");
        Refused(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(mine).Split('\n', 2)[1]), "one with no signature");
        Refused(Encoding.UTF8.GetBytes("\u00e9\n{}"), "a signature that's nonsense");
        Refused(theirs, "somebody else's");
        Assert.That(owner.AskBytes("POST", at, mine).status, Is.EqualTo(200));

        // A picture from before isn't shown to anybody.
        string photos = Path.Combine(server.Folder, "data", "frames");
        File.WriteAllBytes(Path.Combine(photos, $"77-{owner.Id}.jpg"), [0xFF, 0xD8]);
        Assert.That(other.AskBytes("GET", "/frame/77").status, Is.EqualTo(404));

        server.Stop();
        server.Start();
        GoHome(owner);
        Assert.That(owner.AskBytes("POST", at, mine).status, Is.EqualTo(200), "it's still good after a restart");
    }

    [Test]
    public void AShotHasTheHousesInFrontOfItAsTheStreetSeesThem()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        var (owner, guest) = (server.Join("Owner"), server.Join("Guest"));
        PutUpAFrame(server, owner);
        var (corner, turned) = Road.Lot(owner.Lot);
        var curb = Vector2.Transform(new Vector2(HouseLayout.LotSize / 2f, -8), Matrix3x2.CreateRotation(-turned * MathF.PI / 180)) + corner; // out front, looking in
        var (along, left) = Road.From(curb.X, curb.Y);
        Stand(guest, along, left);
        var shot = Inside(Shoot(guest, along, left, turned));
        var houses = shot.GetProperty("houses").EnumerateArray().ToDictionary(h => h.GetProperty("lot").GetInt32(), h => h.GetProperty("house").GetString()!);
        Assert.That(houses.Keys.First(), Is.EqualTo(owner.Lot));
        Assert.That(houses, Has.Count.InRange(1, 4));
        var live = HouseFile.Read((string)server.Sql("SELECT live FROM houses WHERE account = $0", owner.Id)[0][0]);
        var seen = HouseFile.Read(houses[owner.Lot]);
        Assert.That(seen.Furniture.All(f => f.Id != Catalog.Frame || f.Left == null), Is.True, "no photos of photos");
        Assert.That(HouseFile.Write(seen), Is.EqualTo(HouseFile.Write(Outside.Of(live))), "no more than anybody can see from the street");
        Assert.That(guest.AskBytes("POST", "/shot", JsonSerializer.SerializeToUtf8Bytes(new { x = along + 60, y = 1.6f, z = left, yaw = 0, pitch = 0 }), "application/json").status, Is.EqualTo(400), "from where they aren't");
    }

    [Test]
    public void WhoeverWasThereIsInItWithoutTheirName()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        var (owner, friend, far) = (server.Join("Owner"), server.Join("Zebediah"), server.Join("Far"));
        Stand(owner, 0, 0);
        Stand(friend, 5, 1, yaw: 90);
        Stand(far, 200, 0);
        friend.Need("POST", "/street/say", new { what = "emote_wave" });
        var shot = Shoot(owner, 0, 0);
        var bodies = Inside(shot).GetProperty("people").EnumerateArray().Where(p => p.GetProperty("body").GetBoolean()).ToList();
        Assert.That(bodies, Has.Count.EqualTo(1), "not whoever's holding the camera, or anybody far off");
        Assert.That((bodies[0].GetProperty("x").GetSingle(), bodies[0].GetProperty("emote").GetString()), Is.EqualTo((5f, "emote_wave")));
        Assert.That(Encoding.UTF8.GetString(shot), Does.Not.Contain("Zebediah"));

        Stand(owner, 0, 0, drone: false);
        friend.IsAt("in");
        Assert.That(Inside(Shoot(owner, 0, 0)).GetProperty("people").EnumerateArray().Any(p => p.GetProperty("body").GetBoolean()), Is.False, "somebody who's gone in");
    }

    [Test]
    public void OnlyTheNewestFewOfEachPlayersPhotosAreKept()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        var owner = server.Join("Owner");
        string at = "/frame?frame=" + Uri.EscapeDataString(PutUpAFrame(server, owner));
        Stand(owner, 0, 0);
        var shot = Shoot(owner, 0, 0);
        GoHome(owner);
        var photos = Enumerable.Range(0, PhotoFrame.KeptEach + 2)
            .Select(_ => JsonDocument.Parse(owner.AskBytes("POST", at, shot).bytes).RootElement.GetProperty("photo").GetInt32()).ToList();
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
