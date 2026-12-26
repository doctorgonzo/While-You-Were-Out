using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WhileYouWereOut.Play;
using WhileYouWereOut.Rules;

public sealed class PlayTests
{
    readonly List<GameObject> _made = new List<GameObject>();
    Prototype _game;
    Autopilot _pilot;

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (_game)
        {
            if (_game.Tapes) Object.Destroy(_game.Tapes.gameObject);
            if (_game.View) Object.Destroy(_game.View.gameObject);
            if (_game.Player) Object.Destroy(_game.Player.gameObject);
            if (_game.Surveillance) Object.Destroy(_game.Surveillance.gameObject);
            if (_game.Walker) Object.Destroy(_game.Walker.gameObject);
            if (_game.Street) Object.Destroy(_game.Street.gameObject);
            Object.Destroy(_game.gameObject);
        }
        foreach (var made in _made) Object.Destroy(made);
        _made.Clear();
        yield return null;
    }

    /// <summary>Runs at a gap and jumps from every point near its edge. Returns how many jumps made it.</summary>
    static int Clears(int tiles, float frame, out int tried)
    {
        int cleared = 0;
        tried = 0;
        for (float takeOff = -0.6f; takeOff <= 0.3f; takeOff += 0.05f)
        {
            tried++;
            var motor = RobberMotor.Create(new Vector3(500, 0.02f, -2.5f));
            bool jumped = false;
            for (float t = 0; t < 3; t += frame)
            {
                var at = motor.transform.position;
                bool jump = !jumped && at.z >= takeOff && motor.Grounded;
                jumped |= jump;
                motor.Step(new MoveInput { Direction = Vector2.up, Sprint = true, Jump = jump }, 0, frame);
                if (motor.transform.position.z > tiles + 1 || motor.transform.position.y < -1.5f) break;
            }
            if (motor.transform.position.z > tiles + 1 && motor.transform.position.y > -0.1f) cleared++;
            Object.DestroyImmediate(motor.gameObject);
        }
        return cleared;
    }

    void Gap(int tiles)
    {
        _made.Add(Look.Box("Near", null, new Vector3(500, -1.5f, -2.5f), new Vector3(3, 3, 5), Color.gray));
        _made.Add(Look.Box("Far", null, new Vector3(500, -1.5f, tiles + 2.5f), new Vector3(3, 3, 5), Color.gray));
        Physics.SyncTransforms();
    }

    [UnityTest]
    public IEnumerator ARunningJumpClearsOneTile([Values(30, 60, 144)] int fps)
    {
        Gap(1);
        yield return null;
        int cleared = Clears(1, 1f / fps, out int tried);
        Debug.Log($"One tile at {fps} fps: {cleared} of {tried} take-off points");
        Assert.Greater(cleared, 5, "a decent run-up should make it");
    }

    [UnityTest]
    public IEnumerator ARunningJumpNeverClearsTwoTiles([Values(30, 60, 144)] int fps)
    {
        Gap(2);
        yield return null;
        Assert.AreEqual(0, Clears(2, 1f / fps, out _));
    }

    IEnumerator Play(string route)
    {
        _game = new GameObject("Prototype").AddComponent<Prototype>();
        _pilot = new Autopilot(_game, route);
        _game.Controls = _pilot;
        float limit = Time.realtimeSinceStartup + 150;
        while (!_pilot.Done && Time.realtimeSinceStartup < limit) yield return null;
        Assert.IsNull(_pilot.Problem, _pilot.Problem);
        Assert.IsTrue(_pilot.Done, "ran out of time");
    }

    [UnityTest, Timeout(200000)]
    public IEnumerator AWholeRobberyWorks()
    {
        yield return Play("full");
        Assert.AreEqual(Outcome.Escaped, _game.BreakIn.Outcome);
        CollectionAssert.AreEquivalent(new[] { "TV", "Vault cash" }, _game.BreakIn.Stolen.Select(l => l.Name));

        var tapes = _game.Tapes.Tapes;
        foreach (var tape in tapes) Assert.IsTrue(tape.Frames.Any(f => f.SawRobber), tape.Name + " never saw the burglar");
        Assert.IsTrue(tapes[0].Frames.All(f => f.Signal), "the front door camera can't be lost");
        Assert.IsFalse(tapes[1].Frames.Last().Signal);
        Assert.IsFalse(tapes[2].Frames.Last().Signal);

        // The front door camera looks at the street, so it must never learn what happens indoors.
        foreach (var frame in tapes[0].Frames)
            foreach (var seen in frame.Seen.Where(s => s.Entity == 0))
                Assert.Less(seen.State.Position.Z, 3.5f, "the front door camera saw indoors");
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator ALiveFloorKills()
    {
        yield return Play("shock");
        Assert.AreEqual(Outcome.Died, _game.BreakIn.Outcome);
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator ThePitKills()
    {
        yield return Play("pit");
        Assert.AreEqual(Outcome.Died, _game.BreakIn.Outcome);
    }

    /// <summary>A picture of what they can see, if WYWO_SHOTS says where to put it.</summary>
    static void Shoot(Camera eyes, string name)
    {
        string folder = System.Environment.GetEnvironmentVariable("WYWO_SHOTS");
        if (string.IsNullOrEmpty(folder)) return;
        var target = new RenderTexture(1280, 720, 24);
        var picture = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        (eyes.targetTexture, RenderTexture.active) = (target, target);
        eyes.Render();
        picture.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
        (eyes.targetTexture, RenderTexture.active) = (null, null);
        System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, name + ".png"), picture.EncodeToPNG());
        Object.Destroy(picture);
        Object.Destroy(target);
    }

    sealed class Hands : IRobberControls
    {
        public RobberInput Now;
        public RobberInput Read()
        {
            var now = Now;
            Now.Use = false;
            return now;
        }
    }

    /// <summary>The offline street at noon, on foot a few steps from somebody's front door, facing it.</summary>
    IEnumerator OnTheStreet(Hands hands, System.Func<Neighborhood.Lot, bool> which, bool vanOutside, HouseLayout mine = null)
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        void Call(string name, params object[] with) => typeof(Prototype).GetMethod(name, hidden).Invoke(_game, with);
        AudioListener.volume = 0; // somebody might be working next to it
        _game = new GameObject("Prototype").AddComponent<Prototype>();
        _game.Controls = hands;
        yield return null;
        Call("ClearAway");
        _game.FixedHour = 12;
        Call("OpenStreet", mine ?? new HouseLayout(), null);
        yield return null;
        _lot = _game.Street.Lots.First(l => l.IsMine == (mine != null) && which(l) && l.House.TryGetFrontDoor(out _, out _));
        _lot.House.TryGetFrontDoor(out var door, out _);
        _door = System.Array.FindIndex(_lot.Job.Doors.ToArray(), d => d.Kind == EdgeKind.FrontDoor);
        var step = _lot.Doorstep;
        var out_ = Vector3.ProjectOnPlane(step - _lot.ToStreet(door.Center.ToUnity()), Vector3.up).normalized;
        float yaw = Quaternion.LookRotation(-out_).eulerAngles.y;
        var (at, turned) = Parking.Outside(_game.Street.NumberOf(_lot));
        var van = new StreetPlayer.Pose { At = new Vector3(at.X + (vanOutside ? 0 : Road.Plot), 0, at.Y), Yaw = turned };
        typeof(Prototype).GetField("_parked", hidden).SetValue(_game, van);
        Call("GoWalking", null, new StreetPlayer.Pose { At = step + out_ * 1.5f, Yaw = yaw, Pitch = 5 });
        _game.Walker.Controls = hands.Read;
        yield return null;
    }

    Neighborhood.Lot _lot;
    int _door;

    /// <summary>Straight into robbing it, from wherever they're standing, with no door to open first.</summary>
    void BeginRobbing()
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        typeof(StreetPlayer).GetProperty("Wants").GetSetMethod(true).Invoke(_game.Walker, new object[] { StreetPlayer.Wish.Rob });
        typeof(Prototype).GetMethod("BeginRobbing", hidden).Invoke(_game, new object[] { _lot });
    }

    IEnumerator Until(System.Func<bool> done, float limit)
    {
        for (float end = Time.realtimeSinceStartup + limit; !done() && Time.realtimeSinceStartup < end;) yield return null;
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator YouWalkUpToADoorOpenItAndGoIn()
    {
        var hands = new Hands();
        yield return OnTheStreet(hands, l => l.House.Business == null, vanOutside: true);
        hands.Now.Move.Direction = Vector2.up;
        yield return Until(() => !_game.Walker || _game.Walker.Prompt == "Open", 10);
        hands.Now.Move.Direction = Vector2.zero;
        Assert.IsTrue(_game.Walker && _game.Walker.Prompt == "Open", "no way to open the door");
        var stood = _lot.FromStreet(_game.Walker.Feet);
        Shoot(_game.Walker.Eyes, "door-before");
        hands.Now.Use = true;
        yield return Until(() => _game.Player && _game.BreakIn.StateOf(EntityKind.Door, _door) != 0, 10);
        Assert.IsTrue(_game.Player, "the job never started");
        Assert.AreNotEqual(0, _game.BreakIn.StateOf(EntityKind.Door, _door), "the door never opened");
        Assert.Less(Vector3.Distance(stood, _game.Player.Spot.ToUnity()), 0.3f, "they were moved");
        Shoot(_game.Player.Eyes, "door-opening");
        yield return new WaitForSeconds(0.7f);
        Shoot(_game.Player.Eyes, "door-after");
        hands.Now.Move.Direction = Vector2.up;
        yield return Until(() => _game.BreakIn.House.IsInside(_game.Player.Spot), 6);
        Assert.IsTrue(_game.BreakIn.House.IsInside(_game.Player.Spot), "couldn't walk in");
        Shoot(_game.Player.Eyes, "door-inside");
    }

    /// <summary>In at the door and out again to beside the van, looking at it. Everything on the way's been done by the other tests.</summary>
    IEnumerator BesideTheVan(Hands hands)
    {
        yield return OnTheStreet(hands, l => l.House.Business == null, vanOutside: true);
        hands.Now.Move.Direction = Vector2.up;
        yield return Until(() => _game.Walker.Prompt == "Open", 5);
        hands.Now.Move.Direction = Vector2.zero;
        hands.Now.Use = true;
        yield return Until(() => _game.Player, 10);
        Assert.IsTrue(_game.Player, "the job never started");
        yield return new WaitForSeconds(0.3f);
        LookAtTheVan();
        yield return Until(() => _game.Player.Prompt?.StartsWith("Get in") == true, 3);
        Assert.AreEqual("Get in the van", _game.Player.Prompt);
    }

    void LookAtTheVan()
    {
        var job = _game.BreakIn;
        var van = job.VanOf(job.Me).At;
        _game.Player.PutBack(_game.View.Frame.InWorld(van + new System.Numerics.Vector3(0, 0, 1.8f)));
        _game.Player.Face(_game.View.Frame.WorldYaw(180), 10);
    }

    /// <summary>No screen, no fade, and nobody's moved. (docs/plan-seamless.md, step 4)</summary>
    [UnityTest, Timeout(100000)]
    public IEnumerator YouGetInTheVanAndDriveStraightOutOfTheJob()
    {
        var hands = new Hands();
        yield return BesideTheVan(hands);
        hands.Now.Use = true;
        yield return Until(() => _game.BreakIn.Me.Seat == 0, 2);
        Assert.AreEqual(0, _game.BreakIn.Me.Seat, "couldn't get in");
        yield return new WaitForSeconds(0.8f);
        var van = _game.Street.Van;
        Assert.IsTrue(van && van.gameObject.activeSelf, "there's no van to drive");
        Assert.IsFalse(_game.View.Van.gameObject.activeSelf, "there are two of it");
        Assert.IsFalse(_game.BreakIn.Over, "getting in isn't getting away");
        Shoot(_game.Player.Eyes, "van-in");
        hands.Now.Move.Direction = Vector2.up;
        float fastest = 0, jumped = 0, turned = 0;
        Vector3 last = van.transform.position, eyes = _game.Player.Eyes.transform.position;
        var facing = _game.Player.Eyes.transform.rotation;
        for (float end = Time.realtimeSinceStartup + 12; !_game.Walker && Time.realtimeSinceStartup < end;)
        {
            yield return null;
            var camera = _game.Walker ? _game.Walker.Eyes : _game.Player.Eyes;
            fastest = Mathf.Max(fastest, van.Speed);
            jumped = Mathf.Max(jumped, (camera.transform.position - eyes).magnitude - (van.transform.position - last).magnitude);
            turned = Mathf.Max(turned, Quaternion.Angle(facing, camera.transform.rotation));
            (last, eyes, facing) = (van.transform.position, camera.transform.position, camera.transform.rotation);
        }
        Assert.IsTrue(_game.Walker && _game.Walker.Driving, "never got away");
        Assert.AreSame(van, _game.Street.Van, "it's another van");
        yield return null;
        yield return null;
        Assert.Greater(van.Speed, fastest - 0.5f, "it stopped for the end of the job");
        Assert.Less(jumped, 1f, "the view jumped");
        Assert.Less(turned, 5f, "the view swung round");
        Shoot(_game.Walker.Eyes, "van-away");
        hands.Now.Move.Direction = Vector2.zero;
    }

    /// <summary>The van stays where it's left, and it's the same job.</summary>
    [UnityTest, Timeout(100000)]
    public IEnumerator YouCanGetOutOfTheVanAgain()
    {
        var hands = new Hands();
        yield return BesideTheVan(hands);
        hands.Now.Use = true;
        yield return Until(() => _game.BreakIn.Me.Seat == 0, 2);
        hands.Now.Move.Direction = Vector2.up;
        yield return new WaitForSeconds(0.7f);
        hands.Now.Move.Direction = Vector2.zero;
        yield return Until(() => _game.Player.Prompt == "Get out", 6);
        Assert.IsFalse(_game.BreakIn.Over, "that's not off the lot");
        var left = _game.Street.Van.transform.position;
        hands.Now.Use = true;
        yield return Until(() => _game.BreakIn.Me.Seat < 0, 2);
        yield return new WaitForSeconds(0.6f);
        Assert.IsTrue(_game.View.Van.gameObject.activeSelf && !_game.Street.Van.gameObject.activeSelf, "the wrong van's there");
        Assert.Less(Vector3.Distance(left, _game.View.Van.position), 0.1f, "the van isn't where it stopped");
        Assert.Less(Vector3.Distance(left, _game.Player.transform.position), 2.5f, "they aren't beside it");
        Shoot(_game.Player.Eyes, "van-out");
        LookAtTheVan();
        yield return Until(() => _game.Player.Prompt == "Get in the van", 3);
        Assert.AreEqual("Get in the van", _game.Player.Prompt, "and back in");
    }

    /// <summary>It used to be moved so that whatever house you were in was in the middle of the world. (docs/plan-seamless.md, step 3a)</summary>
    [UnityTest, Timeout(100000)]
    public IEnumerator TheStreetNeverMoves()
    {
        var hands = new Hands();
        yield return OnTheStreet(hands, l => l.House.Business == null && Mathf.Abs(Mathf.Sin(l.Yaw * Mathf.Deg2Rad)) > 0.9f, vanOutside: true); // sideways to the world
        var street = _game.Street.transform;
        var stood = Vector3.zero;
        void Still(string when)
        {
            Assert.AreEqual(Vector3.zero, street.position, when);
            Assert.AreEqual(Quaternion.identity, street.rotation, when);
        }
        Still("outside");
        hands.Now.Move.Direction = Vector2.up;
        yield return Until(() => !_game.Walker || _game.Walker.Prompt == "Open", 10);
        hands.Now.Move.Direction = Vector2.zero;
        Assert.IsTrue(_game.Walker, "they never got to the door");
        stood = _game.Walker.Feet;
        hands.Now.Use = true;
        yield return Until(() => _game.Player, 10);
        Assert.IsTrue(_game.Player, "the job never started");
        Still("in a house");
        Assert.Less(Vector3.Distance(stood, _game.Player.transform.position), 0.3f, "they were moved");
        hands.Now.Use = false;
        yield return new WaitForSeconds(0.7f);
        hands.Now.Move.Direction = Vector2.up;
        yield return Until(() => _game.BreakIn.House.IsInside(_game.Player.Spot), 6);
        Assert.IsTrue(_game.BreakIn.House.IsInside(_game.Player.Spot), "couldn't walk in");
        Still("further in");
        Shoot(_game.Player.Eyes, "sideways-inside");
    }

    /// <summary>In a house that's sideways to the world, things still go where you look and land where you are. (docs/plan-one-body.md, step 3a)</summary>
    [UnityTest, Timeout(100000)]
    public IEnumerator ThingsWorkInASidewaysHouse()
    {
        var hands = new Hands();
        // One with a window downstairs that nobody's put anything in front of, and something big enough to need both hands.
        yield return OnTheStreet(hands, l => l.House.Business == null && Mathf.Abs(Mathf.Sin(l.Yaw * Mathf.Deg2Rad)) > 0.9f
            && l.Job.Windows.Any(w => w.Y == 0 && w.Kind == EdgeKind.Window) && l.House.Loot.Any(t => t.Id.StartsWith("tv")), vanOutside: true);
        hands.Now.Move.Direction = Vector2.up;
        yield return Until(() => !_game.Walker || _game.Walker.Prompt == "Open", 10);
        hands.Now.Move.Direction = Vector2.zero;
        hands.Now.Use = true;
        yield return Until(() => _game.Player, 10);
        Assert.IsTrue(_game.Player, "the job never started");
        yield return new WaitForSeconds(0.5f);
        var (player, job, frame) = (_game.Player, _game.BreakIn, _game.View.Frame);

        void Look(System.Numerics.Vector3 at)
        {
            var way = frame.InWorld(at) - player.Eyes.transform.position;
            player.Face(Quaternion.LookRotation(Vector3.ProjectOnPlane(way, Vector3.up)).eulerAngles.y, -Mathf.Atan2(way.y, Vector3.ProjectOnPlane(way, Vector3.up).magnitude) * Mathf.Rad2Deg);
        }

        // A brick through a window
        job.Tools["brick"] = 3;
        int window = System.Array.FindIndex(job.Windows.ToArray(), w => w.Y == 0 && w.Kind == EdgeKind.Window);
        var edge = job.Windows[window];
        var out_ = edge.AlongX ? System.Numerics.Vector3.UnitZ : System.Numerics.Vector3.UnitX;
        if (job.House.IsInside(edge.Center + out_ * 0.6f)) out_ = -out_;
        player.PutBack(frame.InWorld(edge.Center + out_ * 1.6f));
        hands.Now.Slot = 0;
        for (int i = 0; i < 12 && player.Tool != "brick"; i++)
        {
            hands.Now.Next = 1;
            yield return null;
            hands.Now.Next = 0;
            yield return new WaitForSeconds(0.1f);
        }
        Assert.AreEqual("brick", player.Tool);
        yield return new WaitForSeconds(0.4f);
        Look(edge.Center + System.Numerics.Vector3.UnitY * 1.5f);
        yield return null;
        Shoot(player.Eyes, "sideways-window");
        hands.Now.Swing = true;
        yield return null;
        hands.Now.Swing = false;
        yield return Until(() => job.StateOf(EntityKind.Window, window) != 0, 2);
        Assert.AreNotEqual(0, job.StateOf(EntityKind.Window, window), "the brick never got to the window");
        yield return new WaitForSeconds(0.5f);

        // Through it
        player.PutBack(frame.InWorld(edge.Center + out_ * 0.8f));
        yield return new WaitForSeconds(0.3f);
        Look(edge.Center + System.Numerics.Vector3.UnitY * 1.3f);
        yield return Until(() => player.Prompt == "Climb through", 2);
        Shoot(player.Eyes, "sideways-climb");
        Assert.AreEqual("Climb through", player.Prompt);
        hands.Now.Use = true;
        yield return Until(() => job.House.IsInside(player.Spot), 4);
        yield return new WaitForSeconds(1);
        Assert.IsTrue(job.House.IsInside(player.Spot), "climbing in didn't get them in");
        Assert.Less(System.Numerics.Vector3.Distance(player.Spot, edge.Center), 2.2f, "they came out somewhere else");
        Shoot(player.Eyes, "sideways-in");

        // Pick something up, turn around, and put it down
        int big = Enumerable.Range(0, job.House.Loot.Count).Where(i => job.House.Loot[i].Id.StartsWith("tv")).DefaultIfEmpty(-1).First();
        Assert.GreaterOrEqual(big, 0, "there's no TV in here");
        var tv = job.House.Loot[big];
        bool held = false;
        foreach (var side in new[] { System.Numerics.Vector3.UnitZ, -System.Numerics.Vector3.UnitZ, System.Numerics.Vector3.UnitX, -System.Numerics.Vector3.UnitX })
        {
            var spot = tv.Position + side * 1.2f;
            spot.Y = HouseLayout.StoryOf(tv.Position.Y) * HouseLayout.StoryHeight;
            if (!job.House.IsInside(spot)) continue;
            player.PutBack(frame.InWorld(spot));
            yield return new WaitForSeconds(0.3f);
            Look(tv.Position + System.Numerics.Vector3.UnitY * tv.Box.Y / 2);
            hands.Now.UseHeld = hands.Now.Use = true;
            yield return Until(() => job.Held == big, 7);
            hands.Now.UseHeld = false;
            if (held = job.Held == big) break;
        }
        Assert.IsTrue(held, "they never picked the TV up");
        yield return new WaitForSeconds(0.5f);
        Shoot(player.Eyes, "sideways-carry");
        hands.Now.Drop = true;
        yield return null;
        hands.Now.Drop = false;
        yield return new WaitForSeconds(1);
        Assert.AreEqual(-1, job.Held, "they wouldn't put it down");
        int id = job.Id(EntityKind.Loot, big);
        var down = job.States[id].Position;
        Assert.Less(System.Numerics.Vector3.Distance(down, player.Spot), 2, "it landed somewhere else");
        Assert.Less(Vector3.Distance(_game.View.BodyOf(id).position, frame.InWorld(down)), 0.5f, "it isn't where the rules have it");
        Look(down);
        yield return null;
        Shoot(player.Eyes, "sideways-dropped");
    }

    /// <summary>Goes by the same rules as the real one, with nobody else about.</summary>
    sealed class PretendServer : IPaintServer
    {
        public readonly List<Tag> Tags = new List<Tag>();
        public int Stopped;
        Tag _going;
        long _last;
        static System.Threading.Tasks.Task<T> Say<T>(T what) => System.Threading.Tasks.Task.FromResult(what);
        public System.Threading.Tasks.Task<(int version, List<Tag> tags)> ReadGraffiti() => Say((1, Tags.ToList()));
        public System.Threading.Tasks.Task<(Tag tag, float takes)> StartGraffiti(Tag want) => Say((_going = want, 3f));
        public System.Threading.Tasks.Task StopGraffiti() => Say(++Stopped);
        public System.Threading.Tasks.Task<(Tag tag, long[] covered)> FinishGraffiti()
        {
            var covered = Graffiti.Covers(_going, Tags).Select(t => t.Id).ToArray();
            Tags.RemoveAll(t => covered.Contains(t.Id));
            _going.Id = ++_last;
            Tags.Add(_going);
            return Say((_going, covered));
        }
        public System.Threading.Tasks.Task CleanGraffiti(long id) => Say(Tags.RemoveAll(t => t.Id == id));
        public System.Threading.Tasks.Task RefreshPurse() => Say(0);
    }

    [UnityTest]
    public IEnumerator ABadConnectionPutsNothingBack()
    {
        yield return OnTheStreet(new Hands(), l => l.House.Business == null, vanOutside: true);
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        // There's no server, so nothing's heard but what's said here.
        var people = Passersby.Open(_game.Street, null);
        typeof(Passersby).GetField("_wait", hidden).SetValue(people, float.MaxValue);
        var life = _game.Street.Life;
        var murals = _game.Street.Murals = Murals.Open(_game.Street, new PretendServer());
        var away = (HashSet<int>)typeof(StreetLife).GetField("_away", hidden).GetValue(life);
        var going = (IDictionary)typeof(Murals).GetField("_going", hidden).GetValue(murals);
        people.News.Hear();
        life.Away(new[] { new OnlineHouse.PoliceText { round = 1 } });
        murals.Hear(1, new[] { new OnlineHouse.SprayText { key = 5, takes = 6, tag = new OnlineHouse.TagText { lot = -1, y = 1, scale = 1 } } });
        Assert.AreEqual(1, going.Count, "nobody's painting");
        yield return new WaitForSecondsRealtime(4.5f);
        Assert.IsTrue(people.News.IsQuiet);
        Assert.IsTrue(away.Contains(1), "the officer at the break-in is back on their round as well");
        Assert.AreEqual(1, going.Count, "half a tag's gone because nothing was heard about it");
        // But a server that never comes back lets go of both.
        people.News.Run(NewsClock.Waits + 1);
        yield return null;
        yield return null;
        Assert.IsFalse(away.Contains(1), "they never went back to work");
        Assert.AreEqual(0, going.Count, "still painting with nobody there");
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator PaintGoesOnTheWall()
    {
        var hands = new Hands();
        yield return OnTheStreet(hands, l => l.House.Business == null, vanOutside: true);
        _game.Walker.Controls = () => default;
        var server = new PretendServer();
        var murals = _game.Street.Murals = Murals.Open(_game.Street, server);
        var eyes = new GameObject("Eyes").AddComponent<Camera>();
        _made.Add(eyes.gameObject);
        (eyes.fieldOfView, eyes.nearClipPlane) = (70, 0.05f);
        murals.Hear(1, null);
        Assert.AreEqual(33, Graffiti.Pieces.Count(p => ModelSet.Current.Paint(p.Model)), "pieces without a picture");
        Assert.AreEqual(33, Graffiti.Pieces.Count(p => ModelSet.Current.Paint(p.Model + "_reveal")), "pieces that don't know what goes on first");
        foreach (string color in Graffiti.Pieces.Select(p => p.Can).Distinct()) Assert.IsTrue(ModelSet.Current.Find("spray_can_" + color), color);

        // The longest bare wall on the outside of the house, from every side.
        Tag best = null;
        for (int turn = 0; turn < 4; turn++)
            for (int x = 0; x < 16; x++)
                for (int z = 0; z < 16; z++)
                {
                    var way = Quaternion.Euler(0, turn * 90, 0) * Vector3.forward;
                    var corner = new Vector3(x + (turn % 2 == 0 ? 0.5f : 0), 1.4f, z + (turn % 2 == 0 ? 0 : 0.5f)) + way * Graffiti.Face;
                    if (Graffiti.Place(_lot.House, _game.Street.NumberOf(_lot), corner.ToRules(), turn * 90, 0) is { Inside: false } found && (best == null || found.Scale > best.Scale)) best = found;
                }
        Assert.IsNotNull(best, "not one wall to paint");
        void Face(Tag tag, float back, float aside = 0)
        {
            var way = Quaternion.Euler(0, tag.Yaw, 0) * Vector3.forward;
            var from = _lot.ToStreet(tag.At.ToUnity() + way * back + Vector3.Cross(Vector3.up, way) * aside);
            from.y = 1.6f;
            eyes.transform.position = from;
            eyes.transform.LookAt(_lot.ToStreet(tag.At.ToUnity()));
            murals.Eyes = eyes;
        }

        Face(best, 1.6f);
        murals.Can.Piece = 0;
        var can = WhileYouWereOut.Play.Hands.ForStreet(eyes.transform, eyes.transform);
        RobberInput held = default;
        void Step()
        {
            murals.Can.Run(held, eyes, null, Time.deltaTime);
            can.Spray(true, murals.Can.Painting, murals.Can.Progress, murals.Can.Color, Time.deltaTime);
        }
        for (int i = 0; i < 30; i++, Step()) yield return null;
        Assert.AreEqual("Hold to spray it", murals.Can.Prompt);
        Shoot(eyes, "paint-before");
        held.SwingHeld = true;
        for (float end = Time.time + 1.8f; Time.time < end; Step()) yield return null;
        Assert.IsTrue(murals.Can.Painting);
        Shoot(eyes, "paint-half");
        held.SwingHeld = false;
        for (int i = 0; i < 3; i++, Step()) yield return null;
        Assert.AreEqual(1, server.Stopped, "nobody told the server they'd let go");
        Assert.IsEmpty(server.Tags);
        held.SwingHeld = true;
        for (float end = Time.time + 6; server.Tags.Count == 0 && Time.time < end; Step()) yield return null;
        Assert.AreEqual(1, server.Tags.Count, "never finished");
        held.SwingHeld = false;
        can.gameObject.SetActive(false);
        yield return new WaitForSeconds(0.6f);
        Shoot(eyes, "paint-after");
        Assert.AreEqual(1, Object.FindObjectsByType<MeshRenderer>().Count(r => r.name.StartsWith("Graffiti, ")), "it isn't up, or something else is");
        Face(best, 7, 5);
        yield return null;
        Shoot(eyes, "paint-far");
        _game.FixedHour = 23;
        yield return new WaitForSeconds(0.6f);
        Shoot(eyes, "paint-night");
        _game.FixedHour = 12;

        // What anybody else sees: somebody at it, on their feet and then kneeling.
        var somebody = new GameObject("Somebody").AddComponent<RobberBody>();
        _made.Add(somebody.gameObject);
        somebody.EmptyHanded = true;
        somebody.Build();
        somebody.gameObject.SetActive(true);
        var outward = Quaternion.Euler(0, best.Yaw, 0) * Vector3.forward;
        var stand = _lot.ToStreet(new Vector3(best.At.X, 0, best.At.Z) + outward * 0.8f);
        float facing = Quaternion.LookRotation(_lot.ToStreet(Vector3.zero) - _lot.ToStreet(outward)).eulerAngles.y;
        Face(best, 3, 2);
        foreach (var (name, flags) in new[] { ("paint-standing", RobberFlags.Swinging), ("paint-kneeling", RobberFlags.Swinging | RobberFlags.Crouched) })
        {
            for (float end = Time.time + 1.2f; Time.time < end;)
            {
                somebody.Show(new EntityState { Position = stand.ToRules(), Yaw = facing, State = (int)(flags | Toolbelt.Find(Toolbelt.Can).Flag) }, Time.deltaTime);
                yield return null;
            }
            Assert.IsTrue(somebody.GetComponentsInChildren<Renderer>().Any(r => r.enabled && r.GetComponentsInParent<Transform>().Any(t => t.name.StartsWith("spray_can"))), "there's no can in their hand");
            if (somebody.CanColor != null) Assert.IsTrue(somebody.GetComponentsInChildren<Transform>().Any(t => t.name.StartsWith("spray_can_green")), "it's the wrong color");
            somebody.CanColor = "green";
            Shoot(eyes, name);
        }
        somebody.gameObject.SetActive(false);

        // And on the news.
        var clear = new Texture2D(1, 1);
        clear.SetPixel(0, 0, Color.clear);
        clear.Apply();
        Assert.IsTrue(NewsReel.ShowPiece(7, clear), "the news has no picture of it");
        if (System.Environment.GetEnvironmentVariable("WYWO_SHOTS") is { Length: > 0 } folder)
        {
            var tv = (RenderTexture)NewsReel.Screen;
            var still = new Texture2D(tv.width, tv.height, TextureFormat.RGB24, false);
            RenderTexture.active = tv;
            still.ReadPixels(new Rect(0, 0, tv.width, tv.height), 0, 0);
            RenderTexture.active = null;
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, "paint-news.png"), still.EncodeToPNG());
        }

        // One at storage, on the back of the row and on its end, and the paper on the step.
        const float back = StorageLot.FrontAt + StorageLot.RowDepth;
        foreach (var (at, yaw) in new[] { (new System.Numerics.Vector3(0, 1.5f, back), 0f), (new System.Numerics.Vector3(StorageLot.RowHalf, 1.5f, StorageLot.FrontAt + 3), 90f) })
        {
            var tag = Graffiti.Place(null, Graffiti.Storage, at, yaw, 7);
            Assert.IsNotNull(tag, "nowhere to paint at storage");
            tag.Id = 100 + (int)yaw;
            murals.Put(tag, new long[0]);
            var on = _game.Street.transform.TransformPoint(tag.At.ToUnity() + new Vector3(StorageLot.Middle(0).X, 0, StorageLot.Middle(0).Y));
            var way = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            eyes.transform.position = on + way * 3 + Vector3.Cross(Vector3.up, way) * 1.5f;
            eyes.transform.LookAt(on);
            yield return new WaitForSeconds(0.5f);
            bool hit = Physics.Raycast(on + way, -way, out var wall, 2, 1 << Layers.Solid);
            Debug.Log($"storage-wall: {(hit ? 1 - wall.distance : -99):0.00} ms off the {yaw} side");
            Shoot(eyes, "paint-storage-" + (int)yaw);
        }
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator YourOwnDoorOpensLikeAnyOther()
    {
        var hands = new Hands();
        yield return OnTheStreet(hands, l => true, vanOutside: false, mine: StandIns.For(4));
        Assert.IsNull(_game.Walker.Prompt, "there's nothing to say until they're at the door");
        hands.Now.Move.Direction = Vector2.up;
        yield return Until(() => !_game.Walker || _game.Walker.Prompt != null, 10);
        hands.Now.Move.Direction = Vector2.zero;
        Assert.AreEqual("Open", _game.Walker ? _game.Walker.Prompt : "walked in");
        var stood = _lot.FromStreet(_game.Walker.Feet);
        hands.Now.Use = true;
        yield return Until(() => _game.Player, 15);
        Assert.IsTrue(_game.Player && _game.BreakIn.Living, "they never got home");
        Assert.Less(Vector3.Distance(stood, _game.Player.Spot.ToUnity()), 0.3f, "they were moved");
        Assert.AreNotEqual(0, _game.BreakIn.StateOf(EntityKind.Door, _door), "the door never opened");
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator TheDogAndTheNewspaperAreStillThereThroughYourDoor()
    {
        var plan = Enumerable.Range(0, 240).Select(i => StandIns.For(i)).First(h => h.DogHome?.Id == Dogs.House && h.Business == null);
        var hands = new Hands();
        yield return OnTheStreet(hands, l => true, vanOutside: false, mine: plan);
        var street = _game.Street;
        street.Newspaper = NewspaperScreen.Deliver(street, street.Newspaper);
        Assert.IsTrue(street.Newspaper, "no newspaper");
        yield return Until(() => _lot.Dog is { IsHere: true } && _lot.View.DogIsOut, 5);
        Assert.IsTrue(_lot.View.DogIsOut, "no dog in the yard");

        var paper = street.Newspaper;
        Vector3? Dog() => _lot.View && _lot.View.DogsHead is { } head ? street.transform.InverseTransformPoint(head) : (Vector3?)null;
        var last = Dog().Value;
        float hop = 0;
        int gone = 0;
        IEnumerator Watch(System.Func<bool> until, float seconds)
        {
            for (float end = Time.time + seconds; Time.time < end && !until();)
            {
                yield return null; // there's no end of the frame without a window
                Assert.IsTrue(paper && paper.gameObject.activeInHierarchy, "the newspaper's gone");
                if (Dog() is not { } now)
                {
                    gone++;
                    continue;
                }
                float hopped = Vector3.Distance(now, last) - 3 * Time.deltaTime;
                (hop, last) = (Mathf.Max(hop, hopped), now);
            }
        }
        hands.Now.Move.Direction = Vector2.up;
        yield return Watch(() => _game.Walker && _game.Walker.Prompt == "Open", 10);
        hands.Now.Move.Direction = Vector2.zero;
        hands.Now.Use = true;
        yield return Watch(() => _game.Player, 15);
        Assert.IsTrue(_game.Player && _game.BreakIn.Living, "they never got home");
        yield return Watch(() => false, 2);
        hands.Now.Move.Direction = Vector2.up;
        yield return Watch(() => _game.BreakIn.House.IsInside(_game.Player.Spot), 6);
        yield return Watch(() => false, 0.5f);
        // It's shut itself behind them, so they turn round and open it again.
        hands.Now.Move.Direction = Vector2.zero;
        yield return Watch(() => false, 1);
        hands.Now.Turn = new Vector2(180, 0);
        yield return null;
        hands.Now.Turn = Vector2.zero;
        int front = _game.BreakIn.Doors.FindIndex(d => d.Kind == EdgeKind.FrontDoor);
        for (int i = 0; i < 20 && !_game.BreakIn.IsOpen(front); i++)
        {
            hands.Now.Move.Direction = Vector2.up * (i % 2);
            hands.Now.Use = true;
            yield return Watch(() => _game.BreakIn.IsOpen(front), 0.3f);
        }
        Assert.IsTrue(_game.BreakIn.IsOpen(front), "they can't open their own door from inside");
        hands.Now.Move.Direction = Vector2.up;
        yield return Watch(() => _game.Walker, 10);
        Assert.IsTrue(_game.Walker, "they never got back out");
        yield return Watch(() => false, 1);
        hands.Now.Move.Direction = Vector2.zero;
        yield return Watch(() => false, 4); // the house is put up again behind them
        Debug.Log($"dog-at-door: gone for {gone} frames, hop {hop:0.00} m");
        Assert.AreEqual(0, gone, "frames without the dog");
        Assert.Less(hop, 0.4f, "the dog jumped");
        Assert.AreSame(paper, street.Newspaper);
    }

    /// <summary>A poster in a corner, the sergeant's desk, and the shopping carts outside a shop.</summary>
    [UnityTest, Timeout(100000)]
    public IEnumerator PostersDesksAndCartsAreTheRightWayRound()
    {
        var plan = StandIns.For(4);
        FurnitureDef poster = null;
        foreach (var e in plan.Edges.Where(e => e.IsWall && e.Y == 0).ToList())
            foreach (int side in new[] { 1, -1 })
            {
                var out_ = e.Normal * side;
                var middle = e.Center + out_ * 0.1f + System.Numerics.Vector3.UnitY * 1.5f;
                float yaw = Mathf.Repeat(Mathf.Atan2(out_.X, out_.Z) * Mathf.Rad2Deg, 360);
                var fits = middle;
                if (poster != null || !plan.IsInside(middle + out_ * 1.5f) || !HouseRules.FitOnWall(plan, ref fits, yaw, 1) || (fits - middle).Length() < 0.05f) continue;
                if (plan.Furniture.Any(f => (f.Position - middle).Length() < 2) || plan.Loot.Any(l => (l.Position - middle).Length() < 2)) continue;
                int before = plan.Furniture.Count;
                Catalog.Find(Catalog.Snek).Place(plan, middle, yaw);
                poster = plan.Furniture[before];
            }
        Assert.IsNotNull(poster, "no corner to hang it in");
        var hung = poster.Position;
        HouseRules.Tidy(plan);
        Assert.Greater((poster.Position - hung).Length(), 0.05f, "it's still in the wall");
        yield return OnTheStreet(new Hands(), l => true, vanOutside: false, mine: plan);
        var street = _game.Street;
        var eyes = new GameObject("Eyes").AddComponent<Camera>();
        _made.Add(eyes.gameObject);
        eyes.CopyFrom(_game.Walker.Eyes);
        eyes.enabled = false;
        void Look(Vector3 from, Vector3 to, string name)
        {
            eyes.transform.position = street.transform.TransformPoint(from);
            eyes.transform.LookAt(street.transform.TransformPoint(to));
            Shoot(eyes, name);
        }
        Vector3 Hung(Vector3 off) => _lot.ToStreet(poster.Position.ToUnity() + Quaternion.Euler(0, poster.Yaw, 0) * off);
        Look(Hung(new Vector3(0.3f, 0.1f, 1.4f)), Hung(Vector3.zero), "look-poster");

        var cart = new GameObject("Cart").transform;
        _made.Add(cart.gameObject);
        cart.SetParent(street.transform, false);
        cart.localPosition = Vector3.ProjectOnPlane(_game.Walker.Feet, Vector3.up);
        const System.Reflection.BindingFlags inner = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
        var model = (GameObject)typeof(HouseView).GetMethod("Model", inner, null, new[] { typeof(string) }, null).Invoke(null, new object[] { "shopping_cart" });
        typeof(HouseView).GetMethods(inner).First(m => m.Name == "AddModel").Invoke(null, new object[] { model, cart, Vector3.zero, Color.white, null });
        Look(cart.localPosition + new Vector3(1.4f, 1.6f, 1.4f), cart.localPosition + Vector3.up * 0.6f, "look-cart");

        var desk = new Vector3(Jail.Building.Middle.X + 6.5f, 0, Jail.Building.Middle.Y - 25.5f);
        for (int i = 0; i < 30; i++)
        {
            street.Station.Mind(desk, false);
            yield return null;
        }
        street.Station.Mind(desk, false);
        Look(desk + new Vector3(1.8f, 1.7f, -2.5f), desk + Vector3.up, "look-desk-visitor");
        Look(desk + new Vector3(-1.8f, 1.9f, 2.2f), desk + Vector3.up * 0.9f, "look-desk-sergeant");
        var panel = JailPlan.Furniture.Single(f => f.model == "dispatch_desk");
        Assert.AreEqual(0, panel.yaw, "its buttons are for whoever's behind it");
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator ADogSomebodyElseHasIsWhereTheySayItIs()
    {
        bool HasDog(Neighborhood.Lot l) => l.House.DogHome?.Id == Dogs.House && l.House.Business == null;
        yield return OnTheStreet(new Hands(), HasDog, vanOutside: true);
        var street = _game.Street;
        yield return Until(() => _lot.Dog is { IsHere: true } && _lot.View.DogIsOut, 5);
        Assert.IsTrue(_lot.View.DogIsOut, "no dog in the yard");
        int number = street.NumberOf(_lot);
        var from = _lot.Dog.State.Position;
        void Tell(System.Numerics.Vector3 at, bool hidden) => street.Hear(new[] { new OnlineHouse.DogOutText { lot = number, x = at.X, y = at.Y, z = at.Z, yaw = 90, state = (int)DogMode.Walking, hidden = hidden } });
        var to = from;
        for (float t = 0; t < 2; t += Time.deltaTime)
        {
            to = from + new System.Numerics.Vector3(Mathf.Min(t, 1.5f), 0, 0);
            Tell(to, false);
            yield return null;
            Assert.Less((_lot.Dog.State.Position - to).Length(), 0.8f, "it isn't where they have it");
        }
        Assert.Less((_lot.Dog.State.Position - to).Length(), 0.1f);
        Tell(default, true);
        yield return null;
        yield return null;
        Assert.IsFalse(_lot.View.DogIsOut, "it's indoors, where nobody out here could see it");
        Tell(to, false);
        yield return null;
        yield return null;
        Assert.IsTrue(_lot.View.DogIsOut);
        street.Hear((OnlineHouse.DogOutText[])null);
        var last = _lot.Dog.State.Position;
        for (float t = 0; t < 3; t += Time.deltaTime)
        {
            yield return null;
            Assert.Less((_lot.Dog.State.Position - last).Length(), 2.5f * Time.deltaTime + 0.05f, "it jumped back");
            last = _lot.Dog.State.Position;
        }
    }

    /// <summary>
    /// Draws what goes on the screen over a picture. With no window Unity never calls OnGUI, so this starts and ends the drawing itself,
    /// the way it does for OnGUI.
    /// </summary>
    static void DrawOver(RenderTexture picture, System.Action draw)
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
        void Call(string name, params object[] with) => typeof(GUIUtility).GetMethod(name, hidden).Invoke(null, with);
        var (was, before) = (RenderTexture.active, Event.current);
        var state = System.Activator.CreateInstance(typeof(GUIUtility).Assembly.GetType("UnityEngine.ObjectGUIState"));
        RenderTexture.active = picture;
        bool srgb = GL.sRGBWrite;
        Call("BeginContainer", state);
        GL.sRGBWrite = false; // as it is for OnGUI
        try
        {
            Event.current = new Event { type = EventType.Repaint };
            Gui.Begin();
            // It goes by the size of the picture, in the monitor's own points.
            float scale = picture.height / 720f / (float)typeof(GUIUtility).GetProperty("pixelsPerPoint", hidden | System.Reflection.BindingFlags.Public).GetValue(null);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            draw();
        }
        finally
        {
            Call("EndContainer");
            GL.sRGBWrite = srgb;
            Event.current = before;
            ((System.IDisposable)state).Dispose();
            RenderTexture.active = was;
        }
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator YourPlacesAreOnTheCompass()
    {
        yield return OnTheStreet(new Hands(), l => true, vanOutside: false, mine: StandIns.For(4));
        var street = _game.Street;
        var home = _lot;
        var shop = street.Lots.First(l => l.House.Business != null);
        (shop.Neighbor ??= new OnlineHouse.Neighbor { House = shop.House }).IsMyShop = true;
        Assert.IsTrue(street.Storage, "no storage on this street");
        Vector3 Middle(Neighborhood.Lot lot) => street.transform.TransformPoint(lot.ToStreet(new Vector3(HouseLayout.LotSize / 2f, 0, HouseLayout.LotSize / 2f)));

        var eyes = new GameObject("Compass eyes").AddComponent<Camera>();
        _made.Add(eyes.gameObject);
        var from = Middle(home) + (street.transform.TransformPoint(home.Doorstep) - Middle(home)).normalized * 20;
        from.y = street.transform.position.y + 1.7f;
        var places = new (string name, Vector3 at, System.Func<Color32, bool> color)[]
        {
            ("home", Middle(home), c => c.r > c.g + 30 && c.b > c.g + 8),
            ("shop", Middle(shop), c => c.g > c.r + 40 && c.g > c.b + 15),
            ("storage", street.transform.TransformPoint(street.Storage.Outside), c => c.r > c.b + 60 && c.g > c.b + 40),
            ("van", from + (Middle(home) - from).normalized * -40, c => c.b > c.r + 60 && c.b > c.g + 30),
        };
        var finder = new CrewFinder();
        foreach (var (name, at, color) in places)
        {
            var way = Vector3.ProjectOnPlane(at - from, Vector3.up);
            foreach (bool away in new[] { false, true })
            {
                eyes.transform.SetPositionAndRotation(from, Quaternion.LookRotation(away ? -way : way));
                yield return null;
                var target = new RenderTexture(1920, 1080, 24);
                eyes.targetTexture = target;
                eyes.Render();
                eyes.targetTexture = null;
                DrawOver(target, () => finder.Draw(1280, street, null, eyes, name == "van" ? at : (Vector3?)null));
                var picture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                RenderTexture.active = target;
                picture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                RenderTexture.active = null;
                // The middle of the strip, which is 30 high and starts 8 down, when the screen's 720 high.
                float one = target.height / 720f;
                int found = 0;
                for (int x = (int)(-14 * one); x < 14 * one; x++)
                    for (int y = (int)(8 * one); y < 38 * one; y++)
                        if (color(picture.GetPixel(target.width / 2 + x, target.height - 1 - y))) found++;
                string folder = System.Environment.GetEnvironmentVariable("WYWO_SHOTS");
                if (!string.IsNullOrEmpty(folder)) System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, $"compass-{name}{(away ? "-behind" : "")}.png"), picture.EncodeToPNG());
                Object.Destroy(picture);
                Object.Destroy(target);
                Debug.Log($"compass {name}{(away ? " behind" : "")}: {found} of its color, {way.magnitude:0} m");
                if (away) Assert.Less(found, 5, name + " is on there with your back to it");
                else Assert.Greater(found, 20, name + " isn't on the compass");
            }
        }
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator SomebodysHomeInTheHousesThatArentAnybodys()
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        const float evening = 20, night = 2;
        yield return OnTheStreet(new Hands(), l => l.House.Business?.IsOpenAt(12) == true, vanOutside: false);
        var street = _game.Street;
        int today = TownClock.DayAt(System.DateTime.UtcNow);
        var other = typeof(HouseView).GetField("_other", hidden);
        bool Shown(Neighborhood.Lot lot) => other.GetValue(lot.View) is RobberBody body && body && body.gameObject.activeInHierarchy;
        foreach (float hour in new[] { evening, night })
        {
            _game.FixedHour = hour;
            var lots = street.Lots.Where(l => l.View && l.Resident != null).ToList();
            var home = lots.FirstOrDefault(l => Residents.IsHome(street.NumberOf(l), today, hour) && l.House.Furniture.Any(f => f.Id == "bed"));
            if (home == null) continue; // nobody is, tonight
            var eyes = new GameObject("Window eyes").AddComponent<Camera>();
            _made.Add(eyes.gameObject);
            var state = home.Resident.At(hour);
            // Close enough for them to be drawn, and from up over their shoulder.
            var body = home.View.transform.TransformPoint(state.Position.ToUnity());
            Physics.SyncTransforms();
            eyes.transform.position = body + (hour == night ? home.View.transform.TransformDirection(HouseLayout.Facing(state.Yaw).ToUnity()) * 1.4f + Vector3.up * 1.6f : new Vector3(0.9f, 1.5f, 0.9f));
            eyes.transform.LookAt(body + Vector3.up * (hour == night ? 0.1f : 1));
            street.ShowAll = true;
            yield return new WaitForSeconds(1);
            Assert.IsTrue(Shown(home), $"nobody's home at {hour}");
            foreach (var empty in lots.Where(l => !Residents.IsHome(street.NumberOf(l), today, hour))) Assert.IsFalse(Shown(empty), "there's somebody in an empty house");
            var lamp = new GameObject("Lamp").AddComponent<Light>();
            _made.Add(lamp.gameObject);
            lamp.transform.position = eyes.transform.position;
            Shoot(eyes, hour == night ? "resident-asleep" : "resident-up");
        }
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator AShopsNameAndWhatToPressDontSitOnTopOfEachOther()
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var hands = new Hands();
        yield return OnTheStreet(hands, l => l.House.Business?.IsOpenAt(12) == true, vanOutside: true);
        hands.Now.Move.Direction = Vector2.up;
        yield return Until(() => !_game.Walker || _game.Walker.Prompt == "Open", 10);
        Assert.IsTrue(_game.Walker && _game.Walker.Looking != null, "the shop's name isn't up");
        hands.Now.Move.Direction = Vector2.zero;
        var target = new RenderTexture(1280, 720, 24);
        DrawOver(target, () => typeof(Prototype).GetMethod("DrawStreet", hidden).Invoke(_game, new object[] { 1280f }));
        var picture = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        RenderTexture.active = target;
        picture.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
        RenderTexture.active = null;
        string folder = System.Environment.GetEnvironmentVariable("WYWO_SHOTS");
        if (!string.IsNullOrEmpty(folder)) System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, "shop-prompt.png"), picture.EncodeToPNG());
        Object.Destroy(picture);
        Object.Destroy(target);
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator OnACallYoureSeenFromBehindAndTheCordHoldsYou()
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var hands = new Hands();
        yield return OnTheStreet(hands, l => l.House.Business == null && l.House.Loot.Any(t => Catalog.IsPhone(t.Id)), vanOutside: true);
        var street = _game.Street;
        PhoneBook Call(object who, int place)
        {
            // There's no server, so it's put straight on the line.
            var see = (System.Func<PhoneView>)System.Delegate.CreateDelegate(typeof(System.Func<PhoneView>), who, who.GetType().GetMethod("SeeCall", hidden));
            var made = PhoneBook.Open(null, street, place, null, see);
            var stage = typeof(PhoneBook).GetNestedType("Stage", System.Reflection.BindingFlags.NonPublic);
            typeof(PhoneBook).GetMethod("Begin", hidden).Invoke(made, new object[] { System.Enum.Parse(stage, "Talking"), new OnlineHouse.ListingText { to = 40, name = "Somebody", number = "555-0100" } });
            return made;
        }
        float Out(Vector3 at, Vector3 from) => Vector3.ProjectOnPlane(at - from, Vector3.up).magnitude;
        IEnumerator Try(Camera eyes, System.Func<Vector3> feet, Vector3 phone, float cord, string name)
        {
            yield return null;
            yield return null;
            var body = Object.FindObjectsByType<PhoneView>(FindObjectsSortMode.None).Single().GetComponentInChildren<RobberBody>();
            yield return new WaitForSeconds(0.8f);
            var ear = feet() + Vector3.up * 1.6f;
            Assert.Greater(Vector3.Distance(eyes.transform.position, ear), 0.4f, "the camera's still in their head");
            Assert.IsNotNull(body.CordEnd, "there's nothing in their hand");
            Assert.Less(Vector3.Distance(body.CordEnd.Value, ear), 0.45f, "it isn't at their ear");
            Shoot(eyes, name);
            for (int way = 0; way < 4; way++)
            {
                hands.Now.Move = new MoveInput { Direction = way switch { 0 => Vector2.up, 1 => Vector2.right, 2 => Vector2.down, _ => Vector2.left }, Sprint = true };
                for (float end = Time.time + 2.5f; Time.time < end;)
                {
                    yield return null;
                    Assert.Less(Out(feet(), phone), cord + 0.15f, "they're past the end of the cord");
                }
                if (way == 2) Shoot(eyes, name + "-stretched");
            }
            hands.Now.Move = default;
        }

        // At the booth.
        var booth = street.transform.InverseTransformPoint(street.Payphone.position);
        typeof(Prototype).GetMethod("GoWalking", hidden).Invoke(_game, new object[] { null, new StreetPlayer.Pose { At = booth + new Vector3(0, 0, 0.7f), Yaw = 180, Pitch = 5 } });
        var walker = _game.Walker;
        walker.Controls = hands.Read;
        yield return null;
        var call = Call(walker, Phones.Booth);
        typeof(StreetPlayer).GetProperty("Phone").GetSetMethod(true).Invoke(walker, new object[] { call });
        Assert.IsFalse(walker.HasScreen, "a call doesn't need the pointer");
        yield return Try(walker.Eyes, () => walker.Feet, street.Payphone.TransformPoint(0, 1.2f, -0.4f), PhoneView.PayphoneCord, "call-booth");
        typeof(PhoneBook).GetMethod("Hear", hidden).Invoke(call, new object[] { new OnlineHouse.CallText { id = 7, state = "talking", person = true, calling = true, said = new[]
        {
            new OnlineHouse.SpokenText { n = 1, what = "call_yeah", voice = "b" }, new OnlineHouse.SpokenText { n = 2, what = "call_gas", voice = "a", mine = true }, new OnlineHouse.SpokenText { n = 3, what = "call_who", voice = "b" },
        } } });
        SaveDrawing("call-words", () =>
        {
            GUI.matrix *= Matrix4x4.Translate(new Vector3((1280 - Gui.Width) / 2, 0, 0));
            typeof(DeskScreen).GetMethod("Paint", hidden).Invoke(call, null);
        });
        Assert.IsTrue(walker.Back());
        yield return null;
        yield return null;
        Assert.IsTrue(!walker.Phone && !Object.FindAnyObjectByType<PhoneView>(), "it's still up");
        Assert.Less(Vector3.Distance(walker.Eyes.transform.position, walker.Feet + Vector3.up * BreakIn.EyeHeight), 0.1f, "they never got their eyes back");
        hands.Now.Move = new MoveInput { Direction = Vector2.down };
        yield return Until(() => Out(walker.Feet, street.Payphone.position) > 3, 5);
        Assert.Greater(Out(walker.Feet, street.Payphone.position), 3, "the cord's still got them");
        hands.Now.Move = default;

        // In a house. It starts from their front step, or they'd have walked off the job already.
        typeof(Prototype).GetMethod("GoWalking", hidden).Invoke(_game, new object[] { null, new StreetPlayer.Pose { At = _lot.Doorstep, Yaw = 0, Pitch = 5 } });
        yield return null;
        BeginRobbing();
        yield return Until(() => _game.Player, 10);
        var player = _game.Player;
        var house = _game.BreakIn.House;
        var phone = house.Loot.First(l => Catalog.IsPhone(l.Id)).Position.ToUnity();
        var stand = Enumerable.Range(0, 16).Select(i => phone + Quaternion.Euler(0, i * 22.5f, 0) * Vector3.forward * 0.8f)
            .First(p => house.IsInside(p.ToRules()) && !Physics.CheckCapsule(_lot.ToStreet(new Vector3(p.x, phone.y - 1, p.z)), _lot.ToStreet(new Vector3(p.x, phone.y + 0.1f, p.z)), 0.28f, 1 << Layers.Solid));
        (phone, stand) = (_lot.ToStreet(phone), _lot.ToStreet(stand)); // it's in the house up to here, and in the world from here on
        player.Motor.Teleport(new Vector3(stand.x, phone.y - 1.3f, stand.z));
        player.Face(Quaternion.LookRotation(Vector3.ProjectOnPlane(phone - stand, Vector3.up)).eulerAngles.y);
        yield return null;
        call = Call(_game, street.NumberOf(_lot));
        typeof(Prototype).GetField("_close", hidden).SetValue(_game, call);
        yield return Try(player.Eyes, () => player.transform.position, phone, PhoneView.HouseCord, "call-house");
        Assert.IsTrue(player.enabled, "they can't walk");
        typeof(Prototype).GetMethod("HangUp", hidden).Invoke(_game, null);
        yield return null;
        yield return null;
        Assert.IsTrue(!player.OnPhone && player.Motor.Tether == null && !Object.FindAnyObjectByType<PhoneView>(), "they're still on it");
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator YouKneelAtTheBoxOutsideAndCutThePhoneLine()
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var hands = new Hands();
        yield return OnTheStreet(hands, l => l.House.Business == null && l.House.PhoneBox() != null, vanOutside: true);
        typeof(Prototype).GetMethod("GoWalking", hidden).Invoke(_game, new object[] { null, new StreetPlayer.Pose { At = _lot.Doorstep, Yaw = 0, Pitch = 5 } });
        yield return null;
        BeginRobbing();
        yield return Until(() => _game.Player, 10);
        var (player, job) = (_game.Player, _game.BreakIn);
        player.Controls = hands;
        job.Tools[Toolbelt.Cutters] = 1;
        job.LineLuck = () => 0; // reported
        var (at, yaw) = job.House.PhoneBox().Value;
        var box = at.ToUnity();
        var ahead = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
        void Look(float back)
        {
            var feet = box + ahead * back;
            player.Motor.Teleport(_lot.ToStreet(new Vector3(feet.x, 0, feet.z)));
            player.Face(_lot.Yaw + yaw + 180, Mathf.Atan2(BreakIn.EyeHeight - box.y, back) * Mathf.Rad2Deg);
        }
        Look(1.1f);
        typeof(RobberPlayer).GetMethod("Hold", hidden | System.Reflection.BindingFlags.Public).Invoke(player, new object[] { Toolbelt.Cutters });
        yield return new WaitForSeconds(0.5f);
        Shoot(player.Eyes, "line-whole");
        Assert.AreEqual("Hold to cut the phone line", player.ToolPrompt);
        hands.Now.SwingHeld = true;
        float began = Time.time;
        yield return new WaitForSeconds(2);
        Assert.IsTrue(!job.LineCut && player.Motor.Crouched && player.HoldProgress > 0.2f, "they aren't down at it");
        Shoot(player.Eyes, "line-cutting");
        yield return Until(() => job.LineCut, 8);
        Assert.IsTrue(job.LineCut, "it never came off");
        Assert.Greater(Time.time - began, 4.5f, "that was quick");
        Assert.IsTrue(job.QuietPolice, "nobody's coming");
        hands.Now.SwingHeld = false;
        yield return new WaitForSeconds(0.5f);
        Look(1.1f);
        yield return new WaitForSeconds(0.3f);
        Shoot(player.Eyes, "line-cut");
        Look(4);
        yield return new WaitForSeconds(0.3f);
        Shoot(player.Eyes, "line-far");
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator YouKneelAtTheOtherBoxAndCutTheAlarmsWire()
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var hands = new Hands();
        yield return OnTheStreet(hands, l => l.House.Business == null && l.House.HasAlarmPanel && l.House.AlarmBox() != null, vanOutside: true);
        typeof(Prototype).GetMethod("GoWalking", hidden).Invoke(_game, new object[] { null, new StreetPlayer.Pose { At = _lot.Doorstep, Yaw = 0, Pitch = 5 } });
        yield return null;
        BeginRobbing();
        yield return Until(() => _game.Player, 10);
        var (player, job) = (_game.Player, _game.BreakIn);
        player.Controls = hands;
        job.Tools[Toolbelt.Cutters] = 1;
        job.WireLuck = () => 0; // reported
        var (at, yaw) = job.House.AlarmBox().Value;
        var box = at.ToUnity();
        var ahead = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
        void Look(float back)
        {
            var feet = box + ahead * back;
            player.Motor.Teleport(_lot.ToStreet(new Vector3(feet.x, 0, feet.z)));
            player.Face(_lot.Yaw + yaw + 180, Mathf.Atan2(BreakIn.EyeHeight - box.y, back) * Mathf.Rad2Deg);
        }
        Look(1.1f);
        typeof(RobberPlayer).GetMethod("Hold", hidden | System.Reflection.BindingFlags.Public).Invoke(player, new object[] { Toolbelt.Cutters });
        yield return new WaitForSeconds(0.5f);
        Shoot(player.Eyes, "wire-whole");
        Assert.AreEqual("Hold to cut the alarm wire", player.ToolPrompt);
        hands.Now.SwingHeld = true;
        float began = Time.time;
        yield return new WaitForSeconds(2);
        Assert.IsTrue(!job.WireCut && player.Motor.Crouched && player.HoldProgress > 0.08f, "they aren't down at it");
        Shoot(player.Eyes, "wire-cutting");
        yield return Until(() => job.WireCut, 20);
        Assert.IsTrue(job.WireCut, "it never came off");
        Assert.Greater(Time.time - began, 14, "that was quick");
        Assert.IsTrue(job.QuietPolice, "nobody's coming");
        hands.Now.SwingHeld = false;
        yield return new WaitForSeconds(0.5f);
        Look(1.1f);
        yield return new WaitForSeconds(0.3f);
        Shoot(player.Eyes, "wire-cut");
        Look(4);
        yield return new WaitForSeconds(0.3f);
        Shoot(player.Eyes, "wire-far");
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator TheClerkWalksOverAndPicksUpThePhone()
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var hands = new Hands();
        yield return OnTheStreet(hands, l => l.House.Business?.IsOpenAt(12) == true && l.House.Business.Id == "grocery", vanOutside: true);
        BeginRobbing();
        yield return Until(() => _game.Player, 10);
        var (player, job) = (_game.Player, _game.BreakIn);
        player.Controls = hands;
        var shop = job.House.Business;
        var till = shop.Shift.Path[0].ToUnity();
        // In front of the counter, like anybody waiting to pay.
        var spot = till + Quaternion.Euler(0, shop.Faces, 0) * Vector3.forward * 2.2f;
        player.Motor.Teleport(_lot.ToStreet(spot));
        player.Face(_lot.Yaw + shop.Faces + 180, 5);
        yield return Until(() => Vector3.Distance(job.Other.Position.ToUnity(), till) > 2.5f, 50);
        Assert.Greater(Vector3.Distance(job.Other.Position.ToUnity(), till), 2.5f, "they never left the register");
        job.HearClerkPhone(true);
        yield return new WaitForSeconds(0.8f);
        Assert.IsFalse(job.ClerkIsOnPhone, "they're not there yet");
        Shoot(player.Eyes, "clerk-walking");
        yield return Until(() => job.ClerkIsOnPhone, 12);
        Assert.IsTrue(job.ClerkIsOnPhone, "nobody picked up");
        yield return new WaitForSeconds(1.5f);
        Assert.IsTrue(_game.View.OtherOnPhone, "it isn't at their ear");
        Assert.Less(Vector3.Distance(job.Other.Position.ToUnity(), till), 0.05f, "they wandered off");
        Shoot(player.Eyes, "clerk-phone");
        job.HearClerkPhone(false);
        yield return Until(() => Vector3.Distance(job.Other.Position.ToUnity(), till) > 1, 40);
        Assert.IsTrue(!_game.View.OtherOnPhone && Vector3.Distance(job.Other.Position.ToUnity(), till) > 1, "they never went back to work");
    }

    /// <summary>Watched from outside: up out of a chair in the evening, and out of bed at night.</summary>
    [UnityTest, Timeout(100000)]
    public IEnumerator SomebodyAtHomeWalksOverAndPicksUpThePhone()
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        const float evening = 20, night = 2;
        yield return OnTheStreet(new Hands(), l => l.House.Business?.IsOpenAt(12) == true, vanOutside: false);
        var street = _game.Street;
        int today = TownClock.DayAt(System.DateTime.UtcNow), looked = 0;
        // What the server would say, by way of whoever's out on the street.
        var people = Passersby.Open(street, null);
        people.enabled = false; // there's no server
        if (!street.Bells) street.Bells = people.gameObject.AddComponent<PhoneBells>();
        typeof(PhoneBells).GetField("_people", hidden).SetValue(street.Bells, people);
        typeof(PhoneBells).GetField("_street", hidden).SetValue(street.Bells, street);
        void Phone(int[] rings, int[] onIt) => typeof(Passersby).GetMethod("HearPhones", hidden).Invoke(people, new object[] { new OnlineHouse.PhoneText { rings = rings, clerks = onIt } });
        var none = new int[0];
        street.ShowAll = true;
        foreach (float hour in new[] { evening, night })
        {
            _game.FixedHour = hour;
            var home = street.Lots.Where(l => l.View && l.Resident?.Answers(hour) > 4 && Residents.IsHome(street.NumberOf(l), today, hour)).OrderBy(l => l.Resident.Answers(hour)).FirstOrDefault();
            if (home == null) continue; // nobody is, tonight
            looked++;
            int number = street.NumberOf(home);
            float should = home.Resident.Answers(hour).Value;
            RobberBody Body() => typeof(HouseView).GetField("_other", hidden).GetValue(home.View) as RobberBody;
            Phone(none, none);
            yield return new WaitForSeconds(0.5f);
            var from = Body().transform.position;
            Phone(new[] { number }, none);
            yield return new WaitForSeconds(Phones.Notices + 1.2f);
            Assert.Greater(Vector3.Distance(from, Body().transform.position), 0.5f, $"they never got up at {hour}");
            Assert.IsNull(Body().OnPhone, "they aren't there yet");
            var eyes = new GameObject("Window eyes").AddComponent<Camera>();
            _made.Add(eyes.gameObject);
            var lamp = eyes.gameObject.AddComponent<Light>();
            void Watch(string name)
            {
                var body = Body().transform;
                // From whichever side of them has a clear view.
                var middle = body.position + Vector3.up * 1.2f;
                var side = Enumerable.Range(0, 12).Select(i => Quaternion.Euler(0, body.eulerAngles.y + i * 30, 0) * Vector3.forward * 2 + Vector3.up * 0.3f)
                    .OrderByDescending(d => Physics.SphereCast(middle, 0.1f, d.normalized, out var hit, d.magnitude, ~0, QueryTriggerInteraction.Ignore) ? hit.distance : d.magnitude).First();
                float room = Physics.SphereCast(middle, 0.1f, side.normalized, out var wall, side.magnitude, ~0, QueryTriggerInteraction.Ignore) ? wall.distance : side.magnitude;
                eyes.transform.position = middle + side.normalized * Mathf.Max(0.7f, room - 0.1f);
                eyes.transform.LookAt(middle);
                Shoot(eyes, name);
            }
            Watch(hour == night ? "resident-walking-night" : "resident-walking");
            yield return new WaitForSeconds(should - Phones.Notices - 1.2f + 0.3f);
            var spot = Body().transform.position;
            Phone(none, new[] { number });
            yield return new WaitForSeconds(1.5f);
            Assert.IsNotNull(Body().OnPhone, "it isn't at their ear");
            Assert.Less(Vector3.Distance(spot, Body().transform.position), 0.1f, "they weren't at it when it was picked up");
            Watch(hour == night ? "resident-phone-night" : "resident-phone");
            Phone(none, none);
            yield return new WaitForSeconds(1.5f);
            Assert.IsNull(Body().OnPhone, "they never put it down");
            Assert.Greater(Vector3.Distance(spot, Body().transform.position), 0.5f, "they never went back");
        }
        if (looked == 0) Assert.Ignore("nobody with a phone is home on this street today");
    }

    /// <summary>Draws it into a picture 1280 by 720, and saves it if somebody's asked for pictures.</summary>
    static void SaveDrawing(string name, System.Action draw)
    {
        var target = new RenderTexture(1280, 720, 24);
        DrawOver(target, draw);
        var picture = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        RenderTexture.active = target;
        picture.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
        RenderTexture.active = null;
        string folder = System.Environment.GetEnvironmentVariable("WYWO_SHOTS");
        if (!string.IsNullOrEmpty(folder)) System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, name + ".png"), picture.EncodeToPNG());
        Object.Destroy(picture);
        Object.Destroy(target);
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator APhoneHasABookAndRingsWhereItIs()
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var hands = new Hands();
        yield return OnTheStreet(hands, l => l.House.Business == null && l.House.Loot.Any(t => Catalog.IsPhone(t.Id)), vanOutside: false);
        var street = _game.Street;

        // A ringing phone's heard from where it is.
        var heard = PhoneBells.PhonesAt(street, street.NumberOf(_lot));
        var phones = _lot.House.Loot.Where(t => Catalog.IsPhone(t.Id)).Select(t => _lot.View.transform.TransformPoint(t.Position.ToUnity())).ToList();
        Assert.AreEqual(phones.Count, heard.Count);
        for (int i = 0; i < heard.Count; i++) Assert.Less((heard[i] - phones[i]).magnitude, 0.1f, "the bell isn't where the phone is");

        // The booth says what you can do there.
        var people = Passersby.Open(street, null);
        people.enabled = false; // there's no server
        var booth = street.transform.InverseTransformPoint(street.Payphone.position);
        typeof(Prototype).GetMethod("GoWalking", hidden).Invoke(_game, new object[] { null, new StreetPlayer.Pose { At = booth + new Vector3(0, 0, 1.1f), Yaw = 180, Pitch = 5 } });
        _game.Walker.Controls = hands.Read;
        yield return Until(() => _game.Walker.Prompt != null, 3);
        Assert.AreEqual("Use the phone", _game.Walker.Prompt);
        var hear = typeof(Passersby).GetMethod("HearPhones", hidden);
        hear.Invoke(people, new object[] { new OnlineHouse.PhoneText { rings = new[] { Phones.Booth } } });
        yield return Until(() => _game.Walker.Prompt == "Answer the phone", 3);
        Assert.AreEqual("Answer the phone", _game.Walker.Prompt);
        hear.Invoke(people, new object[] { null });

        // The book, full of every place on the street.
        var listings = new[] { (Phones.Police, "Police"), (Phones.Bank, "The bank"), (Phones.Work, "Day work"), (Phones.TheMan, "The man"), (Phones.Booth, "Payphone, self storage") }
            .Concat(Enumerable.Range(0, 120).Select(l => (l, Business.On(l) is { } shop ? $"{shop.Name}, {Phones.AddressOf(l)}" : Phones.AddressOf(l))))
            .Select(l => new OnlineHouse.ListingText { to = l.Item1, name = l.Item2, number = Phones.NumberOf(l.Item1) }).ToArray();
        var book = PhoneBook.Open(null, street, Phones.Booth);
        typeof(PhoneBook).GetMethod("Show", hidden).Invoke(book, new object[] { listings });
        var paint = typeof(DeskScreen).GetMethod("Paint", hidden);
        void Painted()
        {
            // The window here is narrower than the picture, so it goes in the middle.
            GUI.matrix *= Matrix4x4.Translate(new Vector3((1280 - Gui.Width) / 2, 0, 0));
            paint.Invoke(book, null);
        }
        yield return null;
        yield return null;
        SaveDrawing("phone-book", Painted);
        var pages = (ICollection)typeof(PhoneBook).GetField("_pages", hidden).GetValue(book);
        Assert.Greater(pages.Count, 8);
        typeof(PhoneBook).GetMethod("GoTo", hidden).Invoke(book, new object[] { 4 });
        yield return null;
        yield return null;
        SaveDrawing("phone-book-streets", Painted);

        // On a call, with somebody who's got a lot to say.
        var stage = typeof(PhoneBook).GetField("_stage", hidden);
        typeof(PhoneBook).GetField("_to", hidden).SetValue(book, listings[40]);
        stage.SetValue(book, System.Enum.Parse(stage.FieldType, "Ringing"));
        typeof(PhoneBook).GetMethod("Hear", hidden).Invoke(book, new object[] { new OnlineHouse.CallText { id = 7, state = "talking", person = true, calling = true, said = new[]
        {
            new OnlineHouse.SpokenText { n = 1, what = "call_yeah", voice = "b" }, new OnlineHouse.SpokenText { n = 2, what = "call_fridge", voice = "a", mine = true },
            new OnlineHouse.SpokenText { n = 3, what = "call_who", voice = "b" }, new OnlineHouse.SpokenText { n = 4, what = "from_a_newer_server", voice = "b" },
        } } });
        Assert.AreEqual("Talking", stage.GetValue(book).ToString());
        Assert.AreEqual(3, ((ICollection)typeof(PhoneBook).GetField("_said", hidden).GetValue(book)).Count);
        yield return null;
        yield return null;
        SaveDrawing("phone-call", Painted);
        Assert.IsTrue(book.Back());
        Assert.IsTrue(book.Done, "Esc didn't hang up");
        Object.Destroy(book.gameObject);
        yield return null;
    }

    /// <summary>Walked up to, it's petted with no job on. Turned away from, it notices them: a job if the van's outside, and barking if not.</summary>
    [UnityTest, Timeout(60000)]
    public IEnumerator AnybodysDogCanBePettedFromTheStreet([Values(false, true)] bool vanOutside)
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var hands = new Hands();
        yield return OnTheStreet(hands, l => l.House.Business == null && l.CanRob && l.House.DogHome?.Id == Dogs.House, vanOutside);
        // Some time of day when it's up.
        bool Up(float h) => new[] { 0, 10, 20 }.All(s => _lot.DogsDay.At(BreakIn.ShiftTime(h) + s) is var (it, inside) && !inside && (DogMode)it.State != DogMode.Asleep && !_lot.House.IsInside(it.Position));
        float hour = Enumerable.Range(0, 2400).Select(i => i / 100f).FirstOrDefault(Up);
        Assert.IsTrue(Up(hour), "it's never up");
        _game.FixedHour = hour;
        yield return Until(() => _lot.View && _lot.View.DogIsOut, 5);
        yield return null;
        var walker = _game.Walker;
        var motor = walker.You.Motor;
        void Look(Vector3 at)
        {
            var turn = Quaternion.LookRotation(at - walker.Eyes.transform.position).eulerAngles;
            (walker.You.Yaw, walker.You.Pitch) = (turn.y, Mathf.DeltaAngle(0, turn.x));
        }
        Vector3 Dog() => _lot.ToStreet(_lot.Dog.State.Position.ToUnity());
        // Somewhere with room to stand that it's looking at.
        var facing = Quaternion.Euler(0, _lot.Yaw + _lot.Dog.State.Yaw, 0);
        var spot = Enumerable.Range(0, 9).Select(i => Dog() + facing * Quaternion.Euler(0, (i + 1) / 2 * 15 * (i % 2 == 0 ? 1 : -1), 0) * Vector3.forward * 1.5f + Vector3.up * 0.05f)
            .Where(p => !Physics.CheckCapsule(p + Vector3.up * 0.45f, p + Vector3.up * 1.5f, 0.3f, 1 << Layers.Solid, QueryTriggerInteraction.Ignore)).Cast<Vector3?>().FirstOrDefault();
        Assert.IsNotNull(spot, "there's nowhere to stand");
        motor.Teleport(spot.Value);
        for (int i = 0; i < 5; i++)
        {
            yield return null;
            Look(Dog() + Vector3.up * 0.5f);
        }
        yield return null;
        Assert.AreEqual("Pet the dog", walker.Prompt);
        yield return new WaitForSeconds(2);
        Assert.IsTrue(walker && _game.Walker == walker && walker.Prompt == "Pet the dog", "it wasn't fine with being walked up to");
        hands.Now.Use = true;
        yield return null;
        yield return null;
        hands.Now.Use = false;
        Assert.IsTrue(_lot.Dog.Petted, "it wasn't petted");
        var lamp = new GameObject("Lamp").AddComponent<Light>();
        _made.Add(lamp.gameObject);
        (lamp.type, lamp.range, lamp.intensity) = (LightType.Point, 6, 4);
        lamp.transform.position = walker.Eyes.transform.position + Vector3.up * 0.4f;
        yield return new WaitForSeconds(1);
        var palm = walker.Eyes.GetComponentInChildren<WhileYouWereOut.Play.Hands>().GetComponentsInChildren<Transform>().First(t => t.name == "LeftHand");
        Vector2 onScreen = walker.Eyes.WorldToViewportPoint(palm.position), head = walker.Eyes.WorldToViewportPoint((Vector3)typeof(StreetPlayer).GetMethod("HeadOf", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).Invoke(null, new object[] { _lot }));
        Assert.Less(Vector2.Distance(onScreen, head), 0.15f, $"the hand's at {onScreen}, and its head's at {head}");
        Shoot(walker.Eyes, "dog-petted" + (vanOutside ? "-van" : ""));
        yield return new WaitForSeconds(1.8f);
        Assert.IsTrue(walker && _game.Walker == walker, "petting it started a job");
        Shoot(walker.Eyes, "dog-after" + (vanOutside ? "-van" : ""));

        // Nobody gets to turn their back on it and carry on to the house.
        for (float end = Time.realtimeSinceStartup + 8; Time.realtimeSinceStartup < end && walker && _game.Walker == walker && !_lot.Dog.Barks;) // both gone counts as the same
        {
            Look(walker.Eyes.transform.position + (walker.Eyes.transform.position - Dog()));
            yield return null;
        }
        if (vanOutside)
        {
            yield return Until(() => _game.Player, 10);
            Assert.IsTrue(_game.Player && !_game.BreakIn.Living, "the job never started");
            yield break;
        }
        Assert.IsTrue(_lot.Dog.Barks, "it never noticed them");
        Look(Dog() + Vector3.up * 0.5f);
        yield return new WaitForSeconds(1);
        Assert.AreNotEqual("Pet the dog", walker.Prompt, "only calm dogs");
        Shoot(walker.Eyes, "dog-barking");
        Assert.IsTrue(walker && _game.Walker == walker);
        motor.Teleport(_lot.ToStreet(new Vector3(HouseLayout.LotSize / 2f, 0, -HouseLayout.Yard - 1.5f)));
        yield return Until(() => !_lot.Dog.Barks, 6);
        Assert.IsFalse(_lot.Dog.Barks, "it never let it go");
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator TheDogBarksAtARingingPhone()
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        yield return OnTheStreet(new Hands(), l => l.House.Business == null && l.House.DogHome?.Id == Dogs.House, vanOutside: false);
        var street = _game.Street;
        var people = Passersby.Open(street, null);
        people.enabled = false; // there's no server
        if (!street.Bells)
        {
            // It's only there when you're online.
            street.Bells = people.gameObject.AddComponent<PhoneBells>();
            typeof(PhoneBells).GetField("_people", hidden).SetValue(street.Bells, people);
            typeof(PhoneBells).GetField("_street", hidden).SetValue(street.Bells, street);
        }
        int place = street.NumberOf(_lot);
        yield return Until(() => _lot.View.DogIsOut, 5);
        Assert.IsTrue(_lot.View.DogIsOut, "there's no dog in the yard");
        var dog = _lot.View.GetComponentInChildren<DogBody>();
        Assert.AreNotEqual("bark", dog.Doing);
        Assert.IsFalse(dog.Barks);
        var hear = typeof(Passersby).GetMethod("HearPhones", hidden);
        hear.Invoke(people, new object[] { new OnlineHouse.PhoneText { rings = new[] { place }, dogs = new[] { new OnlineHouse.DogText { place = place, coat = _lot.House.Dog.Coat } } } });
        yield return Until(() => dog.Doing == "bark" || dog.Barks, 5);
        Assert.IsTrue(dog.Doing == "bark" || dog.Barks, "it's just lying there");
        yield return new WaitForSeconds(0.4f);
        var at = dog.transform.position;
        var eyes = _game.Walker.Eyes;
        var (stood, looked) = (eyes.transform.position, eyes.transform.rotation);
        // From wherever around it there's nothing in the way, as near to its face as that gets.
        var chest = at + Vector3.up * 0.45f;
        Assert.IsFalse(Physics.Raycast(chest, dog.transform.forward, 0.6f, 1 << Layers.Solid, QueryTriggerInteraction.Ignore), "its head's in the wall");
        var from = new[] { 30, -30, 60, -60, 90, -90, 120, -120, 150, -150, 180 }.Select(turn => at + Quaternion.Euler(0, turn, 0) * dog.transform.forward * 2.6f + Vector3.up * 1.2f)
            .Where(spot => !Physics.Linecast(chest, spot, 1 << Layers.Solid) && !Physics.CheckSphere(spot, 0.3f, 1 << Layers.Solid)).ToList();
        Assert.IsNotEmpty(from, "there's no seeing it from anywhere");
        eyes.transform.position = from[0];
        eyes.transform.LookAt(at + Vector3.up * 0.35f);
        Shoot(eyes, "dog-bell");
        eyes.transform.SetPositionAndRotation(stood, looked);
        yield return Until(() => dog.Doing != "bark" && !dog.Barks, 4);
        Assert.IsTrue(dog.Doing != "bark" && !dog.Barks, "it never stops for breath");
        hear.Invoke(people, new object[] { null });
        yield return null;
        yield return null;
        Assert.IsNull(street.Bells.DogHears(place));
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator WithoutTheVanOutsideTheDoorStaysShut()
    {
        var hands = new Hands();
        yield return OnTheStreet(hands, l => l.House.Business == null, vanOutside: false);
        hands.Now.Move.Direction = Vector2.up;
        yield return Until(() => _game.Walker.Looking == "Park the van outside first", 10);
        Assert.AreEqual("Park the van outside first", _game.Walker.Looking);
        Assert.IsNull(_game.Walker.Prompt);
        hands.Now.Use = true;
        yield return new WaitForSeconds(1);
        Assert.IsTrue(_game.Walker, "it started anyway");
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator AnOpenShopOnlyNeedsAPush()
    {
        var hands = new Hands();
        yield return OnTheStreet(hands, l => l.House.Business?.IsOpenAt(12) == true, vanOutside: false);
        hands.Now.Move.Direction = Vector2.up;
        yield return Until(() => !_game.Walker || _game.Walker.Prompt == "Open", 10);
        if (_game.Walker)
        {
            Assert.IsNull(_game.Walker.OtherPrompt, "robbing it takes the van");
            hands.Now.Use = true;
        }
        float worst = 0;
        yield return Until(() =>
        {
            worst = Mathf.Max(worst, Time.unscaledDeltaTime);
            return _game.Player && _game.BreakIn.House.IsInside(_game.Player.Spot);
        }, 12);
        Debug.Log($"shop: {worst * 1000:0} ms for the slowest frame going in");
        Assert.IsTrue(_game.Player && _game.BreakIn.House.IsInside(_game.Player.Spot), "couldn't walk into the shop");
        Assert.IsTrue(_game.BreakIn.Shopping, "it's a robbery");
        hands.Now.Use = false;
        hands.Now.Move.Direction = Vector2.down; // back out the way they came
        worst = 0;
        yield return Until(() =>
        {
            worst = Mathf.Max(worst, Time.unscaledDeltaTime);
            return _game.Walker;
        }, 12);
        Assert.IsTrue(_game.Walker, "couldn't walk out again");
        hands.Now.Move.Direction = Vector2.zero;
        for (float end = Time.realtimeSinceStartup + 1.5f; Time.realtimeSinceStartup < end; worst = Mathf.Max(worst, Time.unscaledDeltaTime)) yield return null;
        Debug.Log($"shop: {worst * 1000:0} ms for the slowest frame coming out");
        Assert.IsFalse(_lot.Job.Shopping, "the street never got its shop back");
    }

    /// <summary>In a door and out again, nothing about you is swapped, stopped, or moved. (docs/plan-one-body.md, step 3c)</summary>
    [UnityTest, Timeout(100000)]
    public IEnumerator YouAreTheSameYou()
    {
        var hands = new Hands();
        yield return OnTheStreet(hands, l => l.House.Business?.IsOpenAt(12) == true, vanOutside: false);
        var (you, eyes, motor) = (_game.Walker.You, _game.Walker.Eyes, _game.Walker.You.Motor);
        float jumped = 0;
        var was = eyes.transform.position;
        void Watch()
        {
            // A sprint's 6 m/s, so anything over that much and a bit is being put somewhere.
            jumped = Mathf.Max(jumped, Vector3.Distance(was, eyes.transform.position) - 7 * Time.unscaledDeltaTime);
            was = eyes.transform.position;
        }
        void Same(Part now, string when)
        {
            Assert.IsTrue(you && eyes && motor, "you were made again " + when);
            Assert.IsTrue(now.You == you && you.Part == now && now.Eyes == eyes, "somebody else " + when);
            Assert.AreEqual(1, you.GetComponents<Part>().Length, "two of you at once " + when);
        }
        hands.Now.Move.Direction = Vector2.up;
        yield return Until(() =>
        {
            Watch();
            return !_game.Walker || _game.Walker.Prompt == "Open";
        }, 10);
        hands.Now.Use = true;
        yield return Until(() =>
        {
            Watch();
            return _game.Player && _game.BreakIn.House.IsInside(_game.Player.Spot);
        }, 12);
        Assert.IsTrue(_game.Player, "couldn't walk in");
        Same(_game.Player, "going in");
        hands.Now.Use = false;
        hands.Now.Move.Direction = Vector2.down;
        float speed = 0;
        yield return Until(() =>
        {
            Watch();
            if (!_game.Walker) speed = motor.Speed;
            return _game.Walker;
        }, 12);
        Assert.IsTrue(_game.Walker, "couldn't walk out");
        Assert.Greater(motor.Speed, speed * 0.9f, "the door stopped them");
        yield return null;
        Watch();
        Same(_game.Walker, "coming out");
        Assert.Less(jumped, 0.12f, "the view jumped");
        hands.Now.Move.Direction = Vector2.zero;
    }

    /// <summary>They fall over once, and they're still lying there until the server stops saying so. (docs/plan-seamless.md, step 4)</summary>
    [UnityTest]
    public IEnumerator ABodyStaysWhereItFell()
    {
        yield return OnTheStreet(new Hands(), l => l.House.Business == null, vanOutside: false);
        var (street, walker) = (_game.Street, _game.Walker);
        var bodies = Bodies.Open(street.transform, street);
        var spot = street.transform.InverseTransformPoint(walker.Feet + Vector3.ProjectOnPlane(-walker.Eyes.transform.forward, Vector3.up).normalized * 2);
        var (along, left) = Road.From(spot.x, spot.z);
        // The way the server says it.
        void Say(float so, params int[] keys) => bodies.Hear(JsonUtility.FromJson<OnlineHouse.OthersText>("{\"bodies\":" + (keys.Length == 0 ? "null" : "[" + string.Join(",", keys.Select(k =>
            System.FormattableString.Invariant($"{{\"key\":{k},\"job\":1,\"x\":{along + (k - 1) * 3},\"y\":{spot.y},\"z\":{left},\"yaw\":90,\"outfit\":null,\"so\":{so}}}"))) + "]") + "}").bodies);
        RobberBody[] Lying() => bodies.GetComponentsInChildren<RobberBody>();
        float Head(RobberBody body) => body.GetComponentsInChildren<Transform>().First(t => t.name == "Head").position.y - walker.Feet.y;
        Say(0, 1);
        yield return null;
        var first = Lying().Single();
        Assert.Greater(Head(first), 1, "they were down before they'd fallen");
        yield return new WaitForSeconds(3);
        Say(3, 1);
        yield return null;
        Assert.AreSame(first, Lying().Single(), "that's not the same one");
        for (float until = Time.time + 2; Time.time < until;)
        {
            yield return null;
            Assert.Less(Head(first), 0.6f, "they got up again");
        }
        // Somebody who comes along later doesn't see the other one fall.
        Say(60, 2);
        yield return null;
        var second = Lying().Single();
        Assert.IsFalse(first, "the first one's awake");
        Assert.Less(Head(second), 0.6f, "they'd have been down for a minute");
        var from = new GameObject("From").AddComponent<Camera>();
        _made.Add(from.gameObject);
        from.transform.position = second.transform.position + new Vector3(1.5f, 2, 1.5f);
        from.transform.LookAt(second.transform.position);
        Shoot(from, "body");
        Say(0);
        yield return null;
        Assert.IsEmpty(Lying(), "nobody's named any more");
    }

    /// <summary>Arrested, and in the back of a police car all the way to the jail, whatever they press. (docs/plan-seamless.md, step 4)</summary>
    [UnityTest, Timeout(150000)]
    public IEnumerator AnArrestIsARideInTheBackOfAPoliceCar()
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var hands = new Hands();
        yield return OnTheStreet(hands, l => l.House.Business == null && JailRide.Needed(new System.Numerics.Vector2(l.At.x, l.At.z)), vanOutside: true);
        var (street, walker) = (_game.Street, _game.Walker);
        // There's no server, so this is what it would have said.
        var people = Passersby.Open(street, null);
        typeof(Passersby).GetField("_wait", hidden).SetValue(people, float.MaxValue);
        void Say(string what, object is_) => typeof(Passersby).GetProperty(what).GetSetMethod(true).Invoke(people, new[] { is_ });
        const int id = 1000001, friend = 7;
        var from = new System.Numerics.Vector2(walker.Feet.x, walker.Feet.z);
        var ride = new JailRide(from);
        float began = Time.time;
        var hear = typeof(Passersby).GetMethod("Hear", hidden, null, new[] { typeof(Passersby.Spot) }, null);
        void Car(bool full)
        {
            people.News.Hear();
            if (full) hear.Invoke(people, new object[] { new Passersby.Spot { key = friend, how = Passersby.Riding, taken = id, time = 1 + Time.time - began, outfit = "male_dad", van = "" } });
            street.Life.HearPursuit(new[] { new OnlineHouse.CarText { id = id, lot = -1, after = full ? friend : 0, siren = full, fromX = from.X, fromZ = from.Y, so = Time.time - began } });
        }
        Car(true);
        Say("Cell", new OnlineHouse.CellText { on = true, cell = 0, spot = 0, seconds = 60, fine = 100, tries = 3 });
        Say("InCopCar", id);
        yield return null;
        yield return null;
        yield return null; // the friend moves over once you're in, and whoever's gone from the first seat goes at the end of the frame
        Assert.IsTrue(walker.InCopCar && walker.LockedUp, "they aren't in the car");
        Assert.IsNull(walker.InCell, "they're in the cell already");
        var car = street.Life.JailCar(id);
        Assert.IsTrue(car, "there's no car");
        var others = car.GetComponentsInChildren<RobberBody>();
        Assert.AreEqual(2, others.Length, "there's whoever's driving, and the friend");
        float worst = 0, next = 0;
        bool shot = false, looked = false;
        AtTheEnd.Of(_game.gameObject, () =>
        {
            if (walker && walker.InCopCar && car && Time.time - began > 2) worst = Mathf.Max(worst, Vector3.Distance(walker.Eyes.transform.position, car.TransformPoint(CopCar.Eyes.ToUnity())));
        });
        while (Time.time - began < ride.Takes)
        {
            hands.Now.Use = true; // the way to skip anything
            hands.Now.Turn = new Vector2(looked ? -2 : 2, 0);
            if (Time.time > next)
            {
                Car(true);
                next = Time.time + 0.15f;
            }
            yield return null;
            Assert.IsTrue(walker.InCopCar, $"they were out of it after {Time.time - began:0.0} of {ride.Takes:0.0} seconds");
            Assert.IsNull(walker.Prompt, "there's something to press");
            if (!shot && Time.time - began > 6)
            {
                Shoot(walker.Eyes, "jail-ride-inside");
                var outside = new GameObject("Outside").AddComponent<Camera>();
                outside.transform.position = car.TransformPoint(new Vector3(4, 1.6f, -1.6f));
                outside.transform.LookAt(car.position + Vector3.up * 0.9f);
                Shoot(outside, "jail-ride-outside");
                Object.Destroy(outside.gameObject);
                shot = true;
            }
            looked |= Time.time - began > 8;
        }
        Assert.Less(worst, 0.1f, "the view came out of the car");
        for (float end = Time.time + 6; Time.time < end;)
        {
            yield return null;
            Assert.Less(Vector3.Distance(street.transform.InverseTransformPoint(car.position), new Vector3(ride.At(ride.Takes).at.X, 0, ride.At(ride.Takes).at.Y)), 0.5f, "it drove off with them in it");
        }
        Say("InCopCar", 0);
        yield return null;
        yield return null;
        Assert.IsFalse(walker.InCopCar);
        Assert.IsNotNull(walker.InCell, "they never got to the cell");
        Assert.IsTrue(Jail.IsInCell(0, new System.Numerics.Vector2(walker.Feet.x, walker.Feet.z)), "they're somewhere else");
        hands.Now.Turn = Vector2.zero;
    }

    /// <summary>Pulled out of the laundry by a cop, and then let out of the cell. They're out front, or by their cell, and not back at the cart they climbed into. (docs/plan-jailbreak.md, step 1)</summary>
    [UnityTest, Timeout(120000)]
    public IEnumerator BeingPulledOutOfTheLaundryIsOverOnceYoureInTheCell([Values] bool pays)
    {
        var hands = new Hands();
        yield return OnTheStreet(hands, l => l.House.Business == null, vanOutside: true);
        var (street, walker) = (_game.Street, _game.Walker);
        // There's no server, so this is what it would have said.
        var people = Passersby.Open(street, null);
        people.enabled = false;
        void Say(string what, object is_) => typeof(Passersby).GetProperty(what).GetSetMethod(true).Invoke(people, new[] { is_ });
        const int cell = 1, cart = 1;
        var shut = new OnlineHouse.CellText { on = true, cell = cell, spot = 0, seconds = 60, fine = 100, tries = 3 };
        var open = new OnlineHouse.CellText { on = true, open = true, cell = cell, spot = 0, seconds = 60, fine = 100, tries = 3 };
        var by = LaundryRun.Carts[cart].at + new System.Numerics.Vector2(0, -1.2f);
        System.Numerics.Vector2 Feet() => new System.Numerics.Vector2(walker.Feet.x, walker.Feet.z);

        // Out of the cell, and into the laundry.
        Say("Cell", open);
        walker.You.Motor.Teleport(new Vector3(by.X, 0.05f, by.Y));
        yield return null;
        Say("Hiding", new OnlineHouse.HidingText { on = true, cart = cart });
        yield return new WaitForSeconds(1);
        Assert.Less(System.Numerics.Vector2.Distance(Feet(), by), 3, "they never climbed in");
        // A cop's got them, and they're back where they started.
        Say("Hiding", null);
        Say("Cell", shut);
        for (float end = Time.time + 20; walker.InCell == null || !Jail.IsInCell(cell, Feet());)
        {
            Assert.Less(Time.time, end, "they never got to the cell");
            yield return null;
        }
        yield return new WaitForSeconds(1);
        // They've paid, or picked the lock.
        Say("Cell", pays ? null : open);
        for (float end = Time.time + 1.5f; Time.time < end;)
        {
            yield return null;
            Assert.Greater(System.Numerics.Vector2.Distance(Feet(), by), 5, "they're back at the laundry");
        }
        if (pays) Assert.Less(System.Numerics.Vector2.Distance(Feet(), Jail.WayOut), 0.5f, "they aren't at the front door");
        else Assert.IsTrue(Jail.IsInCell(cell, Feet()), "nobody's walked out of it yet");
    }

    /// <summary>From the car to the cell, and from the cell to the front door, with a cop, and without a blink. (docs/plan-seamless.md, step 4)</summary>
    [UnityTest, Timeout(200000)]
    public IEnumerator ACopWalksYouToYourCellAndBackOut()
    {
        var hands = new Hands();
        yield return OnTheStreet(hands, l => l.House.Business == null && JailRide.Needed(new System.Numerics.Vector2(l.At.x, l.At.z)), vanOutside: true);
        var (street, walker) = (_game.Street, _game.Walker);
        // There's no server, so this is what it would have said.
        var people = Passersby.Open(street, null);
        people.enabled = false;
        void Say(string what, object is_) => typeof(Passersby).GetProperty(what).GetSetMethod(true).Invoke(people, new[] { is_ });
        const int cell = 1;
        int id = 0;
        var cellNow = new OnlineHouse.CellText { on = true, cell = cell, spot = 0, seconds = 60, fine = 100, tries = 3 };

        IEnumerator Walked(System.Numerics.Vector2 from, bool isOut)
        {
            id++;
            var way = new JailWalk(from, cell, 0, isOut);
            float began = Time.time, next = 0, worst = 0;
            string where = null;
            void Told(bool mine) => people.Escorts.Hear(new[] { new OnlineHouse.WalkText { id = id, key = 9, mine = mine, isOut = isOut, cell = cell, fromX = from.X, fromZ = from.Y, so = Time.time - began } });
            Vector3? was = null;
            var feet = walker.Feet;
            int shots = 0;
            for (; Time.time - began < way.Takes; was = walker.Eyes.transform.position)
            {
                float so = Time.time - began;
                // And for a while, the server has nothing to say.
                if (Time.time > next && (so < way.Takes / 3 || so > way.Takes / 3 + 4.5f))
                {
                    Told(true);
                    next = Time.time + 0.15f;
                }
                float ran = Time.deltaTime; // which is what they see of it after the next frame's begun, and that one can be a lot shorter than one with a picture in it
                people.Escorts.Run(ran);
                street.Station.LetsBy = people.Escorts.Opens;
                Say("Cell", cellNow);
                hands.Now.Use = true; // the way to skip anything
                hands.Now.Move.Direction = Vector2.up;
                yield return null;
                if (so < 0.5f) continue;
                Assert.IsTrue(walker.IsWalked && walker.LockedUp, $"they were let go of after {so:0.0} of {way.Takes:0.0} seconds");
                Assert.IsNull(walker.InCell, "they're in the cell already");
                var went = Vector3.ProjectOnPlane(walker.Feet - feet, Vector3.up);
                feet = walker.Feet;
                if (so > (isOut ? JailWalk.Comes : 0) + 1 && went.magnitude > 0.02f)
                    Assert.Less(Vector3.Angle(went, Vector3.ProjectOnPlane(walker.Eyes.transform.forward, Vector3.up)), 50, $"they aren't facing the way they're going after {so:0.0} of {way.Takes:0.0} seconds");
                Assert.IsNull(walker.Prompt, "there's something to press");
                var cop = people.GetComponentsInChildren<RobberBody>().Single(b => b.name == "Jail escort"); // only counts anybody who can be seen
                if (so > way.Takes / 3 && so < way.Takes - 2) Assert.Less(Vector3.Distance(cop.transform.position, walker.Feet), 3.5f, "the cop's left them behind");
                if (so > 1.5f && was is { } before && Vector3.Distance(before, walker.Eyes.transform.position) is var moved && moved / Mathf.Max(ran, 0.02f) > worst)
                    (worst, where) = (moved / Mathf.Max(ran, 0.02f), $"{moved:0.00} meters, {so:0.00} of {way.Takes:0.0} seconds in, over {ran:0.000} seconds, with {Time.deltaTime:0.000} for the frame after, and {shots} pictures taken");
                if (so < way.Takes * (shots + 1) / 5) continue;
                Shoot(walker.Eyes, $"jail-walk-{(isOut ? "out" : "in")}-{++shots}");
            }
            Assert.Less(worst, 9, $"the view jumped: {where}");
            Debug.Log($"The fastest the view went on the way {(isOut ? "out" : "in")}: {worst:0.0} m/s, {where}");
            var eyes = walker.Eyes.transform.position;
            Told(false);
            Say("Cell", isOut ? null : cellNow);
            hands.Now.Use = false;
            hands.Now.Move.Direction = Vector2.zero;
            yield return null;
            yield return null;
            Assert.IsFalse(walker.IsWalked);
            Assert.Less(Vector3.Distance(eyes, walker.Eyes.transform.position), 0.4f, "a blink at the end of it");
        }

        yield return Walked(JailWalk.FromCar(new JailRide(new System.Numerics.Vector2(walker.Feet.x, walker.Feet.z))), false);
        Assert.IsNotNull(walker.InCell, "they never got to the cell");
        Assert.IsTrue(Jail.IsInCell(cell, new System.Numerics.Vector2(walker.Feet.x, walker.Feet.z)), "they're somewhere else");
        yield return new WaitForSeconds(1);
        yield return Walked(new System.Numerics.Vector2(walker.Feet.x, walker.Feet.z), true);
        Assert.IsFalse(walker.LockedUp, "they're still locked up");
        Assert.Less(Vector2.Distance(new Vector2(walker.Feet.x, walker.Feet.z), new Vector2(Jail.WayOut.X, Jail.WayOut.Y)), 0.5f, "they aren't at the front door");
        hands.Now.Move.Direction = Vector2.up;
        var stood = walker.Feet;
        yield return new WaitForSeconds(1);
        Assert.Greater(Vector3.Distance(stood, walker.Feet), 0.5f, "they can't walk away");
    }

    /// <summary>The same walk, for somebody who's only there to see it: another player, in cuffs, with a cop, and through the gates. (docs/plan-seamless.md, step 4)</summary>
    [UnityTest, Timeout(200000)]
    public IEnumerator YouSeeSomebodyElseWalkedInCuffs()
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var hands = new Hands();
        yield return OnTheStreet(hands, l => l.House.Business == null && JailRide.Needed(new System.Numerics.Vector2(l.At.x, l.At.z)), vanOutside: true);
        var (street, walker) = (_game.Street, _game.Walker);
        // There's no server, so this is what it would have said. It never gets around to asking.
        var people = Passersby.Open(street, null);
        typeof(Passersby).GetField("_wait", hidden).SetValue(people, float.MaxValue);
        var hear = typeof(Passersby).GetMethod("Hear", hidden, null, new[] { typeof(Passersby.Spot) }, null);
        const int cell = 1, key = 9;
        int gate = Jail.Building.GateAt(Jail.CellGate(cell));
        var stood = walker.Feet;

        IEnumerator Watched(int id, System.Numerics.Vector2 from, bool isOut)
        {
            var way = new JailWalk(from, cell, 0, isOut);
            // A slow frame, like one with a picture in it, only counts for as much as it does on the street.
            float so = 0, next = 0;
            double began = Time.unscaledTimeAsDouble;
            void Told()
            {
                var (at, yaw) = way.At(so);
                var (along, left) = Road.From(at.X, at.Y);
                hear.Invoke(people, new object[] { new Passersby.Spot { key = key, how = "foot", time = began + so, x = along, y = 0.03f, z = left, yaw = yaw, outfit = isOut ? "" : Outfits.Inmate(null) } });
                people.Escorts.Hear(new[] { new OnlineHouse.WalkText { id = id, key = key, isOut = isOut, cell = cell, fromX = from.X, fromZ = from.Y, so = so } });
            }
            Vector3? was = null;
            int shots = 0;
            bool opened = false;
            while (so < way.Takes + 1)
            {
                if (so >= next)
                {
                    Told();
                    next = so + 0.15f;
                }
                yield return null; // everybody's been drawn by the time this carries on
                float took = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                so += took;
                if (so < 0.5f) continue;
                Assert.IsFalse(walker.IsWalked || walker.LockedUp, "it's happening to whoever's watching");
                var them = people.BodyOf(key);
                Assert.IsNotNull(them, $"nobody can see them after {so:0.0} of {way.Takes:0.0} seconds");
                var cop = people.GetComponentsInChildren<RobberBody>().Single(b => b.name == "Jail escort"); // only counts anybody who can be seen
                var feet = them.transform.position;
                // At the end of it, they're where the server says again, and that's the same place.
                if (was is { } before) Assert.Less(Vector3.Distance(before, feet), 0.4f + 6 * took, $"they jumped after {so:0.0} of {way.Takes:0.0} seconds");
                was = feet;
                if (so > way.Takes - 0.5f) continue;
                Assert.AreEqual(isOut ? null : "cuffed_walk", them.Doing);
                if (so > way.Takes / 3 && so < way.Takes - 2) Assert.Less(Vector3.Distance(cop.transform.position, feet), 3.5f, "the cop's left them behind");
                if (way.Opens(gate, so)) opened |= street.Station.LetsBy != null && street.Station.LetsBy(gate);
                if (so < way.Takes * (shots + 1) / 5) continue;
                // From in front of the two of them, looking back.
                var eyes = walker.Eyes.transform;
                var (wasAt, wasTurned) = (eyes.position, eyes.rotation);
                eyes.position = feet + Vector3.up * 1.7f + them.transform.forward * 3.2f;
                eyes.LookAt((feet + cop.transform.position) / 2 + Vector3.up * 1.1f);
                Shoot(walker.Eyes, $"jail-watch-{(isOut ? "out" : "in")}-{++shots}");
                eyes.SetPositionAndRotation(wasAt, wasTurned);
            }
            Assert.IsTrue(opened, "the cell's gate never opened for them");
        }

        yield return Watched(1, JailWalk.FromCar(new JailRide(new System.Numerics.Vector2(walker.Feet.x, walker.Feet.z))), false);
        yield return Watched(2, Jail.InCell(cell, 0), true);
        Assert.Less(Vector3.Distance(stood, walker.Feet), 0.2f, "whoever's watching was moved");
    }

    /// <summary>A handle takes a moment to turn, however quick the answer, and nobody's frozen while it does. (docs/plan-one-body.md, step 3d)</summary>
    [UnityTest, Timeout(100000)]
    public IEnumerator ADoorsHandleTurnsBeforeItOpens()
    {
        var hands = new Hands();
        yield return OnTheStreet(hands, l => l.House.Business == null, vanOutside: true);
        hands.Now.Move.Direction = Vector2.up;
        yield return Until(() => !_game.Walker || _game.Walker.Prompt == "Open", 10);
        Assert.IsTrue(_game.Walker, "they never got to the door");
        hands.Now.Move.Direction = Vector2.left;
        hands.Now.Use = true;
        yield return Until(() => _game.Player || _game.Walker.Door != null, 2);
        Assert.IsTrue(_game.Walker && _game.Walker.Door != null, "nobody took hold of the handle");
        hands.Now.Use = false;
        var (from, began, turned) = (_game.Walker.Feet, Time.time, 0f);
        bool shot = false;
        yield return Until(() =>
        {
            if (_game.Walker && _game.Walker.Door is { } door)
            {
                Assert.GreaterOrEqual(door.Handle, turned - 0.001f, "it turned back");
                turned = door.Handle;
                if (!shot && turned > 0.6f)
                {
                    Shoot(_game.Walker.Eyes, "door-handle");
                    shot = true;
                }
            }
            return _game.Player;
        }, 10);
        Assert.IsTrue(_game.Player, "it never opened");
        Assert.Greater(turned, 0.6f, "it opened before the handle turned");
        Assert.GreaterOrEqual(Time.time - began, Doorway.TurnTakes - 0.05f, "it opened at once");
        Assert.Greater(Vector3.Distance(from, _game.Player.transform.position), 0.3f, "they were held still");
        hands.Now.Move.Direction = Vector2.zero;
    }

    /// <summary>In a shop or at home, the street's still going on out there: your van where you left it, and whoever's sitting across the road.</summary>
    [UnityTest, Timeout(100000)]
    public IEnumerator TheStreetIsStillThereFromInside([Values(true, false)] bool shop)
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var hands = new Hands();
        yield return OnTheStreet(hands, l => !shop || l.House.Business?.IsOpenAt(12) == true, vanOutside: false, mine: shop ? null : StandIns.For(4));
        var street = _game.Street;
        List<Transform> Vans() => Object.FindObjectsByType<Transform>().Where(t => t.name == StreetPlayer.Yours).ToList();
        int Cops() => street.Life.Patrols.Parked.Count(o => ((IDictionary)typeof(StreetLife).GetField("_cars", hidden).GetValue(street.Life)).Contains(o.Id));
        street.Life.Park(new[] { street.NumberOf(_lot) });
        yield return new WaitForSeconds(0.3f);
        Assert.AreEqual(1, Cops(), "nobody's parked out there to begin with");
        Assert.AreEqual(1, Vans().Count);
        var parked = street.transform.InverseTransformPoint(Vans()[0].position);

        hands.Now.Move.Direction = Vector2.up;
        yield return Until(() => !_game.Walker || _game.Walker.Prompt == "Open", 10);
        hands.Now.Use = _game.Walker;
        yield return Until(() => _game.Player && _game.BreakIn.House.IsInside(_game.Player.Spot), 15);
        hands.Now = default;
        Assert.IsTrue(_game.Player && _game.BreakIn.House.IsInside(_game.Player.Spot), "never got in");
        Assert.AreEqual(shop, _game.BreakIn.Shopping);
        yield return new WaitForSeconds(0.3f);
        Assert.AreEqual(1, Cops(), "the police went when they stepped inside");
        Assert.AreEqual(1, Vans().Count, "vans out there from inside");
        Assert.Less(Vector3.Distance(parked, street.transform.InverseTransformPoint(Vans()[0].position)), 0.05f, "the van moved");

        hands.Now.Move.Direction = Vector2.down;
        yield return Until(() => _game.Walker, 12);
        hands.Now = default;
        Assert.IsTrue(_game.Walker, "couldn't walk out again");
        yield return new WaitForSeconds(0.3f);
        Assert.AreEqual(1, Cops());
        Assert.AreEqual(1, Vans().Count, "vans after coming out");
        Assert.Less(Vector3.Distance(parked, street.transform.InverseTransformPoint(Vans()[0].position)), 0.05f, "the van moved on the way out");
    }

    /// <summary>The place they're standing outside of changes. It stays up until the new one's ready, and going in first still works.</summary>
    [UnityTest, Timeout(60000)]
    public IEnumerator AHouseThatChangesInFrontOfYouDoesntStopTheGame()
    {
        yield return OnTheStreet(new Hands(), l => l.House.Business == null, vanOutside: false);
        var street = _game.Street;
        yield return Until(() => street.IsUpWithin(60), 20);
        yield return new WaitForSeconds(1);
        _lot.Neighbor = new OnlineHouse.Neighbor { Look = 1 };
        (_lot.Look, _lot.NewestLook) = (1, 2);
        Assert.AreSame(_lot, street.OutOfDate);
        var police = SharedPolice.For(street);
        void Parked() => police.Hear(new[] { new OnlineHouse.PoliceText { lot = street.NumberOf(_lot), sirens = -1, cops = new[] { new OnlineHouse.CopText { x = 7, z = -2 } } } });
        Parked();
        GameObject Car() => _lot.View.GetComponentsInChildren<Transform>().Select(t => t.gameObject).FirstOrDefault(g => g.name == "Police car (shared)");
        var car = Car();
        Assert.IsNotNull(car, "there's no police car out front");

        string other = HouseFile.Write(StandIns.For(street.NumberOf(_lot) + 7));
        HouseLayout next = HouseFile.Read(other), last = HouseFile.Read(other);
        var (was, from) = (_lot.View, _game.Walker.transform.position);
        yield return null;
        yield return null;
        float worst = 0;
        int frames = 0;
        street.Renew(_lot, next, 2);
        Assert.IsNull(street.OutOfDate, "it'd be fetched again while it's going up");
        for (float end = Time.realtimeSinceStartup + 15; _lot.House != next && Time.realtimeSinceStartup < end; frames++)
        {
            Assert.IsTrue(was && _lot.View == was, "the old one went before the new one was ready");
            yield return null;
            worst = Mathf.Max(worst, Time.unscaledDeltaTime);
        }
        yield return null;
        worst = Mathf.Max(worst, Time.unscaledDeltaTime);
        Debug.Log($"changed house: {worst * 1000:0} ms for the slowest frame, over {frames} frames");
        Assert.AreSame(next, _lot.House, "it never changed");
        Assert.IsTrue(_lot.View && _lot.View != was && !was, "the old one's still there");
        Assert.AreEqual(2, _lot.Look);
        Assert.IsNull(street.OutOfDate);
        Assert.Greater(frames, 2, "it went up all at once");
        Assert.AreSame(car, Car(), "the police car went with the old house");
        Assert.Less(Vector3.Distance(from, _game.Walker.transform.position), 1, "they were moved");

        // The same thing all in one go, to compare it with.
        yield return new WaitForSeconds(0.5f);
        street.Rebuild(_lot);
        yield return null;
        Debug.Log($"changed house, all at once: {Time.unscaledDeltaTime * 1000:0} ms");

        // Somebody on their way in calls it off, and it's still out of date once they're done.
        yield return new WaitForSeconds(0.5f);
        _lot.NewestLook = 3;
        street.Renew(_lot, last, 3);
        yield return null;
        var goingIn = street.Swap(_lot, next);
        Assert.IsNull(street.OutOfDate, "it'd be rebuilt under somebody on their way in");
        yield return Until(() => goingIn.IsCompleted, 15);
        Assert.IsTrue(goingIn.IsCompleted && goingIn.Result, "they never got in");
        Assert.AreSame(next, _lot.House);
        Assert.AreSame(_lot, street.OutOfDate, "nobody would ever fetch the newest one");
    }

    /// <summary>
    /// A pretend server lets a burglar in while they're walking around at home. Nothing on the screen may say so: no freeze, no jump,
    /// and the server hears every step from where it was told they were.
    /// </summary>
    [UnityTest, Timeout(100000)]
    public IEnumerator SomebodyBreakingInWhileYoureHomeDoesntShow([Values(1, 2, 3, 4)] int time) // it depends on when each frame lands
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var free = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        free.Start();
        int port = ((System.Net.IPEndPoint)free.LocalEndpoint).Port;
        free.Stop();
        using var server = new System.Net.HttpListener();
        server.Prefixes.Add($"http://localhost:{port}/");
        server.Start();
        var asked = new System.Collections.Concurrent.ConcurrentQueue<(string what, string said)>();
        Referee referee = null; // made beforehand, so that making it doesn't count as a slow frame
        string house = null;
        double heard = 0, came = 0, waited = 0;
        float first = 0; // seconds of steps in the first thing their game says
        var clock = System.Diagnostics.Stopwatch.StartNew();
        async void Serve()
        {
            while (server.IsListening)
            {
                System.Net.HttpListenerContext one;
                try
                {
                    one = await server.GetContextAsync();
                }
                catch (System.Exception)
                {
                    return; // it's over
                }
                if (!server.IsListening) return; // that was somebody hanging up as it closed
                string path = one.Request.Url.AbsolutePath, said = new System.IO.StreamReader(one.Request.InputStream).ReadToEnd(), say = null;
                asked.Enqueue((one.Request.HttpMethod + " " + path, said));
                double now = clock.Elapsed.TotalSeconds;
                if (path == "/walkin" && one.Request.HttpMethod == "POST")
                {
                    float At(string name) => float.Parse(one.Request.QueryString[name], System.Globalization.CultureInfo.InvariantCulture);
                    string state = referee.WalkIn(new System.Numerics.Vector3(At("x"), At("y"), At("z")), At("yaw"));
                    heard = came = now;
                    say = JsonUtility.ToJson(new WalkedIn { house = house, state = state, outfit = "male_dad", hour = 12 });
                }
                else if (path == "/walkin/say")
                {
                    var report = JsonUtility.FromJson<Said>(said);
                    string reply = referee.HearOwner(report.text, (float)(now - heard), out _);
                    heard = now;
                    float told = report.text.Split('\n').Where(l => l.StartsWith("move ")).Sum(l => float.Parse(l.Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture));
                    if (report.number == 1) (first, waited) = (told, now - came);
                    if (reply.StartsWith("back"))
                    {
                        _putBack++;
                        Debug.Log($"put back: report {report.number} had {told:0.00} s of steps, {now - came:0.00} s after they came, and the server has them at {referee.Job.Other.Position}\n{report.text}");
                    }
                    say = JsonUtility.ToJson(new Replied { reply = reply });
                }
                if (!server.IsListening) return;
                byte[] bytes = System.Text.Encoding.UTF8.GetBytes(say ?? "{}");
                one.Response.StatusCode = say == null ? 500 : 200;
                one.Response.OutputStream.Write(bytes, 0, bytes.Length);
                one.Response.Close();
            }
        }

        _putBack = 0;
        var hands = new Hands();
        yield return OnTheStreet(hands, l => true, vanOutside: false, mine: StandIns.For(4));
        hands.Now.Move.Direction = Vector2.up;
        yield return Until(() => !_game.Walker || _game.Walker.Prompt != null, 10);
        hands.Now.Use = true;
        yield return Until(() => _game.Player && _game.BreakIn.House.IsInside(_game.Player.Spot), 15);
        hands.Now.Use = false;
        Assert.IsTrue(_game.Player && _game.BreakIn.Living, "they never got home");
        yield return new WaitForSeconds(0.5f); // away from the door
        hands.Now.Move.Direction = Vector2.zero;
        yield return new WaitForSeconds(1);

        house = HouseFile.Write(_game.BreakIn.House);
        referee = new Referee(HouseFile.Read(house), false, 12);
        Serve();
        var home = new OnlineHouse(new Online(new Servers.Entry { KnownAs = "a check", Address = $"http://localhost:{port}" }));
        typeof(OnlineHouse).GetProperty("House").SetValue(home, _game.BreakIn.House);
        typeof(Prototype).GetField("_home", hidden).SetValue(_game, home);
        var (living, was, yaw) = (_game.BreakIn, _game.Player.transform.position, _game.Player.Yaw);
        float worst = 0, jump = 0;
        hands.Now.Move.Direction = Vector2.down; // on their feet while it happens
        typeof(Prototype).GetMethod("LetThemIn", hidden).Invoke(_game, null);
        bool swapped = false;
        for (float end = Time.realtimeSinceStartup + 12, after = float.MaxValue; Time.realtimeSinceStartup < Mathf.Min(end, after);)
        {
            yield return null;
            if (!_game.Player) continue;
            worst = Mathf.Max(worst, Time.unscaledDeltaTime);
            var at = _game.Player.transform.position;
            jump = Mathf.Max(jump, Vector3.Distance(was, at) - 7 * Mathf.Max(Time.deltaTime, Time.unscaledDeltaTime));
            was = at;
            if (Time.realtimeSinceStartup > end - 11.6f) hands.Now.Move.Direction = Vector2.zero;
            if (swapped || _game.BreakIn == living) continue;
            swapped = true;
            after = Time.realtimeSinceStartup + 2;
        }
        Debug.Log($"broken in on: {worst * 1000:0} ms for the slowest frame, {jump:0.00} m further than anybody walks in one, put back {_putBack} times, {first:0.00} s of steps in the first {waited:0.00}");
        typeof(Prototype).GetField("_home", hidden).SetValue(_game, null);
        Assert.IsTrue(swapped, "the burglar never came: " + string.Join(", ", asked.Select(a => a.what)));
        Assert.IsTrue(_game.BreakIn.Visiting, "they aren't in it with them");
        Assert.Less(jump, 0.3f, "they were moved");
        Assert.Greater(first, waited * 0.6f, "the steps they took while the house went up never got there");
        Assert.AreEqual(0, _putBack, "the server didn't believe where they'd walked");
        Assert.Less(Mathf.Abs(Mathf.DeltaAngle(yaw, _game.Player.Yaw)), 1, "they were turned around");
        Assert.IsTrue(asked.Any(a => a.what == "POST /walkin/say" && a.said.Contains("move ")), "the server never heard a step");
        server.Stop();
    }

    int _putBack;

    [System.Serializable] sealed class WalkedIn { public string house, state, outfit, company; public float hour; public bool disarmed; }
    [System.Serializable] sealed class Said { public int number; public string text; }
    [System.Serializable] sealed class Replied { public string reply; }

    /// <summary>A pretend server has somebody walk past the house. They're on the menu's street, and nothing's asked but who's going by.</summary>
    [UnityTest, Timeout(60000)]
    public IEnumerator PeopleGoByBehindTheMenu()
    {
        var free = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        free.Start();
        int port = ((System.Net.IPEndPoint)free.LocalEndpoint).Port;
        free.Stop();
        using var server = new System.Net.HttpListener();
        server.Prefixes.Add($"http://localhost:{port}/");
        server.Start();
        var asked = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var started = System.Diagnostics.Stopwatch.StartNew();
        float along = 0, left = 0;
        bool broken = false;
        async void Serve()
        {
            while (server.IsListening)
            {
                System.Net.HttpListenerContext one;
                try
                {
                    one = await server.GetContextAsync();
                }
                catch (System.Exception)
                {
                    return; // it's over
                }
                asked.Enqueue(one.Request.HttpMethod + " " + one.Request.RawUrl);
                double now = started.Elapsed.TotalSeconds;
                string say = System.FormattableString.Invariant($"{{\"others\":[{{\"key\":7,\"name\":null,\"mate\":false,\"how\":\"foot\",\"time\":{now + 100},\"x\":{along + now % 8 - 4},\"y\":0,\"z\":{left},\"yaw\":90,\"flags\":{(int)Toolbelt.Find(Toolbelt.Can).Flag},\"outfit\":\"male_dad\",\"van\":\"van_skin_dave_and_son\",\"vanX\":{along + 60},\"vanZ\":0,\"vanYaw\":0,\"can\":13}}]}}");
                byte[] bytes = System.Text.Encoding.UTF8.GetBytes(broken ? "oops" : say);
                one.Response.StatusCode = broken ? 500 : 200;
                one.Response.OutputStream.Write(bytes, 0, bytes.Length);
                one.Response.Close();
            }
        }

        var eyes = new GameObject("Eyes").AddComponent<Camera>();
        _made.Add(eyes.gameObject);
        var moon = new GameObject("Moon").AddComponent<Light>();
        moon.type = LightType.Directional;
        _made.Add(moon.gameObject);
        var ahead = Enumerable.Range(0, 2000).Select(i => System.TimeSpan.FromMinutes(i)).First(a => Mathf.Abs(TownClock.HourAt(System.DateTime.UtcNow + a) - 12) < 0.5f);
        var menu = MenuStreet.Behind(eyes, moon);
        menu.Show(new HouseLayout(), null, ahead, Outfits.Van(null), new Online(new Servers.Entry { KnownAs = "a check", Address = $"http://localhost:{port}" }));
        yield return Until(() => Object.FindAnyObjectByType<Neighborhood>(), 10);
        var street = Object.FindAnyObjectByType<Neighborhood>();
        Assert.IsTrue(street, "there's no street");
        // On the near sidewalk, in front of whatever the menu's looking at.
        yield return null;
        var front = eyes.transform.position + Vector3.ProjectOnPlane(eyes.transform.forward, Vector3.up).normalized * 9;
        (along, left) = Road.From(front.x, front.z);
        Serve();
        yield return Until(() => menu.Shown >= 1, 20);
        Assert.AreEqual(1, menu.Shown, "it never faded in");
        var others = Object.FindAnyObjectByType<Passersby>();
        Assert.IsTrue(others, "nobody's looking for anybody");
        RobberBody Body() => others.GetComponentsInChildren<RobberBody>().FirstOrDefault(b => b.gameObject.activeInHierarchy);
        yield return Until(() => Body(), 10);
        var body = Body();
        Assert.IsTrue(body, "nobody went by");
        Assert.Less(Vector3.ProjectOnPlane(body.transform.position - front, Vector3.up).magnitude, 6, "they aren't where the server said");
        Assert.AreEqual("green", body.CanColor);
        var was = body.transform.position;
        float jump = 0, went = 0;
        for (float end = Time.realtimeSinceStartup + 5; Time.realtimeSinceStartup < end;)
        {
            yield return null;
            float step = Vector3.Distance(was, body.transform.position);
            if (step < 4) jump = Mathf.Max(jump, step / Mathf.Max(Time.unscaledDeltaTime, 0.001f)); // unless it's them starting over
            went += step;
            was = body.transform.position;
        }
        Debug.Log($"menu: they went {went:0.0} m in 5 s, {jump:0.0} m/s at the fastest, asked {asked.Count} times");
        Assert.Greater(went, 2, "they're standing still");
        Shoot(eyes, "menu-passerby");
        var can = body.GetComponentsInChildren<Renderer>().FirstOrDefault(r => r.enabled && r.GetComponentsInParent<Transform>().Any(t => t.name.StartsWith("spray_can_green")));
        Assert.IsTrue(can, "the can isn't in their hand, or it's the wrong color");
        var closer = new GameObject("Closer").AddComponent<Camera>();
        _made.Add(closer.gameObject);
        (closer.fieldOfView, closer.nearClipPlane) = (45, 0.05f);
        var middle = body.transform.position + Vector3.up;
        closer.transform.position = middle + Vector3.ProjectOnPlane(can.bounds.center - middle, Vector3.up).normalized * 2.2f + Vector3.up * 0.3f;
        closer.transform.LookAt(middle);
        Shoot(closer, "menu-can");
        broken = true; // the street carries on without them
        yield return new WaitForSecondsRealtime(8);
        Assert.IsTrue(Body(), "they vanished in a hiccup");
        yield return Until(() => !Body(), 15);
        Assert.IsFalse(Body(), "they're still there after the server went away");
        Assert.AreEqual(1, menu.Shown);
        Assert.That(asked, Is.All.EqualTo("GET /street/passing").Or.EqualTo("GET /hello")); // the second is whether it's back yet
        server.Stop();
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator EveryAnimalIsThereAndMoves()
    {
        var yard = new GameObject("Yard").transform;
        _made.Add(yard.gameObject);
        var pets = Enumerable.Range(0, 7).SelectMany(i => new[] { Pets.CatBed, Pets.Stand, Pets.Cage, Pets.Tank }.Select(id => Pets.CoatOf(new FurnitureDef { Id = id, Position = new System.Numerics.Vector3(i / 2f, 0, 0) })));
        var coats = Wildlife.AllCoats.Concat(pets).Distinct().ToList();
        foreach (string coat in coats)
        {
            var one = CritterBody.Make(coat, yard);
            Assert.IsNotNull(one, coat + " has no model");
            Assert.IsTrue(ModelSet.Current.Skins.Any(s => s && s.name == coat), coat + " has no coat");
            var before = one.GetComponentsInChildren<Transform>().Select(t => t.localRotation).ToArray();
            foreach (string clip in new[] { "idle", "walk", "run", "eat" })
            {
                Assert.IsTrue(one.Can(clip), coat + " can't " + clip + ", only " + string.Join(", ", one.Clips));
                one.Show(clip, 0.1f);
            }
            yield return null;
            one.Show("run", 0.11f);
            Assert.IsTrue(one.GetComponentsInChildren<Transform>().Where((t, i) => Quaternion.Angle(t.localRotation, before[i]) > 1).Any(), coat + " doesn't move");
            Object.Destroy(one.gameObject);
        }
        Debug.Log("Animals: " + coats.Count + " coats");
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator TheStreetHasGrassAndAnimalsOnIt()
    {
        var hands = new Hands();
        yield return OnTheStreet(hands, l => l.House.Business == null, vanOutside: true);
        hands.Now.Turn = new Vector2(1.2f, 0);
        var seen = new HashSet<string>();
        for (float end = Time.realtimeSinceStartup + 14; Time.realtimeSinceStartup < end;)
        {
            yield return null;
            seen.UnionWith(_game.Street.Wildlife.About);
        }
        hands.Now.Turn = Vector2.zero;
        Assert.Greater(_game.Street.Meadow.Triangles, 10000, "no grass");
        Assert.Greater(seen.Count, 1, "no animals");
        Debug.Log($"Grass: {_game.Street.Meadow.Triangles} triangles. Animals: {string.Join(", ", seen)}");
        foreach (var lot in _game.Street.Lots.Take(6))
            for (int x = -3; x < 19; x++)
                for (int z = -3; z < 19; z++)
                    if (lot.House.Rooms.Contains(new Tile(x, z)))
                        Assert.AreEqual(Cover.Building, _game.Street.CoverAt(lot.ToStreet(new Vector3(x + 0.5f, 0, z + 0.5f))), "grass indoors");

        // A look around: the front yard, the park, and the woods, by day and at night.
        var eyes = new GameObject("Eyes").AddComponent<Camera>();
        _made.Add(eyes.gameObject);
        (eyes.fieldOfView, eyes.nearClipPlane) = (70, 0.05f);
        var (west, south, east, north) = Road.Middle(0);
        var nobody = new List<Vector3>();
        foreach (var (name, hour, from, to) in new[]
        {
            ("yard", 12f, _lot.ToStreet(new Vector3(-1, 1.6f, -2.5f)), _lot.ToStreet(new Vector3(9, 0.3f, 1))), ("park", 12, new Vector3((west + east) / 2 - 6, 1.6f, (south + north) / 2 - 9), new Vector3((west + east) / 2 - 12, 0.6f, (south + north) / 2 - 2)),
            ("woods", 12, new Vector3(west + 4, 1.6f, south + 4), new Vector3(west + 12, 0.3f, south + 12)), ("yard-night", 23, _lot.ToStreet(new Vector3(-1, 1.6f, -2.5f)), _lot.ToStreet(new Vector3(9, 0.3f, 1))),
        })
        {
            _game.FixedHour = hour;
            eyes.transform.SetPositionAndRotation(from, Quaternion.LookRotation(to - from));
            for (int i = 0; i < 40; i++)
            {
                yield return null;
                _game.Street.Meadow.Run(eyes, nobody);
            }
            Debug.Log($"{name}: {_game.Street.Meadow.Triangles} triangles");
            Shoot(eyes, "wild-" + name);
            yield return Cost(eyes, name, nobody);
        }

        // One of each, lined up on the road.
        var row = _lot.ToStreet(new Vector3(0, 0, -7));
        var across = (_lot.ToStreet(new Vector3(1, 0, -7)) - row).normalized;
        _game.FixedHour = 12;
        int n = 0;
        foreach (string coat in new[] { "cat_orange", "rabbit_cottontail", "squirrel_grey", "chipmunk_brown", "raccoon_grey", "opossum_grey", "skunk_striped", "groundhog_brown", "rat_brown", "parrot_scarlet", "songbird_cardinal", "crow_black", "pigeon_grey", "chicken_white", "toad_green", "turtle_box", "snake_rattlesnake" })
        {
            var one = CritterBody.Make(coat, _game.Street.transform);
            _made.Add(one.gameObject);
            one.transform.localPosition = row + across * (n++ * 0.5f);
            one.transform.localRotation = Quaternion.LookRotation(_lot.ToStreet(Vector3.back) - _lot.ToStreet(Vector3.zero));
            one.Show(coat.StartsWith("parrot") ? "idle_floor" : "idle", 0.5f);
        }
        eyes.transform.position = row + across * 4 + (_lot.ToStreet(Vector3.back) - _lot.ToStreet(Vector3.zero)) * 3.2f + Vector3.up * 0.9f;
        eyes.transform.LookAt(row + across * 4 + Vector3.up * 0.15f);
        yield return null;
        _game.Street.Meadow.Run(eyes, nobody);
        Shoot(eyes, "wild-row");
    }

    /// <summary>How long a picture takes with the grass and without it, waiting for the graphics card each time.</summary>
    IEnumerator Cost(Camera eyes, string name, List<Vector3> nobody)
    {
        var target = new RenderTexture(1920, 1080, 24);
        var one = new Texture2D(1, 1, TextureFormat.RGB24, false);
        eyes.targetTexture = target;
        var took = new[] { new List<double>(), new List<double>() };
        double asked = 0;
        for (int i = 0; i < 60; i++)
        {
            yield return null;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            if (i % 2 == 0) _game.Street.Meadow.Run(eyes, nobody);
            if (i % 2 == 0) asked += watch.Elapsed.TotalMilliseconds / 30;
            eyes.Render();
            RenderTexture.active = target;
            one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
            took[i % 2].Add(watch.Elapsed.TotalMilliseconds);
        }
        (eyes.targetTexture, RenderTexture.active) = (null, null);
        Object.Destroy(target);
        double Middle(List<double> all) => all.OrderBy(t => t).ElementAt(all.Count / 2);
        Debug.Log($"cost-{name}: {Middle(took[0]):0.00} ms with grass, {Middle(took[1]):0.00} without, {asked:0.00} of it asking");
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator PetsComeWithTheirHomes()
    {
        var hands = new Hands();
        yield return OnTheStreet(hands, l => l.House.Business == null, vanOutside: true);
        _game.enabled = false; // or it says whoever's looking is still out there
        var house = new HouseLayout();
        int x = 0;
        for (int i = 0; i < 9; i++) for (int j = 0; j < 4; j++) house.Floors.Add(new Tile(3 + i, 4 + j));
        foreach (string id in new[] { Pets.CatBed, Pets.CatTree, Pets.Stand, Pets.Cage, Pets.Tank, "scratching_post", "litter_box", "pet_bowl" })
        {
            var kind = Catalog.Find(id);
            Assert.IsTrue(ModelSet.Current.Find(id), id + " has no model");
            house.Furniture.Add(new FurnitureDef { Id = id, Name = kind.Name, Model = kind.Model, Box = kind.Box, Position = new System.Numerics.Vector3(3.6f + x++ * 1.05f, 0, 6), Yaw = 180 });
        }
        var view = HouseView.Build(new BreakIn(house), onStreet: true);
        _made.Add(view.gameObject);
        view.transform.position = new Vector3(0, 60, 0);
        var eyes = new GameObject("Eyes").AddComponent<Camera>();
        _made.Add(eyes.gameObject);
        eyes.transform.position = new Vector3(6.9f, 61.6f, 2.2f);
        eyes.transform.LookAt(new Vector3(6.9f, 60.5f, 6));
        _made.Add(new GameObject("Lamp"));
        var lamp = _made.Last().AddComponent<Light>();
        (lamp.type, lamp.range, lamp.intensity) = (LightType.Point, 14, 14);
        lamp.transform.position = new Vector3(6.9f, 62.5f, 3);
        for (int i = 0; i < 30; i++)
        {
            yield return null;
            HousePet.LookFrom(eyes.transform.position, false, false, System.DateTime.UtcNow);
        }
        Assert.AreEqual(5, view.GetComponentsInChildren<CritterBody>().Length, "somebody's missing");
        Shoot(eyes, "wild-pets");
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator YouCanPetTheirDog()
    {
        var hands = new Hands();
        yield return OnTheStreet(hands, l => l.House.Business == null && l.House.DogHome != null, vanOutside: true);
        hands.Now.Move.Direction = Vector2.up;
        yield return Until(() => !_game.Walker || _game.Walker.Prompt == "Open", 10);
        hands.Now.Move.Direction = Vector2.zero;
        hands.Now.Use = true;
        yield return Until(() => _game.Player && _game.BreakIn.StateOf(EntityKind.Door, _door) != 0, 10);
        Assert.IsTrue(_game.Player, "the job never started");
        hands.Now.Use = false;
        yield return new WaitForSeconds(0.5f);
        // The dog comes to them, in a good mood.
        var job = _game.BreakIn;
        var me = _game.Player.transform;
        var at = me.position - me.forward * 1.1f;
        job.HearDog(BreakIn.DogMind.Greet, new EntityState { Position = _lot.Frame.InHouse(at), Yaw = _lot.Frame.HouseYaw(me.eulerAngles.y), State = (int)DogMode.Sitting }, _lot.Frame.InHouse(at));
        var eyes = _game.Player.Eyes.transform;
        for (int i = 0; i < 400 && !(_game.Player.Prompt ?? "").StartsWith("Pet "); i++)
        {
            var way = _lot.Frame.InWorld(job.Dog.Position) + Vector3.up * 0.35f - eyes.position;
            var to = Quaternion.LookRotation(way).eulerAngles;
            hands.Now.Turn = new Vector2(Mathf.Clamp(Mathf.DeltaAngle(eyes.eulerAngles.y, to.y), -6, 6), (i < 200 ? -1 : 1) * Mathf.Clamp(Mathf.DeltaAngle(eyes.eulerAngles.x, to.x), -6, 6));
            yield return null;
        }
        hands.Now.Turn = Vector2.zero;
        StringAssert.StartsWith("Pet ", _game.Player.Prompt ?? $"nothing, dog {job.DogThinks} at {job.Dog.Position}, me {me.position}");
        hands.Now.Use = true;
        yield return Until(() => job.DogThinks == BreakIn.DogMind.Pet, 2);
        hands.Now.Use = false;
        Assert.AreEqual(BreakIn.DogMind.Pet, job.DogThinks, "it wasn't petted");
        yield return new WaitForSeconds(0.6f);
        Shoot(_game.Player.Eyes, "pet-dog");
        yield return new WaitForSeconds(0.5f);
        Shoot(_game.Player.Eyes, "pet-dog-2");
        Assert.AreEqual("happy", _game.View.GetComponentInChildren<DogBody>().Doing, "it isn't happy about it");
    }

    /// <summary>The first night's note and the man on the phone keep off everything there is to click. Nothing's saved.</summary>
    [UnityTest, Timeout(60000)]
    public IEnumerator TheNoteStaysOffWhatYouClick()
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var builder = Builder.Open();
        _made.Add(builder.gameObject);
        yield return new WaitForSeconds(1);
        var first = (FirstNight)System.Activator.CreateInstance(typeof(FirstNight), hidden, null, new object[] { "a check", FirstNight.Stage.Build }, null);
        first.StartBuilding(null);
        for (int i = 0; i < 40; i++) first.Talk(0.1f);
        var buttons = (IEnumerable)typeof(Builder).GetField("_buttons", hidden).GetValue(builder);
        int seen = 0;
        foreach (object button in buttons)
        {
            var area = (Rect)button.GetType().GetField("Area").GetValue(button);
            Assert.IsFalse(area.Overlaps(builder.NoteSpot), $"the note's over what's at {area}");
            Assert.IsFalse(area.Overlaps(builder.TalkSpot), $"he's talking over what's at {area}");
            seen++;
        }
        Assert.Greater(seen, 10, "there was nothing to click");
        foreach (var (name, house) in new[] { ("note", new HouseLayout()), ("note-done", Enumerable.Range(0, 60).Select(i => StandIns.For(i)).First(h => h.Cameras.Any(c => c.Smashable) && h.Loot.Any(l => Appliance.Of(l.Id) is { IsTv: true }))) })
            SaveDrawing(name, () =>
            {
                typeof(Builder).GetMethod("OnGUI", hidden).Invoke(builder, null);
                first.DrawNote(house, builder.NoteSpot);
                first.Draw(Gui.Width, builder.TalkSpot);
            });
    }

    /// <summary>A house with no front door says so where the big button is, and that button's all it takes to get one. Nothing's saved.</summary>
    [UnityTest, Timeout(60000)]
    public IEnumerator AMissingFrontDoorIsHardToMiss()
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var builder = Builder.Open();
        _made.Add(builder.gameObject);
        var sun = new GameObject("Sun").AddComponent<Light>(); // as bright as it is in the game
        _made.Add(sun.gameObject);
        (sun.type, sun.color, sun.intensity) = (LightType.Directional, new Color(1f, 0.96f, 0.88f), 1);
        sun.transform.rotation = Quaternion.Euler(48, 35, 0);
        object Get(string name) => typeof(Builder).GetField(name, hidden).GetValue(builder);
        void Do(string name) => typeof(Builder).GetMethod(name, hidden).Invoke(builder, null);
        List<string> Labels() => ((IEnumerable)Get("_buttons")).Cast<object>().Select(b => (string)b.GetType().GetField("Label").GetValue(b)).ToList();
        var house = StandIns.Starters[0].house;
        var door = house.Edges.Single(e => e.Kind == EdgeKind.FrontDoor);
        void Live(HouseLayout h)
        {
            typeof(Builder).GetProperty("House").GetSetMethod(true).Invoke(builder, new object[] { h });
            Do("Rebuild");
        }
        Live(house);
        yield return new WaitForSeconds(0.5f);
        CollectionAssert.Contains(Labels(), "Prove it");
        CollectionAssert.DoesNotContain(Labels(), "Add front door");
        house.Edges.Remove(door);
        house.Edges.Add(new Edge(door.X, door.Z, door.AlongX, EdgeKind.Wall, door.Y));
        Live(house);
        yield return new WaitForSeconds(0.5f);
        CollectionAssert.Contains(Labels(), "Add front door");
        CollectionAssert.DoesNotContain(Labels(), "Prove it");
        void Picture(string name)
        {
            Shoot((Camera)Get("_eyes"), name);
            SaveDrawing(name + "-panels", () => Do("OnGUI"));
        }
        Picture("door-missing");
        Do("PickFrontDoor");
        yield return new WaitForSeconds(0.5f);
        object tool = Get("_tool");
        Assert.AreEqual("Front door", tool.GetType().GetField("Name").GetValue(tool));
        Picture("door-picked");
    }

    [UnityTest]
    public IEnumerator TheGameClosesOnceTheServersCountedDown()
    {
        int closed = 0;
        var usual = (ClosingBanner.Close, ClosingBanner.Leave);
        string wants = null, mine = Online.Version;
        void Say(string left)
        {
            using var reply = new System.Net.Http.HttpResponseMessage();
            if (wants != null) reply.Headers.Add(ClosingBanner.VersionHeader, wants);
            if (left != null) reply.Headers.Add("X-WYWO-Closing", left);
            ClosingBanner.Heard(reply);
        }
        void Picture(string name) => SaveDrawing(name, () => typeof(ClosingBanner).GetMethod("OnGUI", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(Object.FindAnyObjectByType<ClosingBanner>(), null));
        try
        {
            ClosingBanner.Leave = () => closed++;
            Say("1;restart");
            yield return new WaitForSecondsRealtime(0.5f);
            Say(null);
            yield return new WaitForSecondsRealtime(4.5f);
            Assert.That(closed, Is.Zero, "it was called off");
            Say("1;restart");
            yield return new WaitForSecondsRealtime(0.4f);
            Picture("closing-countdown");
            yield return new WaitForSecondsRealtime(2);
            Picture("closing-now");
            Assert.That(closed, Is.Zero);
            yield return new WaitForSecondsRealtime(3);
            Assert.That(closed, Is.EqualTo(1), "once, and only once");
            Say("0;restart");
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.That(closed, Is.EqualTo(1), "the server may still be listening");
            Say(null); // it's back already, with nobody on the street
            yield return new WaitForSecondsRealtime(3.5f);
            Assert.That(closed, Is.EqualTo(2));
            closed = 1;

            // On the start screen it stays open whatever the server says. That's where the update is.
            var isUp = typeof(StartScreen).GetProperty("IsUp");
            isUp.SetValue(null, true);
            try
            {
                (Online.Version, wants) = ("0.8.12", "0.8.13");
                Say("1;restart");
                Assert.That(ClosingBanner.Newer, Is.EqualTo("0.8.13"));
                yield return new WaitForSecondsRealtime(11);
                Assert.That(closed, Is.EqualTo(1));
            }
            finally
            {
                isUp.SetValue(null, false);
            }

            // Missing all of that doesn't get anybody out of it: the server says which version it wants, too.
            (Online.Version, wants) = ("0.8.12", "0.8.12");
            Say(null);
            yield return new WaitForSecondsRealtime(0.5f);
            wants = "0.8.13";
            Say(null);
            wants = null;
            Say(null); // and nothing after that calls it off
            yield return new WaitForSecondsRealtime(1);
            Picture("closing-behind");
            Assert.That(closed, Is.EqualTo(1));
            yield return new WaitForSecondsRealtime(10);
            Assert.That(closed, Is.EqualTo(2));

            // Kicked: it covers the screen, and closes in a moment.
            typeof(ClosingBanner).GetMethod("Forget", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).Invoke(null, null);
            (ClosingBanner.Close, Online.Version) = (() => closed++, mine);
            using var kicked = new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.Unauthorized);
            kicked.Headers.Add("X-WYWO-Out", "kicked");
            ClosingBanner.ShowOut(kicked);
            ClosingBanner.ShowOut(kicked);
            Say(null); // nothing calls it off
            yield return new WaitForSecondsRealtime(1);
            Picture("kicked");
            Assert.That(closed, Is.EqualTo(2));
            yield return new WaitForSecondsRealtime(4);
            Assert.That(closed, Is.EqualTo(3), "once, and only once");
        }
        finally
        {
            typeof(ClosingBanner).GetMethod("Forget", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).Invoke(null, null);
            (ClosingBanner.Close, ClosingBanner.Leave) = usual;
            Online.Version = mine;
        }
    }

    /// <summary>Everything from art briefs 25 and 26 that somebody wears, holds, or does, in a row, with pictures.</summary>
    [UnityTest, Timeout(60000)]
    public IEnumerator PeopleUseWhatTheyWereGiven()
    {
        var set = ModelSet.Current;
        foreach (string model in new[]
                 {
                     "handset_wall", "handset_payphone", "handset_rotary_almond", "handset_rotary_avocado", "handset_rotary_brown", "handset_rotary_gold", "handset_rotary_orange", "phone_book", "phone_book_open",
                     "phone_book_chained", "phone_box", "phone_box_cut", "alarm_box", "alarm_box_cut", "alarm_box_monitored", "alarm_box_monitored_cut", "ski_mask", "ski_mask_worn",
                 }) Assert.IsTrue(set.Find(model), model);
        foreach (string picture in new[] { "phone_cord", "phone_cord_steel", "phone_book_page", "phone_book_cover" }) Assert.IsTrue(set.Drawing(picture), picture);
        Assert.IsTrue(set.Find("phone_book").GetComponentInChildren<Renderer>().sharedMaterials.Any(m => m && m.mainTexture && m.mainTexture.name == "phone_book_cover"), "there's nothing on the cover");
        foreach (string take in new[] { "pet_dog", "phone_pick_up", "phone_talk", "phone_listen", "phone_walk", "phone_hang_up", "sleep" }) Assert.IsTrue(set.BurglarClips.Any(c => c.name.EndsWith("|" + take)), take);

        var studio = new GameObject("Studio").transform;
        GameObject Put(string model, Vector3 at, Quaternion turn)
        {
            var thing = Object.Instantiate(set.Find(model), studio);
            thing.transform.SetLocalPositionAndRotation(at, turn);
            return thing;
        }
        _made.Add(studio.gameObject);
        studio.position = new Vector3(0, 400, 0);
        Look.Box("Floor", studio, new Vector3(0, -0.05f, 0), new Vector3(30, 0.1f, 30), new Color(0.55f, 0.52f, 0.48f));
        var sun = new GameObject("Sun").AddComponent<Light>();
        sun.transform.SetParent(studio, false);
        (sun.type, sun.intensity, sun.transform.rotation) = (LightType.Directional, 1.2f, Quaternion.Euler(40, 200, 0));
        var eyes = new GameObject("Studio eyes").AddComponent<Camera>();
        eyes.transform.SetParent(studio, false);
        (eyes.clearFlags, eyes.backgroundColor, eyes.fieldOfView) = (CameraClearFlags.SolidColor, new Color(0.35f, 0.4f, 0.45f), 40);

        var people = new List<(RobberBody body, float x, RobberFlags state)>();
        RobberBody Add(string skin, float x, RobberFlags state = 0)
        {
            var body = new GameObject("Somebody").AddComponent<RobberBody>();
            body.transform.SetParent(studio, false);
            (body.InHouse, body.EmptyHanded) = (true, true);
            body.Build(skin);
            body.gameObject.SetActive(true);
            people.Add((body, x, state));
            return body;
        }
        IEnumerator Go(float time)
        {
            for (float end = Time.time + time; Time.time < end;)
            {
                foreach (var (body, x, state) in people) body.Show(new EntityState { Position = new System.Numerics.Vector3(x, 0, 0), State = (int)state }, Time.deltaTime);
                yield return null;
            }
        }
        void From(Vector3 at, Vector3 to, string name)
        {
            eyes.transform.localPosition = at;
            eyes.transform.LookAt(studio.TransformPoint(to));
            Shoot(eyes, name);
        }
        void Clear()
        {
            foreach (var (body, _, _) in people) Object.Destroy(body.gameObject);
            people.Clear();
        }
        Transform Part(RobberBody body, string name) => body.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name.StartsWith(name));

        // The ski mask, on either of them, with their face showing, over a hat, and under a gas mask.
        string male = Outfits.Job.First(o => o.StartsWith("male_burglar")), female = Outfits.Job.First(o => o.StartsWith("female_burglar"));
        var masked = Add(male, -1.2f);
        Add(female, -0.6f);
        var bare = Add(male + Outfits.Bare, 0);
        var hat = Add(male + "+hat_cowboy", 0.6f);
        Add(male, 1.2f, RobberFlags.Masked);
        var spiked = Add(male + "+" + Outfits.Mohawks[0], 1.8f);
        var shown = Add(ToolPictures.ForJob(male, "hat_cowboy"), 2.4f);
        yield return Go(0.5f);
        Assert.IsTrue(Part(masked, "ski_mask_worn"), "they've no mask on");
        Assert.IsTrue(Part(hat, "ski_mask_worn") && Part(spiked, "ski_mask_worn"), "a hat keeps the mask off");
        Assert.IsFalse(Part(hat, "hat_cowboy") || Part(spiked, "Mohawk"), "it's sticking out of the mask");
        Assert.IsFalse(Part(bare, "ski_mask_worn") || Part(shown, "ski_mask_worn"), "there's one mask too many");
        Assert.IsTrue(Part(shown, "hat_cowboy"), "you can't see the hat you're picking");
        From(new Vector3(0.6f, 1.75f, 3.6f), new Vector3(0.6f, 1.6f, 0), "art-masks");
        From(new Vector3(-2.6f, 1.9f, -1.6f), new Vector3(-0.5f, 1.6f, 0), "art-masks-behind");
        Clear();

        // On the phone, picking up, talking and listening, and hanging up. The cords go to where each one's phone would be.
        var phones = new[] { ("handset_rotary_gold", "phone_rotary_gold"), ("handset_wall", "phone_wall"), (PhoneCord.Payphone, "payphone") };
        var callers = new List<RobberBody>();
        for (int i = 0; i < phones.Length; i++)
        {
            var (handset, model) = phones[i];
            var phone = Put(model, new Vector3(i * 1.4f - 0.9f, 1.4f, 0.7f), Quaternion.Euler(0, 180, 0));
            foreach (var part in phone.GetComponentsInChildren<Transform>()) if (part.name.EndsWith("_receiver")) part.gameObject.SetActive(false);
            var start = phone.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "cord_start");
            Assert.IsNotNull(start, model + " has nowhere for the cord");
            var body = Add(i == 1 ? female + Outfits.Bare : male + Outfits.Bare, i * 1.4f - 1.4f);
            (body.OnPhone, body.Talking) = (handset, i == 0);
            PhoneCord.Hang(body, start.position, i == 2);
            callers.Add(body);
        }
        yield return Go(1.6f);
        foreach (var body in callers)
        {
            var head = Part(body, "Head").position + Vector3.up * 0.08f;
            var handset = Part(body, "handset_");
            Assert.IsNotNull(handset, "there's nothing in their hand");
            Debug.Log($"handset: {Vector3.Distance(handset.position, head):0.00} m from the middle of the head, up {handset.up}, facing {body.transform.InverseTransformDirection(handset.forward)}");
            Assert.Less(Vector3.Distance(handset.position, head), 0.3f, "it isn't at their ear");
            Assert.Greater(handset.up.y, 0.5f, "the earpiece isn't at the top");
            Assert.Less(body.transform.InverseTransformDirection(handset.forward).x, -0.5f, "it's facing away from their head");
        }
        From(new Vector3(0.6f, 1.7f, 3.4f), new Vector3(0, 1.3f, 0), "art-phones");
        From(new Vector3(1.4f, 1.8f, -2.6f), new Vector3(0, 1.4f, 0), "art-phones-behind");
        From(new Vector3(-0.6f, 1.6f, 1.3f), new Vector3(-1.2f, 1.5f, 0), "art-phone-close");
        foreach (var body in callers) body.OnPhone = null;
        yield return Go(0.3f);
        From(new Vector3(0.6f, 1.7f, 3.4f), new Vector3(0, 1.3f, 0), "art-phones-hanging-up");
        yield return Go(0.5f);
        foreach (var body in callers) Assert.IsFalse(Part(body, "handset_"), "it's still in their hand");
        Clear();

        // Petting a dog, and the fingers that were on sideways.
        var petting = Add(male + Outfits.Bare, -1.5f);
        petting.Petting = true;
        var pointing = Add(male + Outfits.Bare, 0);
        var thumb = Add(male + Outfits.Bare, 1.2f);
        yield return Go(0.4f);
        pointing.Emote("emote_point");
        thumb.Emote("emote_thumbs_up");
        yield return Go(0.7f);
        Assert.IsTrue(Part(pointing, "hand_fingers_1") && Part(thumb, "hand_thumb"), "there's a finger missing");
        From(new Vector3(-0.4f, 1.5f, 3.6f), new Vector3(-0.2f, 1, 0), "art-pet-and-fingers");
        From(new Vector3(2.9f, 1.5f, 1.6f), new Vector3(0.4f, 1.2f, 0.2f), "art-fingers-side");
        Clear();

        // The books, and all the boxes, with the lamp on the one that's watched.
        float along = -1.6f;
        foreach (string model in new[] { "phone_book", "phone_book_open", "phone_book_chained", "phone_box", "phone_box_cut", "alarm_box", "alarm_box_cut", "alarm_box_monitored", "alarm_box_monitored_cut" })
        {
            bool flat = model == "phone_book" || model == "phone_book_open";
            Put(model, new Vector3(along, flat ? 1 : 1.3f, 5), Quaternion.Euler(flat ? 50 : 0, 0, 0));
            along += model == "phone_book" ? 0.45f : 0.38f;
        }
        From(new Vector3(0, 1.4f, 7.6f), new Vector3(0, 1.15f, 5), "art-books-and-boxes");
        SaveDrawing("art-shut-book", () => typeof(PhoneBook).GetMethod("DrawShut", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).Invoke(null, new object[] { new Rect(412, 60, 456, 580) }));
        ToolPictures.Take();
        SaveDrawing("art-mask-picture", () => ToolPictures.Draw(new Rect(440, 160, 400, 400), Toolbelt.SkiMask));
    }

    /// <summary>Four to pick from, all of them recorded, and each the same person every time.</summary>
    [UnityTest, Timeout(60000)]
    public IEnumerator ThereAreFourVoicesToPickFrom()
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        if (!Sounds.IsRecorded("chat_cops_a")) Assert.Ignore("there are no recordings in this copy");
        foreach (string voice in Outfits.Voices)
        {
            foreach (string id in new[] { "chat_cops", "chat_here", "chat_get_out", "chat_grab", "chat_wait", "chat_go", "chat_shh", "chat_nice" }) Assert.IsTrue(Sounds.IsRecorded(id + "_" + voice), id + "_" + voice);
            Assert.IsTrue(Sounds.IsRecorded(TalkWheel.CheerIn(voice)), TalkWheel.CheerIn(voice));
        }
        foreach (string yelp in new[] { "snake_bitten_01", "snake_bitten_02" }) Assert.IsTrue(Sounds.IsRecorded(yelp), yelp);
        var screen = OutfitScreen.Open(null);
        _made.Add(screen.gameObject);
        yield return new WaitForSeconds(1);
        SaveDrawing("voices", () =>
        {
            GUI.matrix *= Matrix4x4.Translate(new Vector3((1280 - Gui.Width) / 2, 0, 0)); // the window's too narrow for all of it
            typeof(OutfitScreen).GetMethod("OnGUI", hidden).Invoke(screen, null);
        });
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator AWildSnakePutsYouOnYourBack()
    {
        var hands = new Hands();
        yield return OnTheStreet(hands, l => l.House.Business == null, vanOutside: true);
        var wild = _game.Street.Wildlife;
        var walker = _game.Walker;
        var ahead = Vector3.ProjectOnPlane(walker.Eyes.transform.forward, Vector3.up).normalized;
        wild.Bring("snake_rattlesnake", wild.transform.InverseTransformPoint(new Vector3(walker.Feet.x, 0, walker.Feet.z) + ahead * 0.85f));
        hands.Now.Turn = new Vector2(0, 45);
        yield return null;
        hands.Now.Turn = Vector2.zero;
        float came = Time.time;
        yield return new WaitForSeconds(0.35f);
        Shoot(walker.Eyes, "snake-warning");
        yield return Until(() => walker.IsDown, 4);
        Assert.IsTrue(walker.IsDown, "it never got them");
        Assert.Greater(Time.time - came, 0.8f, "no warning");
        yield return new WaitForSeconds(0.5f);
        Shoot(walker.Eyes, "snake-down");
        var lay = walker.Feet;
        hands.Now.Move.Direction = Vector2.up;
        yield return new WaitForSeconds(0.5f);
        Assert.Less(Vector3.Distance(lay, walker.Feet), 0.1f, "they walked off lying down");
        yield return Until(() => !walker.IsDown, 4);
        Assert.IsFalse(walker.IsDown, "they never got up");
        yield return new WaitForSeconds(1);
        Assert.Greater(Vector3.Distance(lay, walker.Feet), 0.5f, "they can't walk");
        Assert.IsFalse(walker.IsDown, "it did it again");
    }

    // The street's always there (docs/plan-seamless.md, step 5)

    const System.Reflection.BindingFlags Inner = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
    void Ask(string name, params object[] with) => typeof(Prototype).GetMethod(name, Inner).Invoke(_game, with);

    IEnumerator Build()
    {
        Ask("GoBuild");
        yield return null;
        Assert.IsTrue(_game.Builder, "the builder didn't open");
    }

    IEnumerator BuildAndComeBack()
    {
        yield return Build();
        typeof(Builder).GetProperty("Wants").SetValue(_game.Builder, Builder.Wish.Outside);
        yield return Until(() => _game.Walker, 20);
        Assert.IsTrue(_game.Walker, "never got back outside");
        yield return null;
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator TheSameStreetAfterTheBuilder()
    {
        yield return OnTheStreet(new Hands(), l => true, vanOutside: false, mine: StandIns.For(4));
        var street = _game.Street;
        yield return Build();
        Assert.IsTrue(street, "it was thrown away");
        Assert.IsFalse(street.gameObject.activeInHierarchy, "it's still up behind the builder");
        Assert.IsFalse(_game.Street, "the game thinks they're out there");
        typeof(Builder).GetProperty("Wants").SetValue(_game.Builder, Builder.Wish.Outside);
        yield return Until(() => _game.Walker, 20);
        Assert.AreSame(street, _game.Street, "a new street after the builder");
        Assert.IsTrue(street.gameObject.activeInHierarchy && street.Mine.View, "nothing to come back to");

        // To a tape and back does the same, and so does going from there straight into the house.
        Ask("LeaveStreet");
        yield return null;
        Assert.IsFalse(street.gameObject.activeInHierarchy);
        Ask("GoOutside", false);
        yield return Until(() => _game.Walker, 20);
        Assert.AreSame(street, _game.Street, "a new street after a tape");
        Ask("LeaveStreet");
        yield return null;
        Ask("ReturnToStreet", StandIns.For(4), null, true);
        Ask("BeginLiving", null, false, null);
        yield return new WaitForSeconds(0.5f);
        Assert.AreSame(street, _game.Street);
        Assert.IsTrue(_game.Player && _game.BreakIn.Living && street.Mine.View == _game.View, "they aren't in their house");
        Ask("LeaveStreet"); // from in there
        yield return null;
        Ask("GoOutside", false);
        yield return Until(() => _game.Walker, 20);
        Assert.AreSame(street, _game.Street, "a new street after a tape from indoors");
        Assert.IsTrue(street.Mine.View && !street.Mine.Living, "the house is still the inside of it");
        Assert.AreEqual(1, Object.FindObjectsByType<Neighborhood>(FindObjectsInactive.Include).Length, "streets");
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator NothingRunsWhileItsHidden()
    {
        yield return OnTheStreet(new Hands(), l => true, vanOutside: false, mine: StandIns.For(4));
        var street = _game.Street;
        yield return new WaitForSeconds(1);
        var hum = Sounds.Loop("fridge_hum", street.transform, Vector3.zero);
        hum.Play();
        bool hears = hum.isPlaying; // not without a sound card
        yield return Build();
        var parts = street.GetComponentsInChildren<Transform>(true);
        var before = parts.Select(p => p ? p.position : default).ToArray();
        yield return new WaitForSeconds(1.5f);
        Assert.IsFalse(parts.Where((p, i) => p && p.position != before[i]).Any(), "something moved");
        Assert.IsFalse(street.GetComponentsInChildren<AudioSource>(true).Any(s => s.isPlaying), "something can be heard");
        Assert.IsFalse(street.GetComponentsInChildren<Renderer>(true).Any(r => r.isVisible), "something's drawn");
        Assert.IsFalse(street.GetComponentsInChildren<Behaviour>(true).Any(b => b.isActiveAndEnabled), "something's still running");
        typeof(Builder).GetProperty("Wants").SetValue(_game.Builder, Builder.Wish.Outside);
        yield return Until(() => _game.Walker, 20);
        Assert.AreEqual(hears, hum.isPlaying, "it's gone quiet");
        yield return new WaitForSeconds(2);
        Assert.IsTrue(parts.Where((p, i) => p && p.position != before[i]).Any(), "nothing's moving since");
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator WhatChangedWhileYouWereBuilding()
    {
        OnlineHouse.StreetPlan Plan(int mine, params (int lot, HouseLayout house, int look)[] others)
        {
            var plan = new OnlineHouse.StreetPlan { MyLot = mine, MyLook = 1 };
            foreach (var (lot, house, look) in others) plan.Neighbors.Add(new OnlineHouse.Neighbor { Lot = lot, House = house, Look = look, CanRob = true });
            return plan;
        }
        var (first, second, third) = (StandIns.For(4), StandIns.For(6), StandIns.For(8));
        var street = Neighborhood.Open(StandIns.For(4), Plan(2, (3, first, 1), (4, third, 1)));
        _made.Add(street.gameObject);
        yield return null;
        var (theirs, same) = (street.Lots[3], street.Lots[4]);
        var untouched = same.View;
        Assert.IsTrue(theirs.View && untouched, "the neighbors aren't up");
        street.Hide();
        yield return null;
        street.Show();
        Assert.IsFalse(street.CatchUp(StandIns.For(4), Plan(6, (3, second, 2)), false), "that's not their street");
        Assert.IsTrue(street.CatchUp(StandIns.For(4), Plan(2, (3, second, 2), (4, StandIns.For(8), 1), (0, StandIns.For(10), 1)), false));
        yield return Until(() => theirs.House == second, 10);
        Assert.AreSame(second, theirs.House, "the neighbor's old house is still there");
        Assert.IsTrue(theirs.View, "there's nothing there");
        Assert.AreSame(untouched, same.View, "one that hasn't changed went up again");
        Assert.IsNotNull(street.Lots[0].Neighbor, "nobody moved in");

        // And somebody's been through a window since.
        int window = theirs.Job.Id(EntityKind.Window, 0);
        street.HearMarks(theirs, 1, new Dictionary<string, EntityState> { [Leftovers.KeyOf(EntityKind.Window, theirs.Job.States[window])] = new EntityState { State = 1 } });
        yield return null;
        Assert.AreEqual(1, theirs.Job.States[window].State, "the window's whole");
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator BackOutsideInUnderASecond()
    {
        yield return OnTheStreet(new Hands(), l => true, vanOutside: false, mine: StandIns.For(4));
        yield return Until(() => _game.Street.IsUpWithin(60), 20);
        yield return BuildAndComeBack(); // the first one also loads what the builder needs
        yield return Build();
        yield return new WaitForSeconds(0.5f);
        typeof(Builder).GetProperty("Wants").SetValue(_game.Builder, Builder.Wish.Outside);
        float asked = Time.realtimeSinceStartup;
        yield return Until(() => _game.Walker, 20);
        yield return null; // and it's been drawn
        float took = Time.realtimeSinceStartup - asked;
        Debug.Log($"street: back from the builder in {took * 1000:0} ms");
        Assert.Less(took, 1);
    }

    [UnityTest, Timeout(170000)]
    public IEnumerator TenTripsDontGrow()
    {
        long bytes = 0;
        int things = 0;
        IEnumerator Weigh(string when)
        {
            yield return null;
            yield return Resources.UnloadUnusedAssets();
            System.GC.Collect();
            (bytes, things) = (UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() + UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver(), Object.FindObjectsByType<Transform>(FindObjectsInactive.Include).Length);
            Debug.Log($"street: {when}, {bytes / 1048576f:0} MB and {things} things");
        }
        yield return Weigh("nothing up yet");
        yield return OnTheStreet(new Hands(), l => true, vanOutside: false, mine: StandIns.For(4));
        yield return Until(() => _game.Street.IsUpWithin(60), 20);
        yield return Weigh("the street");
        yield return Build();
        yield return Weigh("the street hidden behind the builder");
        typeof(Builder).GetProperty("Wants").SetValue(_game.Builder, Builder.Wish.Outside);
        yield return Until(() => _game.Walker, 20);
        yield return BuildAndComeBack();
        yield return new WaitForSeconds(2);
        yield return Weigh("back outside");
        var (was, had) = (bytes, things);
        for (int i = 0; i < 10; i++) yield return BuildAndComeBack();
        yield return new WaitForSeconds(2);
        yield return Weigh("after ten trips");
        Assert.Less(bytes - was, 20 * 1048576L, "it's using more every time"); // people and cars come and go, so it's never quite the same
        Assert.Less(things - had, had / 10, "there's more out there every time");
    }

    /// <summary>Out of your van, the view comes in to your own eyes a little at a time, and it never goes dark.</summary>
    [UnityTest, Timeout(100000)]
    public IEnumerator GettingOutOfYourVanIsOneMove()
    {
        var hands = new Hands();
        yield return OnTheStreet(hands, l => true, vanOutside: true);
        var walker = _game.Walker;
        typeof(StreetPlayer).GetProperty("Driving").GetSetMethod(true).Invoke(walker, new object[] { true });
        walker.You.Cab.GetIn(false);
        yield return new WaitForSeconds(1);
        Assert.IsTrue(walker.Driving, "never got behind the wheel");
        var eyes = walker.Eyes.transform;
        var last = eyes.position;
        hands.Now.Use = true;
        yield return Until(() => !walker.Driving, 5);
        Assert.IsFalse(walker.Driving, "never got out");
        float far = Vector3.Distance(last, walker.You.transform.position), worst = 0;
        AtTheEnd.Of(_game.gameObject, () =>
        {
            if (!eyes) return;
            // As fast as it ever goes on a smooth step, and a bit over for looking around.
            worst = Mathf.Max(worst, Vector3.Distance(last, eyes.position) - far * 1.6f * Mathf.Min(1, Time.deltaTime / 0.5f));
            last = eyes.position;
        });
        for (float t = 0; t < 1; t += Time.deltaTime)
        {
            yield return null;
        }
        Assert.Less(worst, 0.5f, "the view hopped");
        Assert.Less(Vector3.Distance(eyes.position, walker.You.transform.position + Vector3.up * walker.You.EyeHeight), 0.3f, "it never got back to your eyes");
    }

    /// <summary>The police are done at a house you're outside of. Their car pulls out and goes, and it isn't gone till it's a long way off.</summary>
    [UnityTest, Timeout(160000)]
    public IEnumerator ThePoliceDriveOffWhenTheyreDone()
    {
        yield return OnTheStreet(new Hands(), l => true, vanOutside: true);
        var street = _game.Street;
        var police = SharedPolice.For(street);
        void Say(bool there) => police.Hear(there ? new[] { new OnlineHouse.PoliceText { lot = street.NumberOf(_lot), sirens = -1, cops = new[] { new OnlineHouse.CopText { x = 7, z = -2 } } } } : new OnlineHouse.PoliceText[0]);
        Say(true);
        yield return null;
        var car = street.GetComponentsInChildren<Transform>().First(t => t.name == "Police car (shared)");
        var parked = car.position;
        for (float t = 0; t < 12 && car && !car.GetComponent<PoliceLeaving>(); t += Time.deltaTime)
        {
            Say(false);
            yield return null;
        }
        Assert.IsTrue(car && car.GetComponent<PoliceLeaving>(), "it was gone from the curb");
        Assert.Less(Vector3.Distance(parked, car.position), 1, "it hopped on its way out");
        var last = car.position;
        float farthest = 0, hop = 0;
        for (float t = 0; t < 60 && car; t += Time.deltaTime)
        {
            hop = Mathf.Max(hop, Vector3.Distance(last, car.position) - 14 * Time.deltaTime);
            last = car.position;
            farthest = Mathf.Max(farthest, Vector3.Distance(last, _game.Walker.Eyes.transform.position));
            yield return null;
        }
        Assert.IsFalse(car, "it never went");
        Assert.Less(hop, 1, "it hopped down the road");
        Assert.Greater(farthest, RenderSettings.fogEndDistance, "it went while you could still see it");
    }

    /// <summary>In by the jail's window, the way you climb through anybody else's: up, through the middle of it, and down.</summary>
    [UnityTest, Timeout(100000)]
    public IEnumerator TheJailsWindowIsAClimb()
    {
        yield return OnTheStreet(new Hands(), l => true, vanOutside: true);
        var walker = _game.Walker;
        Vector3 out_ = new Vector3(Jail.OutsideWindow.X, 0.05f, Jail.OutsideWindow.Y), in_ = new Vector3(Jail.InsideWindow.X, 0.05f, Jail.InsideWindow.Y);
        walker.You.Motor.Teleport(out_);
        (walker.You.Yaw, walker.You.Pitch) = (Quaternion.LookRotation(in_ - out_).eulerAngles.y, 0);
        yield return new WaitForSeconds(1); // for the jail to be put up
        _game.Street.Station.Hear(new OnlineHouse.StationText { on = true, window = true }); // somebody's smashed it already
        yield return null;
        Shoot(walker.Eyes, "jail-window-0");
        int shots = 1;
        var feet = walker.You.transform;
        var last = feet.position;
        float highest = 0, hop = 0, left = 3;
        typeof(StreetPlayer).GetMethod("ClimbThrough", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(walker, new object[] { in_ });
        for (; left > 0 && Vector3.Distance(feet.position, in_) > 0.1f; left -= Time.deltaTime)
        {
            yield return null;
            hop = Mathf.Max(hop, Vector3.Distance(last, feet.position) - 7 * Time.deltaTime);
            last = feet.position;
            highest = Mathf.Max(highest, last.y);
            float through = Vector3.Dot(last - out_, (in_ - out_).normalized) / Vector3.Distance(in_, out_);
            if (shots < 5 && through >= shots * 0.2f) Shoot(walker.Eyes, $"jail-window-{shots++}");
        }
        Assert.Greater(left, 0, "they never got in");
        Assert.Greater(highest, 0.8f, "they went through the wall under it");
        Assert.Less(hop, 0.3f, "they hopped");
        yield return Until(() => walker.Eyes.nearClipPlane <= You.Nearest + 0.001f, 0.5f); // the last few steps of it
        Assert.AreEqual(You.Nearest, walker.Eyes.nearClipPlane, 0.001f, "what's right in front of them still isn't drawn");
    }
}

/// <summary>Does something once everything's moved for the frame. There's no waiting for the end of one when nothing's on screen.</summary>
[DefaultExecutionOrder(32000)]
public sealed class AtTheEnd : MonoBehaviour
{
    System.Action _do;
    public static void Of(GameObject what, System.Action does) => what.AddComponent<AtTheEnd>()._do = does;
    void LateUpdate() => _do?.Invoke();
}
