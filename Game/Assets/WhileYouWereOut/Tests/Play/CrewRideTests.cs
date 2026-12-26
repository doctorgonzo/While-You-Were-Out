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
using V2 = System.Numerics.Vector2;
using V3 = System.Numerics.Vector3;

/// <summary>
/// A crewmate drives the van off a job at full speed, with everything arriving as late as it does from a real server, and then the street takes the
/// van over. Seen from the seat next to them, and from the lot. (VanOnJob)
/// </summary>
public sealed class CrewRideTests
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    sealed class Hands : IRobberControls { public RobberInput Read() => default; }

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
    static void Put(object on, string name, object value) => on.GetType().GetProperty(name).SetValue(on, value);

    static void Shoot(Camera eyes, string name)
    {
        string folder = Environment.GetEnvironmentVariable("WYWO_SHOTS");
        if (string.IsNullOrEmpty(folder)) return;
        var target = new RenderTexture(960, 540, 24);
        var picture = new Texture2D(960, 540, TextureFormat.RGB24, false);
        (eyes.targetTexture, RenderTexture.active) = (target, target);
        eyes.Render();
        picture.ReadPixels(new Rect(0, 0, 960, 540), 0, 0);
        (eyes.targetTexture, RenderTexture.active) = (null, null);
        System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, name + ".png"), picture.EncodeToPNG());
        Object.Destroy(picture);
        Object.Destroy(target);
    }

    // The same start, up to top speed, and out into the lane on the way.
    static float Far(float t) => t <= 0 ? 0 : t < 2 ? 2.5f * t * t : 10 + 10 * (t - 2);
    static V3 Path(V3 from, float t) => from + new V3(-Far(t), 0, -1.5f * Mathf.SmoothStep(0, 1, (t - 0.8f) / 1.4f));

    static JobVan VanAt(V3 from, float t)
    {
        var (at, was) = (Path(from, t), Path(from, t - 0.05f));
        float yaw = t <= 0.05f ? 270 : Mathf.Repeat(Mathf.Atan2(at.X - was.X, at.Z - was.Z) * Mathf.Rad2Deg, 360);
        return new JobVan(at, yaw, Mathf.Min(10, Mathf.Max(0, t) * 5));
    }

    [UnityTest, Timeout(120000)]
    public IEnumerator ACrewmateDrivesOffAtFullSpeed([Values("rider", "lot")] string who, [Values(false, true)] bool uneven, [Values(false, true)] bool jobFirst)
    {
        string name = $"{who}-{(uneven ? "uneven" : "even")}-{(jobFirst ? "job" : "street")}-first";
        AudioListener.volume = 0;
        _game = new GameObject("Prototype").AddComponent<Prototype>();
        _game.Controls = new Hands();
        yield return null;
        Call(_game, "ClearAway");
        _game.FixedHour = 12;
        Call(_game, "OpenStreet", new HouseLayout(), null);
        yield return null;
        var street = _game.Street;
        // A long straight bit of road in front of it.
        var lot = street.Lots.First(l =>
        {
            if (l.IsMine || l.House.Business != null || !l.House.TryGetFrontDoor(out _, out _)) return false;
            int n = street.NumberOf(l);
            for (float t = 0; t < 7; t += 0.25f)
            {
                var p = Path(l.House.Van, t);
                var at = Road.OutOfLot(n, p.X, p.Z);
                var (along, left) = Road.From(at.X, at.Y);
                if (V2.Distance(Road.At(along, left), at) > 0.05f || Mathf.Abs(left) > 5) return false;
            }
            return true;
        });
        int number = street.NumberOf(lot);
        Call(_game, "GoWalking", null, new StreetPlayer.Pose { At = lot.Doorstep, Yaw = 0 });
        yield return null;
        var people = Passersby.Open(street, null);
        typeof(Passersby).GetField("_wait", Hidden).SetValue(people, float.MaxValue);
        Put(_game, "Passersby", people);
        var hear = typeof(Passersby).GetMethod("Hear", Hidden, null, new[] { typeof(Passersby.Spot) }, null);
        typeof(Prototype).GetField("_outside", Hidden).SetValue(_game, lot.House);
        var ready = street.GetReady(lot, lot.House);
        for (float end = Time.realtimeSinceStartup + 30; !ready.IsCompleted && Time.realtimeSinceStartup < end;) yield return null;
        Assert.IsTrue(ready.IsCompleted && ready.Result && street.GoIn(lot, lot.House), "the house never went up");
        Call(_game, "BeginRobbery", lot, null, null, null);
        yield return null;
        var job = _game.BreakIn;
        var view = _game.View;
        var frame = view.Frame;
        var jobVan = (VanOnJob)typeof(Prototype).GetField("_jobVan", Hidden).GetValue(_game);
        const int leads = 1, back = 2, leaderKey = 5, backKey = 6;
        bool rides = who == "rider";
        Put(people, "Mates", new[] { new OnlineHouse.MateText { key = leaderKey, leads = true, name = "Leader", how = "", van = "" }, new OnlineHouse.MateText { key = backKey, name = "Bo", how = "", van = "" } });
        Put(people, "Seat", rides ? 1 : 0);
        foreach (int slot in new[] { leads, back })
        {
            job.Mates.Add(slot);
            job.Wearing[slot] = slot == leads ? "female_burglar" : "male_burglar";
        }

        var from = job.House.Van;
        float away = 0;
        while (!BreakIn.IsAway(VanAt(from, away))) away += 0.01f;
        var random = new System.Random(7);
        float Trip() => uneven ? 0.03f + 0.27f * (float)(random.NextDouble() * random.NextDouble()) : 0.05f; // there and back
        const float begins = 1.5f;
        float now = -begins; // since the van set off
        float Uploaded(float t, float every) => Mathf.Floor((t - 0.025f) / every) * every; // the last the server's had from the driver
        float jobAsks = now, jobBack = float.MaxValue, streetAsks = now + 0.03f, streetBack = float.MaxValue;
        (float at, bool over) jobSays = default;
        float streetSays = 0;
        bool over = false, streetHeard = false;
        var eyes = new GameObject("Watching").AddComponent<Camera>();
        eyes.enabled = false;

        void SayJob(float at, bool isOver)
        {
            var van = VanAt(from, at);
            job.HearVanAt(van);
            foreach (int slot in new[] { leads, back })
            {
                job.HearSeat(slot, isOver ? -1 : slot == leads ? 0 : 2);
                job.States[job.Id(EntityKind.Robber, slot)] = new EntityState { Position = van.At, State = isOver ? (int)RobberFlags.Absent : 0 };
            }
            if (rides && !isOver && job.Me.Seat != 1) job.HearSeat(0, 1);
            if (!isOver) return;
            over = true;
            if (rides) job.TryRideOff();
        }

        void SayStreet(float at)
        {
            people.News.Hear();
            if (at < away) return; // everybody's still on the job with us, so it says nothing about them
            // Until the driver's own game has heard that it's out, and said something out here, it's where the job had it.
            float drove = at < away + 0.15f ? Uploaded(away, 0.08f) + 0.08f : Uploaded(at, 0.1f);
            var van = VanAt(from, drove);
            var world = street.transform.InverseTransformPoint(frame.InWorld(van.At));
            float yaw = Mathf.Repeat(frame.WorldYaw(van.Yaw) - street.transform.eulerAngles.y, 360);
            foreach (int key in new[] { leaderKey, backKey })
            {
                bool drives = key == leaderKey;
                var spot = new Passersby.Spot { key = key, mate = true, how = drives ? Passersby.Driving : Passersby.Riding, seat = drives ? 0 : 2, driver = drives ? 0 : leaderKey, outfit = drives ? "female_burglar" : "male_burglar", van = "", time = 1000 + drove, vanYaw = yaw };
                (spot.vanX, spot.vanZ) = Road.From(world.x, world.z);
                (spot.x, spot.z) = (spot.vanX, spot.vanZ);
                if (!drives) spot.vanX += 60; // whoever's riding has theirs at home
                hear.Invoke(people, new object[] { spot });
            }
            foreach (var mate in people.Mates) mate.how = mate.leads ? Passersby.Driving : Passersby.Riding;
            streetHeard = true;
        }

        Vector3? vanWas = null, viewWas = null;
        float backward = 0, worst = 0, still = 0, stillest = 0, viewHop = 0, lostFor = 0, backLost = 0, handed = -1, putOut = -1, next = -0.5f;
        string notes = "";
        int frames = 0, shot = 0, twiceFrames = 0;
        float twice = 0;
        void Note(string what) { if (notes.Length < 1500) notes += $"\n  {now:0.000} s: {what}"; }
        for (; now < away + 2.5f; now += Time.deltaTime)
        {
            // Two conversations with the server at once, the job's and the street's, each waiting for its answer before asking again.
            if (!over && jobBack == float.MaxValue && now >= jobAsks)
            {
                float trip = Trip();
                jobBack = now + trip;
                jobSays = (Uploaded(now + trip / 2, 0.08f), now + trip / 2 > away);
                if (jobSays.over) jobSays.at = Uploaded(away, 0.08f) + 0.08f;
                if (jobSays.over && !jobFirst) jobBack += 0.25f;
            }
            if (now >= jobBack)
            {
                SayJob(jobSays.at, jobSays.over);
                (jobAsks, jobBack) = (now + 0.08f, float.MaxValue);
            }
            if (streetBack == float.MaxValue && now >= streetAsks)
            {
                float trip = Trip();
                (streetBack, streetSays) = (now + trip, now + trip / 2);
                if (jobFirst && streetSays > away && !streetHeard) streetBack = Mathf.Max(streetBack, away + 0.25f); // the other one gets there first
            }
            if (now >= streetBack)
            {
                SayStreet(streetSays);
                (streetAsks, streetBack) = (Mathf.Max(now, streetAsks + 0.1f), float.MaxValue);
            }
            yield return null;
            float dt = Time.deltaTime;
            bool outside = rides && _game.Walker;
            var van = outside ? people.CrewVan : jobVan.Drawn;
            if (van && !van.gameObject.activeInHierarchy) van = null;
            if (outside && handed < 0) Note($"the street has us, {(van ? "with" : "without")} the van");
            if (outside && handed < 0) handed = now;
            if (outside && putOut < 0 && !_game.Walker.Riding) Note("put out of the van, onto the road");
            if (outside && putOut < 0 && !_game.Walker.Riding) putOut = now;
            var sees = outside ? _game.Walker.Eyes : _game.Player.Eyes;
            frames++;
            if (now >= next && shot < 14)
            {
                next += now < away - 0.6f ? 0.8f : 0.2f;
                Shoot(sees, $"ride-{name}-{shot:00}");
                if (van)
                {
                    eyes.transform.position = van.position + van.TransformDirection(new Vector3(-5, 3, -6));
                    eyes.transform.LookAt(van.position + Vector3.up);
                    Shoot(eyes, $"ride-{name}-{shot:00}-out");
                }
                shot++;
            }
            if (now < 0.3f) continue;
            if (!van)
            {
                if (lostFor == 0) Note("there's no van to be seen");
                (lostFor, vanWas, viewWas) = (lostFor + dt, null, null);
                continue;
            }
            int vans = Object.FindObjectsByType<VanDoors>().Count(d => d.gameObject.activeInHierarchy && Vector3.Distance(d.transform.position, van.position) < 6);
            if (vans > 1) (twice, twiceFrames) = (twice + dt, twiceFrames + 1);
            if (vans > 1 && twiceFrames == 1) Note("there are two of the van");
            if (!van.GetComponentsInChildren<RobberBody>().Any(b => b.gameObject.activeInHierarchy && b.name == "Rider 2")) backLost += dt;
            if (vanWas is { } was)
            {
                var by = van.position - was;
                float ahead = Vector3.Dot(by, van.forward);
                if (ahead < backward) Note($"backward {-ahead * 100:0} cm");
                backward = Mathf.Min(backward, ahead);
                float over_ = by.magnitude - 16 * dt;
                if (over_ > worst + 0.02f) Note($"a jump of {by.magnitude * 100:0} cm in {dt * 1000:0} ms");
                worst = Mathf.Max(worst, over_);
                still = now > 1.5f && by.magnitude < 2 * dt ? still + dt : 0; // it's doing at least 7 by then
                if (still > stillest + 0.05f) Note($"standing still for {still * 1000:0} ms");
                stillest = Mathf.Max(stillest, still);
            }
            vanWas = van.position;
            if (rides)
            {
                var seen = sees.transform.position - van.position;
                if (viewWas is { } viewed && (seen - viewed).magnitude - 6 * dt is var hop && hop > viewHop + 0.02f)
                {
                    Note($"the view hopped {(seen - viewed).magnitude * 100:0} cm from the van in {dt * 1000:0} ms");
                    viewHop = hop;
                }
                viewWas = seen;
            }
        }
        string result = $"ride: {name}: {frames} frames, off the lot at {away:0.00} s, backward {-backward * 100:0} cm, worst jump {worst * 100:0} cm, still for {stillest * 1000:0} ms, " +
            $"no van for {lostFor * 1000:0} ms, nobody in the back for {backLost * 1000:0} ms, view hop {viewHop * 100:0} cm, two vans for {twiceFrames} frames, {(putOut >= 0 ? "PUT OUT" : "stayed in")}{notes}";
        Debug.Log(result);
        Assert.IsTrue(putOut < 0 && backward > -0.02f && worst < 0.1f && stillest < 0.1f && lostFor < 0.02f && viewHop < 0.1f && backLost < 0.05f && twiceFrames <= 1, result);
    }
}
