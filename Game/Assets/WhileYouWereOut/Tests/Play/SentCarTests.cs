using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WhileYouWereOut.Play;
using WhileYouWereOut.Rules;
using Object = UnityEngine.Object;
using V2 = System.Numerics.Vector2;

/// <summary>Arrested with no police car near enough, and after a chase. The car's never there all of a sudden. (docs/plan-seamless.md)</summary>
public sealed class SentCarTests
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    const int Id = 1000001;

    sealed class Hands : IRobberControls
    {
        public RobberInput Read() => new RobberInput { Use = true }; // whatever they press
    }

    Prototype _game;

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (_game)
        {
            if (_game.View) Object.Destroy(_game.View.gameObject);
            if (_game.Player) Object.Destroy(_game.Player.gameObject);
            if (_game.Walker) Object.Destroy(_game.Walker.gameObject);
            if (_game.Street) Object.Destroy(_game.Street.gameObject);
            Object.Destroy(_game.gameObject);
        }
        yield return null;
    }

    static object Call(object on, string name, params object[] with) => on.GetType().GetMethod(name, Hidden).Invoke(on, with);

    /// <summary>A picture from beside whoever's standing there, if WYWO_SHOTS says where to put it.</summary>
    static void Shoot(string name, Vector3 at, Vector3 from)
    {
        string folder = Environment.GetEnvironmentVariable("WYWO_SHOTS");
        if (string.IsNullOrEmpty(folder)) return;
        var camera = new GameObject("Beside").AddComponent<Camera>();
        camera.transform.position = at + from;
        camera.transform.LookAt(at + Vector3.up);
        var target = new RenderTexture(1280, 720, 24);
        var picture = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        (camera.targetTexture, RenderTexture.active) = (target, target);
        camera.Render();
        picture.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
        (camera.targetTexture, RenderTexture.active) = (null, null);
        System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, name + ".png"), picture.EncodeToPNG());
        Object.Destroy(picture);
        Object.Destroy(target);
        Object.Destroy(camera.gameObject);
    }

    IEnumerator Outside(V2 at)
    {
        AudioListener.volume = 0; // somebody might be working next to it
        _game = new GameObject("Prototype").AddComponent<Prototype>();
        _game.Controls = new Hands();
        yield return null;
        Call(_game, "ClearAway");
        _game.FixedHour = 12;
        Call(_game, "OpenStreet", new HouseLayout(), null);
        yield return null;
        var van = Road.At(Road.From(at.X, at.Y).along - 12, -3);
        typeof(Prototype).GetField("_parked", Hidden).SetValue(_game, new StreetPlayer.Pose { At = new Vector3(van.X, 0, van.Y), Yaw = 90 });
        Call(_game, "GoWalking", null, new StreetPlayer.Pose { At = new Vector3(at.X, 0.05f, at.Y), Yaw = 0 });
        yield return null;
        yield return null;
    }

    /// <summary>They stand there in cuffs, it drives up, and only then are they in it.</summary>
    [UnityTest, Timeout(150000)]
    public IEnumerator TheyWaitInCuffsTillItsThere()
    {
        var at = Road.At(200, 4.6f);
        Assert.IsTrue(JailRide.Needed(at));
        yield return Outside(at);
        var (street, walker) = (_game.Street, _game.Walker);
        // There's no server, so this is what it would have said.
        var people = Passersby.Open(street, null);
        people.enabled = false;
        void Say(string what, object is_) => typeof(Passersby).GetProperty(what).GetSetMethod(true).Invoke(people, new[] { is_ });
        var ride = new JailRide(at, null, true);
        Assert.Greater(ride.Arrives, 3);
        float began = Time.time;
        float So() => Time.time - began;
        void Car() => street.Life.HearPursuit(new[] { new OnlineHouse.CarText { id = Id, lot = -1, after = 1, siren = true, comes = true, fromX = at.X, fromZ = at.Y, parkedAt = -1, so = So() } });
        Car();
        Say("Sent", new OnlineHouse.InCarText { id = Id, comes = ride.Arrives, x = at.X, z = at.Y });
        Say("Cell", new OnlineHouse.CellText { on = true, cell = 0, spot = 0, seconds = 60, fine = 100, tries = 3 });
        yield return null;
        yield return null;
        var car = street.Life.JailCar(Id);
        Assert.IsTrue(car, "there's no car");
        Vector3 stood = walker.Feet, was = car.position;
        Assert.Greater(Vector3.Distance(was, stood), 40, "it was there all of a sudden");
        float next = 0, hop = 0;
        int shots = 0;
        while (So() < ride.Arrives)
        {
            if (Time.time > next)
            {
                Car();
                next = Time.time + 0.15f;
            }
            yield return null;
            if (So() >= ride.Arrives) break;
            Assert.IsTrue(walker.InCuffs && !walker.InCopCar && !walker.LockedUp, $"they aren't waiting, {So():0.0} of {ride.Arrives:0.0} seconds in");
            Assert.Less(Vector3.Distance(walker.Feet, stood), 0.3f, "they walked off");
            Assert.AreEqual(0, walker.Shade, "it's dark");
            hop = Mathf.Max(hop, Vector3.Distance(car.position, was) - JailRide.Speed * 1.6f * Time.deltaTime);
            was = car.position;
            if (So() < ride.Arrives * (shots + 1) / 4) continue;
            Shoot($"sent-car-{++shots}", stood, new Vector3(-5, 3, 6));
        }
        Assert.Less(hop, 0.6f, "the car jumped");
        Say("Sent", null);
        Say("InCopCar", Id);
        for (int i = 0; i < 3; i++) yield return null;
        Assert.IsTrue(walker.InCopCar && walker.LockedUp, "they aren't in the car");
        Assert.Less(Vector3.Distance(car.position, stood), 12, "it's stopped somewhere else");
        Shoot("sent-car-in", car.position, new Vector3(-4, 2, 4));
        while (So() < ride.Arrives + JailRide.Loads + 2)
        {
            Car();
            yield return null;
        }
        Assert.Greater(Vector3.Distance(car.position, stood), 2, "it never left");
    }

    /// <summary>The police car from the chase is the one that takes them: the same car, right where it was, with its driver getting back in.</summary>
    [UnityTest, Timeout(120000)]
    public IEnumerator TheCarFromTheChaseTakesThem()
    {
        const int chased = 5;
        var by = Road.At(200, -4.6f);
        yield return Outside(by);
        var (street, walker) = (_game.Street, _game.Walker);
        var people = Passersby.Open(street, null);
        people.enabled = false;
        void Say(string what, object is_) => typeof(Passersby).GetProperty(what).GetSetMethod(true).Invoke(people, new[] { is_ });
        var stops = Road.At(194, -1.9f);
        var cop = Road.At(198, -4);
        float yaw = Road.Turned(200, 90);
        OnlineHouse.CarText Chasing() => new OnlineHouse.CarText { id = chased, lot = 3, after = 1, siren = true, x = stops.X, z = stops.Y, yaw = yaw, isOut = true, copX = cop.X, copZ = cop.Y, parkedAt = -1 };
        Transform Car() => street.Life.JailCar(Id);
        for (float end = Time.time + 1; Time.time < end;)
        {
            street.Life.HearPursuit(new[] { Chasing() });
            yield return null;
        }
        int Officers()
        {
            // Not somebody on patrol.
            var near = Car() ? Car().position : street.transform.TransformPoint(new Vector3(stops.X, 0, stops.Y));
            int all = 0;
            foreach (var body in street.GetComponentsInChildren<RobberBody>()) if (body.Skin.Contains("police_officer") && Vector3.Distance(body.transform.position, near) < 9) all++;
            return all;
        }
        int before = Officers();
        Assert.Greater(before, 0, "nobody's out of the car");
        float began = Time.time;
        var ride = new JailRide(stops, yaw);
        // Both of them in the one look, which is how it's heard for a moment.
        OnlineHouse.CarText Taking() => new OnlineHouse.CarText { id = Id, was = chased, lot = -1, after = 1, siren = true, isParked = true, parkedAt = -1, facing = yaw, fromX = stops.X, fromZ = stops.Y, so = Time.time - began };
        street.Life.HearPursuit(new[] { Chasing(), Taking() });
        Assert.IsTrue(Car(), "it isn't the same car");
        Assert.IsFalse(street.Life.JailCar(chased), "there are two of them");
        Assert.Less(Vector3.Distance(street.transform.InverseTransformPoint(Car().position), new Vector3(stops.X, 0, stops.Y)), 0.3f, "it jumped");
        Say("Cell", new OnlineHouse.CellText { on = true, cell = 0, spot = 0, seconds = 60, fine = 100, tries = 3 });
        Say("InCopCar", Id);
        yield return null;
        Assert.AreEqual(before, Officers(), "the cop who was out has gone");
        Shoot("chase-car-0", Car().position, new Vector3(-6, 4, 5));
        bool shot = false;
        while (Time.time - began < ride.Takes && Time.time - began < 12)
        {
            street.Life.HearPursuit(new[] { Taking() });
            yield return null;
            Assert.IsTrue(walker.InCopCar, "they're out of it");
            if (shot || Time.time - began < 1.2f) continue;
            Shoot("chase-car-1", Car().position, new Vector3(-6, 4, 5));
            shot = true;
        }
        Assert.AreEqual(before, Officers(), "nobody's driving");
        Assert.Greater(Vector3.Distance(street.transform.InverseTransformPoint(Car().position), new Vector3(stops.X, 0, stops.Y)), 15, "it never left");
    }
}
