using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WhileYouWereOut.Play;
using WhileYouWereOut.Rules;
using Object = UnityEngine.Object;

/// <summary>The police at somebody else's house, told it's all right by whoever lives there. (docs/plan-seamless.md)</summary>
public sealed class WalkBackTests
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    sealed class Hands : IRobberControls
    {
        public RobberInput Read() => default;
    }

    Prototype _game;
    Camera _above;

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (_above) Object.Destroy(_above.gameObject);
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

    /// <summary>A picture from over the street, if WYWO_SHOTS says where to put it.</summary>
    void Shoot(string name)
    {
        string folder = Environment.GetEnvironmentVariable("WYWO_SHOTS");
        if (string.IsNullOrEmpty(folder)) return;
        var target = new RenderTexture(1280, 720, 24);
        var picture = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        (_above.targetTexture, RenderTexture.active) = (target, target);
        _above.Render();
        picture.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
        (_above.targetTexture, RenderTexture.active) = (null, null);
        System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, name + ".png"), picture.EncodeToPNG());
        Object.Destroy(picture);
        Object.Destroy(target);
    }

    /// <summary>What the server sends about it. (Robberies.PoliceOut)</summary>
    static OnlineHouse.PoliceText[] Heard(BreakIn job, int lot)
    {
        var who = Enumerable.Range(0, BreakIn.MostCops).Where(i => i != BreakIn.Beat && job.IsCopOut(i)).ToArray();
        if (who.Length == 0) return new OnlineHouse.PoliceText[0];
        var cops = who.Select(i => job.Cops[i]).Select(c => new OnlineHouse.CopText { x = c.Position.X, y = c.Position.Y, z = c.Position.Z, yaw = c.Yaw, state = c.State }).ToArray();
        return new[] { new OnlineHouse.PoliceText { lot = lot, sirens = -1, cops = cops, who = who, taken = job.CarsTaken } };
    }

    /// <summary>Two or four of them, walking back to the car, or both cars. Nobody hops, and nobody's gone till they're at a car. Then the cars drive off.</summary>
    [UnityTest, Timeout(200000)]
    public IEnumerator ThePoliceWalkBackToTheirCar([Values(2, 4)] int officers)
    {
        AudioListener.volume = 0; // somebody might be working next to it
        _game = new GameObject("Prototype").AddComponent<Prototype>();
        _game.Controls = new Hands();
        yield return null;
        Call(_game, "ClearAway");
        _game.FixedHour = 12;
        Call(_game, "OpenStreet", new HouseLayout(), null);
        yield return null;
        var street = _game.Street;
        var lot = street.Lots.First(l => !l.IsMine && l.House.TryGetFrontDoor(out _, out _));
        int number = street.NumberOf(lot);
        var (vanAt, vanYaw) = Parking.Outside(number);
        typeof(Prototype).GetField("_parked", Hidden).SetValue(_game, new StreetPlayer.Pose { At = new Vector3(vanAt.X, 0, vanAt.Y), Yaw = vanYaw });
        var van = lot.House.Van.ToUnity();
        // Out of the way of it, over by the van.
        Call(_game, "GoWalking", null, new StreetPlayer.Pose { At = lot.ToStreet(van + new Vector3(-7, 0.05f, 2)), Yaw = lot.Yaw + 60 });
        for (float end = Time.realtimeSinceStartup + 20; !lot.View && Time.realtimeSinceStartup < end;) yield return null;
        Assert.IsTrue(lot.View, "the house never went up");

        var job = new BreakIn(lot.House) { StartHour = 2, PoliceTake = 5, StartedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) };
        job.PutOnBeat(number, new Patrols(Road.PerSquare));
        job.HearAlarm(0, 3);
        job.MoveRobber(job.House.Start, 0, 0, 0, 0.05f);
        job.Leave(0);
        for (int i = 0; i < 600 && !job.IsCopOut(0); i++) job.Idle(0.1f);
        if (officers > 2) job.HearCop(officers - 1, BreakIn.CopMind.Search, job.Cops[0], default);
        for (int i = 0; i < 600 && Enumerable.Range(0, officers).Any(c => !job.IsCopOut(c)); i++) job.Idle(0.1f);
        job.Idle(2);
        Assert.AreEqual(officers, Enumerable.Range(0, officers).Count(job.IsCopOut), "they aren't all out");

        _above = new GameObject("Above").AddComponent<Camera>();
        _above.enabled = false;
        _above.transform.position = street.transform.TransformPoint(lot.ToStreet(van + new Vector3(3, 9, -11)));
        _above.transform.LookAt(street.transform.TransformPoint(lot.ToStreet(van + new Vector3(5, 0, 3))));

        var police = SharedPolice.For(street);
        police.Hear(Heard(job, number));
        for (float t = 0; t < (officers > 2 ? BreakIn.SecondCarBehind + 1 : 0.5f); t += Time.deltaTime) // the other car's still pulling up
        {
            police.Hear(Heard(job, number));
            yield return null;
        }
        Shoot($"walk-back-{officers}-0-before");
        Assert.IsTrue(job.SendCopsOff(), "there's nobody to send back");

        List<Transform> Cars() => street.GetComponentsInChildren<Transform>().Where(t => t.name is "Police car (shared)" or "Police car (leaving)" or "Second police car" && t.gameObject.activeInHierarchy).ToList();
        List<RobberBody> Bodies() => street.GetComponentsInChildren<RobberBody>().Where(b => b.name.StartsWith("Officer ")).ToList();
        Assert.AreEqual(officers, Bodies().Count, "they aren't all drawn");
        var was = Bodies().ToDictionary(b => b, b => b.transform.position);
        var names = was.Keys.ToDictionary(b => b, b => b.name); // they can be gone altogether once they're in
        float hop = 0, tells = 0, left = 90, next = 1.5f, went = 0;
        int shots = 1;
        string worst = "";
        for (; left > 0 && was.Count > 0; left -= Time.deltaTime)
        {
            if ((tells -= Time.deltaTime) <= 0)
            {
                job.Idle(0.2f);
                job.SendCopsOff();
                police.Hear(Heard(job, number));
                tells += 0.2f;
            }
            yield return null;
            var now = Bodies();
            var cars = Cars();
            Assert.IsNotEmpty(cars, "the car left without them");
            foreach (var (body, at) in was.ToList())
            {
                if (now.Contains(body))
                {
                    float over = Vector3.Distance(at, body.transform.position) - 7 * Time.deltaTime;
                    if (over > hop) (hop, worst) = (over, $"{body.name}, {went:0.0} s in, from {at} to {body.transform.position}");
                    was[body] = body.transform.position;
                    continue;
                }
                Assert.Less(cars.Min(c => Vector3.ProjectOnPlane(c.position - at, Vector3.up).magnitude), 3.5f, $"{names[body]} was gone before they got to a car");
                Shoot($"walk-back-{officers}-in-{names[body]}");
                was.Remove(body);
            }
            went += Time.deltaTime;
            if (shots < 8 && went > next)
            {
                Shoot($"walk-back-{officers}-{shots++}");
                next += 2;
            }
        }
        Assert.Greater(left, 0, "they never got back to it");
        Assert.Less(hop, 0.6f, "one of them hopped: " + worst);

        // And off they go, without a jump, and not gone while they're right here.
        var driving = Cars().ToDictionary(c => c, c => c.position);
        var parked = driving.ToDictionary(c => c.Key, c => c.Value);
        Assert.AreEqual(officers > 2 ? 2 : 1, driving.Count, "that's not how many cars came");
        hop = 0;
        float least = float.MaxValue;
        for (float t = 0; t < 20; t += Time.deltaTime)
        {
            police.Hear(new OnlineHouse.PoliceText[0]);
            yield return null;
            foreach (var car in driving.Keys.ToList())
            {
                if (!car || !car.gameObject.activeInHierarchy)
                {
                    Assert.Greater(Vector3.Distance(driving[car], parked[car]), 60, "a car was gone from the curb");
                    continue;
                }
                hop = Mathf.Max(hop, Vector3.Distance(driving[car], car.position) - 14 * Time.deltaTime);
                driving[car] = car.position;
            }
        }
        foreach (var car in driving.Keys) least = Mathf.Min(least, Vector3.Distance(driving[car], parked[car]));
        Shoot($"walk-back-{officers}-gone");
        Assert.Less(hop, 1, "a car hopped");
        Assert.Greater(least, 20, "a car stayed behind");
    }
}
