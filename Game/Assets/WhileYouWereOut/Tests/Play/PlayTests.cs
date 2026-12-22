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
    IEnumerator OnTheStreet(Hands hands, System.Func<Neighborhood.Lot, bool> which, bool vanOutside)
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        void Call(string name, params object[] with) => typeof(Prototype).GetMethod(name, hidden).Invoke(_game, with);
        _game = new GameObject("Prototype").AddComponent<Prototype>();
        _game.Controls = hands;
        yield return null;
        Call("ClearAway");
        _game.FixedHour = 12;
        Call("OpenStreet", new HouseLayout(), null);
        yield return null;
        _lot = _game.Street.Lots.First(l => !l.IsMine && which(l) && l.House.TryGetFrontDoor(out _, out _));
        _lot.House.TryGetFrontDoor(out var door, out _);
        _door = System.Array.FindIndex(_lot.Job.Doors.ToArray(), d => d.Kind == EdgeKind.FrontDoor);
        var step = _lot.Doorstep;
        var out_ = Vector3.ProjectOnPlane(step - _lot.ToStreet(door.Center.ToUnity()), Vector3.up).normalized;
        float yaw = Quaternion.LookRotation(-out_).eulerAngles.y;
        var (at, turned) = Parking.Outside(_game.Street.NumberOf(_lot));
        var van = new StreetPlayer.Pose { At = new Vector3(at.X + (vanOutside ? 0 : 60), 0, at.Y), Yaw = turned };
        Object.Destroy(_game.Walker.gameObject);
        typeof(Prototype).GetField("_parked", hidden).SetValue(_game, van);
        Call("GoWalking", null, new StreetPlayer.Pose { At = step + out_ * 1.5f, Yaw = yaw, Pitch = 5 });
        _game.Walker.Controls = hands.Read;
        yield return null;
    }

    Neighborhood.Lot _lot;
    int _door;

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
        Assert.Less(Vector3.Distance(stood, _game.Player.transform.position), 0.3f, "they were moved");
        Shoot(_game.Player.Eyes, "door-opening");
        yield return new WaitForSeconds(0.7f);
        Shoot(_game.Player.Eyes, "door-after");
        hands.Now.Move.Direction = Vector2.up;
        yield return Until(() => _game.BreakIn.House.IsInside(_game.Player.transform.position.ToRules()), 6);
        Assert.IsTrue(_game.BreakIn.House.IsInside(_game.Player.transform.position.ToRules()), "couldn't walk in");
        Shoot(_game.Player.Eyes, "door-inside");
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
        yield return Until(() => _game.Player && _game.BreakIn.House.IsInside(_game.Player.transform.position.ToRules()), 12);
        Assert.IsTrue(_game.Player && _game.BreakIn.House.IsInside(_game.Player.transform.position.ToRules()), "couldn't walk into the shop");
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
            HousePet.LookFrom(eyes.transform.position, false, false);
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
        job.HearDog(BreakIn.DogMind.Greet, new EntityState { Position = at.ToRules(), Yaw = me.eulerAngles.y, State = (int)DogMode.Sitting }, at.ToRules());
        var eyes = _game.Player.Eyes.transform;
        for (int i = 0; i < 400 && !(_game.Player.Prompt ?? "").StartsWith("Pet "); i++)
        {
            var way = job.Dog.Position.ToUnity() + Vector3.up * 0.35f - eyes.position;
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
}
