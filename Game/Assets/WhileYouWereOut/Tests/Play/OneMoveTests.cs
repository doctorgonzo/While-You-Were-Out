using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WhileYouWereOut.Play;
using WhileYouWereOut.Rules;
using Object = UnityEngine.Object;
using V2 = System.Numerics.Vector2;

/// <summary>The last places the game used to blink, hop, or swap something in front of you, on the offline street. (docs/plan-seamless.md)</summary>
public sealed class OneMoveTests
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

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

    readonly Hands _hands = new Hands();
    Prototype _game;
    Neighborhood.Lot _lot;
    float _hop; // the furthest the view's gone in a frame, past what it should have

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
        _hands.Now = default;
        yield return null;
    }

    static object Call(object on, string name, params object[] with) => on.GetType().GetMethod(name, Hidden).Invoke(on, with);
    static T Read<T>(object from, string name) => (T)from.GetType().GetField(name, Hidden).GetValue(from);
    static Vector3 Up(V2 at, float y = 0.05f) => new Vector3(at.X, y, at.Y);

    static IEnumerator Until(System.Func<bool> done, float limit)
    {
        for (float end = Time.realtimeSinceStartup + limit; !done() && Time.realtimeSinceStartup < end;) yield return null;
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

    /// <summary>The offline street at noon, on foot a few steps from a front door, facing it.</summary>
    IEnumerator OnTheStreet(System.Func<Neighborhood.Lot, bool> which, HouseLayout mine = null)
    {
        AudioListener.volume = 0; // somebody might be working next to it
        _game = new GameObject("Prototype").AddComponent<Prototype>();
        _game.Controls = _hands;
        yield return null;
        Call(_game, "ClearAway");
        _game.FixedHour = 12;
        Call(_game, "OpenStreet", mine ?? new HouseLayout(), null);
        yield return null;
        _lot = _game.Street.Lots.FirstOrDefault(l => l.IsMine == (mine != null) && l.House.TryGetFrontDoor(out _, out _) && which(l));
        Assert.IsNotNull(_lot, "nowhere on the street will do for this");
        _lot.House.TryGetFrontDoor(out var door, out _);
        var step = _lot.Doorstep;
        var out_ = Vector3.ProjectOnPlane(step - _lot.ToStreet(door.Center.ToUnity()), Vector3.up).normalized;
        var (at, turned) = Parking.Outside(_game.Street.NumberOf(_lot));
        typeof(Prototype).GetField("_parked", Hidden).SetValue(_game, new StreetPlayer.Pose { At = new Vector3(at.X + Road.Plot, 0, at.Y), Yaw = turned });
        Call(_game, "GoWalking", null, new StreetPlayer.Pose { At = step + out_ * 1.5f, Yaw = Quaternion.LookRotation(-out_).eulerAngles.y, Pitch = 5 });
        _game.Walker.Controls = _hands.Read;
        yield return null;
    }

    /// <summary>Keeps an eye on the view for this long, and takes a picture partway if there's a name for it. Far is how much of a move it has to make, and speed is how fast it might be carried along besides.</summary>
    IEnumerator Watch(StreetPlayer walker, float seconds, float far, float speed, System.Action each = null, string midway = null)
    {
        var eyes = walker.Eyes.transform;
        var last = eyes.position;
        // WaitForEndOfFrame never comes round without a window.
        var watching = new GameObject("Watching");
        float since = 0;
        AtTheEnd.Of(watching, () =>
        {
            // The view isn't where it's going to be drawn till now.
            if (midway != null && (since += Time.deltaTime) >= 0.25f)
            {
                Shoot(walker.Eyes, midway);
                midway = null;
            }
            // As fast as it ever goes on a smooth step.
            _hop = Mathf.Max(_hop, Vector3.Distance(last, eyes.position) - far * 1.6f * Mathf.Min(1, Time.deltaTime / 0.5f) - speed * Time.deltaTime);
            last = eyes.position;
        });
        for (float t = 0; t < seconds; t += Time.deltaTime)
        {
            yield return null;
            each?.Invoke();
        }
        Object.Destroy(watching);
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator NoddingOffPutsYouOnYourDoorstep()
    {
        yield return OnTheStreet(l => true, StandIns.For(4));
        _hands.Now.Move.Direction = Vector2.up;
        yield return Until(() => !_game.Walker || _game.Walker.Prompt == "Open", 10);
        _hands.Now.Move.Direction = Vector2.zero;
        _hands.Now.Use = true;
        yield return Until(() => _game.Player, 15);
        Assert.IsTrue(_game.Player && _game.BreakIn.Living, "they never got home");
        yield return new WaitForSeconds(0.7f);
        _hands.Now.Move.Direction = Vector2.up;
        yield return Until(() => _game.BreakIn.House.IsInside(_game.Player.Spot), 6);
        _hands.Now.Move.Direction = Vector2.zero;
        Assert.IsTrue(_game.BreakIn.House.IsInside(_game.Player.Spot), "couldn't walk in");
        yield return null;

        var street = _game.Street;
        var others = street.Lots.Where(l => !l.IsMine && l.View).Select(l => (l, l.View)).ToList();
        Call(_game, "WanderOff");
        Assert.IsTrue(_game.Walker, "they aren't anywhere");
        Assert.IsFalse(_game.Player, "they're in two places");
        Assert.AreSame(street, _game.Street, "it's another street");
        Assert.IsTrue(street.gameObject.activeSelf, "the street went away");
        yield return new WaitForSeconds(1.5f); // for their eyes to open
        Assert.IsTrue(_game.Walker, "they didn't stay out");
        Shoot(_game.Walker.Eyes, "nodded-off");
        Assert.Less(Vector3.Distance(Vector3.ProjectOnPlane(_game.Walker.Feet - street.Mine.Doorstep, Vector3.up), Vector3.zero), 0.5f, "they aren't on their own doorstep");
        Assert.Less(Mathf.Abs(Mathf.DeltaAngle(_game.Walker.You.Yaw, street.Mine.Yaw + 180)), 1, "they aren't facing the street");
        foreach (var (lot, view) in others) Assert.IsTrue(lot.View == view, $"{lot.Label} was put up all over again");
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator TheirNewCarComesWhileYoureNotLooking()
    {
        ParkedCar? was = null;
        yield return OnTheStreet(l =>
        {
            if (l.House.Business != null || !l.View) return false;
            var spot = l.ToStreet(l.House.Van.ToUnity() + Vector3.left * 7); // as it is in Neighborhood.GetTheirCar
            var (along, left) = Road.From(spot.x, spot.z);
            foreach (var car in ParkedCars.On(_game.Street.Lots.Count / 2))
                if (Mathf.Abs(car.Along - along) < 6 && car.Left * left > 0 && _game.Street.IsAtCurb(car)) was = car;
            return was != null;
        });
        var (street, walker, old) = (_game.Street, _game.Walker, was.Value);
        var at = Road.At(old.Along, old.Left);
        bool Theirs() => _lot.View && _lot.View.transform.Find("Well off/Their car");

        // They've come into money while you were standing right there.
        _lot.Neighbor = new OnlineHouse.Neighbor { Lot = street.NumberOf(_lot), Number = _lot.Number, Look = _lot.Look, House = _lot.House, CanRob = true, Rich = 2 };
        street.Rebuild(_lot);
        yield return Until(() => _lot.View, 20);
        Assert.IsTrue(_lot.View && _lot.View.transform.Find("Well off"), "they don't look well off");
        for (float t = 0; t < 2; t += Time.deltaTime)
        {
            yield return null;
            Assert.IsTrue(street.IsAtCurb(old), "a car went away in front of you");
            Assert.IsFalse(Theirs(), "a car turned up in front of you");
        }
        walker.You.Yaw = Quaternion.LookRotation(Up(at) - walker.Feet).eulerAngles.y;
        yield return null;
        Shoot(walker.Eyes, "their-car-before");

        // Off into the haze, but not so far that their house comes down.
        var stood = walker.Feet;
        float gone = RenderSettings.fogEndDistance + 16;
        Vector3? away = null;
        for (float d = 20; d < 400 && away == null; d += 4)
            foreach (int way in new[] { 1, -1 })
                if (away == null && Road.At(old.Along + way * d, 0) is var there && V2.Distance(there, at) > gone) away = Up(there);
        Assert.IsNotNull(away, "nowhere's far enough off");
        walker.You.Motor.Teleport(away.Value);
        yield return Until(Theirs, 10);
        Assert.IsTrue(Theirs(), "their car never came");
        Assert.IsFalse(street.IsAtCurb(old), "there are two cars in one spot");

        walker.You.Motor.Teleport(stood + Vector3.up * 0.05f);
        yield return new WaitForSeconds(1);
        Assert.IsTrue(Theirs(), "it didn't stay");
        walker.You.Yaw = Quaternion.LookRotation(Up(at) - walker.Feet).eulerAngles.y;
        yield return null;
        Shoot(walker.Eyes, "their-car-after");
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator GettingInTheLaundryIsOneMove()
    {
        yield return OnTheStreet(l => true);
        var (street, walker) = (_game.Street, _game.Walker);
        walker.You.Motor.Teleport(Up(LaundryRun.Carts[0].at - new V2(0, 1.2f)));
        yield return Until(() => street.Laundry.Home != 0, 5);
        yield return new WaitForSeconds(1); // for the jail to be put up
        int cart = Enumerable.Range(0, 2).FirstOrDefault(c => (street.Laundry.Home & 1 << c) != 0); // whichever of the two in the laundry he hasn't got
        Assert.AreNotEqual(0, street.Laundry.Home & 1 << cart, "there's no cart to get in");
        var beside = Up(LaundryRun.Carts[cart].at - new V2(0, 1.2f));
        walker.You.Motor.Teleport(beside);
        (walker.You.Yaw, walker.You.Pitch) = (0, 20);
        yield return new WaitForSeconds(0.3f);
        Shoot(walker.Eyes, "laundry-0");

        // Offline there's nobody to say they're in it, so that's done here, in place of the walker's own Update.
        var says = new GameObject("Passersby");
        says.SetActive(false);
        says.transform.SetParent(_game.transform);
        var passersby = says.AddComponent<Passersby>();
        bool Hides(OnlineHouse.HidingText hid)
        {
            typeof(Passersby).GetProperty("Hiding").GetSetMethod(true).Invoke(passersby, new object[] { hid });
            street.Passersby = passersby;
            try
            {
                return (bool)Call(walker, "RunHiding");
            }
            finally
            {
                street.Passersby = null; // nobody else should ask it anything
            }
        }
        var into = new OnlineHouse.HidingText { on = true, cart = cart };
        walker.enabled = false;
        yield return null;
        var eyes = walker.Eyes.transform;
        var stood = eyes.position;
        var peeks = Up(LaundryRun.Carts[cart].at, 1.12f);
        float far = Vector3.Distance(stood, peeks);

        yield return Watch(walker, 1, far, 2, () => Assert.IsTrue(Hides(into), "they aren't in it"), "laundry-1");
        Shoot(walker.Eyes, "laundry-2");
        Assert.Less(_hop, 0.4f, "the view hopped getting in");
        Assert.Less(Vector3.Distance(eyes.position, street.Laundry.Hidden(cart, false).at + Vector3.up * 1.12f), 0.1f, "it never got into the cart");

        _hop = 0;
        yield return Watch(walker, 1, far, 2, () =>
        {
            Assert.IsFalse(Hides(null), "they're still in it");
            walker.You.See(Time.deltaTime); // as the rest of the walker's Update would
        }, "laundry-3");
        Shoot(walker.Eyes, "laundry-4");
        Assert.Less(_hop, 0.4f, "the view hopped getting out");
        Assert.Less(Vector3.Distance(eyes.position, stood), 0.3f, "they aren't back where they got in");
        walker.enabled = true;
    }

    /// <summary>Somebody else gets in and out of vans and a police car. They're always somewhere to be seen, and they never go faster than anybody runs.</summary>
    [UnityTest, Timeout(100000)]
    public IEnumerator SomebodyElseClimbsInAndOut()
    {
        yield return OnTheStreet(l => l.House.Business == null && JailRide.Needed(new V2(l.At.x, l.At.z)));
        var street = _game.Street;
        // There's no server, so this is what it would have said.
        var people = Passersby.Open(street, null);
        typeof(Passersby).GetField("_wait", Hidden).SetValue(people, float.MaxValue);
        var hear = typeof(Passersby).GetMethod("Hear", Hidden, null, new[] { typeof(Passersby.Spot) }, null);
        var (at, turned) = Parking.Outside(street.NumberOf(_lot));
        var ahead = Quaternion.Euler(0, turned, 0) * Vector3.forward;
        var right = Quaternion.Euler(0, turned, 0) * Vector3.right;
        var van = Up(at, 0);
        const int driver = 5, mate = 6, car = 1000001;
        var eyes = new GameObject("Watching").AddComponent<Camera>();
        eyes.enabled = false;
        float drove = 0;
        double clock = 100;
        var said = new System.Collections.Generic.Dictionary<int, Passersby.Spot>();
        Vector3 Van() => van + ahead * drove;
        void Say(int key, string how, Vector3 stands, int seat = 0, int taken = 0) => said[key] = new Passersby.Spot
        {
            key = key, how = how, seat = seat, taken = taken, driver = how == Passersby.Riding && taken == 0 ? driver : 0, outfit = "male_dad", van = "", x = stands.x, z = stands.z,
        };
        var rides = new JailRide(new V2(van.x, van.z) + new V2(ahead.x, ahead.z) * -14);
        float set = -1;
        IEnumerator Pass(float seconds, string name, int who, System.Func<Transform> into, bool drives = false)
        {
            var was = new System.Collections.Generic.Dictionary<int, Vector3>();
            float next = Time.time, shoot = Time.time, fastest = 0;
            int shot = 0;
            bool? hadBody = null;
            var seen = Vector3.zero;
            string where = "";
            var under = Vector3.zero;
            for (float end = Time.time + seconds; Time.time < end;)
            {
                if (drives) drove += 6 * Time.deltaTime;
                clock += Time.deltaTime;
                people.News.Hear();
                if (Time.time >= next)
                {
                    next += 0.1f;
                    foreach (var one in said.Values)
                    {
                        var now = JsonUtility.FromJson<Passersby.Spot>(JsonUtility.ToJson(one));
                        now.time = clock;
                        var seated = one.how == "foot" ? new Vector3(one.x, 0, one.z) : Van();
                        (now.x, now.z) = Road.From(seated.x, seated.z);
                        var parked = one.key == driver ? Van() : van - ahead * 40;
                        (now.vanX, now.vanZ) = Road.From(parked.x, parked.z);
                        now.vanYaw = turned;
                        hear.Invoke(people, new object[] { now });
                    }
                    if (set >= 0) street.Life.HearPursuit(new[] { new OnlineHouse.CarText { id = car, lot = -1, after = 1, fromX = rides.At(0).at.X, fromZ = rides.At(0).at.Y, so = Time.time - set } });
                }
                yield return null;
                var body = people.BodyOf(who);
                var rider = into();
                bool inSeat = rider && rider.GetComponentsInChildren<RobberBody>().Any(b => b.gameObject.activeInHierarchy && !b.Skin.Contains("police"));
                Assert.IsTrue(body || inSeat, $"{name}: they're nowhere to be seen");
                // In the seat or out of it, it's from right beside it.
                if (hadBody is { } had && had != (bool)body)
                {
                    var last = rider.InverseTransformPoint(body ? body.transform.position : seen);
                    Assert.Less(Mathf.Abs(last.x), 1.1f, $"{name}: they blinked in or out");
                }
                hadBody = body;
                if (body) seen = body.transform.position;
                if (body)
                {
                    var from = drives ? rider.position : Vector3.zero;
                    var spot = body.transform.position - from;
                    if (was.TryGetValue(who, out var before) && Time.deltaTime < 0.1f) 
                    {
                        float speed = (Vector3.Distance(spot, before) - 0.05f) / Mathf.Max(Time.deltaTime, 0.005f);
                        if (speed > fastest) (fastest, where) = (speed, $"from {before} to {spot} in {Time.deltaTime:0.000} s, with what they're getting in or out of going {rider.position - under}");
                    }
                    was[who] = spot;
                }
                under = rider.position;
                if (Time.time < shoot || shot >= 6) continue;
                shoot += 0.22f;
                eyes.transform.position = rider.position + right * 3.6f - ahead * 5.5f + Vector3.up * 2.4f;
                eyes.transform.LookAt(rider.position + Vector3.up);
                Shoot(eyes, $"climb-{name}-{shot++}");
            }
            Debug.Log($"climb: {name}, {fastest:0.0} m/s at the fastest");
            if (name != "by-the-car") Assert.Less(fastest, 9, $"{name}: they jumped, {where}"); // the test puts them there itself
        }
        Transform Theirs() => people.GetComponentsInChildren<Transform>().Where(t => t.name == "Their van").OrderBy(t => Vector3.Distance(t.position, Van())).First();

        var beside = van + right * 2.2f + ahead * 0.5f;
        var behind = van - ahead * 4.2f + right * 1.5f;
        Say(driver, "foot", beside);
        Say(mate, "foot", behind);
        yield return Pass(1.2f, "standing", driver, Theirs);
        Say(driver, Passersby.Driving, beside);
        yield return Pass(1.8f, "driver-in", driver, Theirs);
        Say(mate, Passersby.Riding, behind, 2);
        yield return Pass(1.8f, "back-in", mate, Theirs);
        Say(mate, "foot", behind);
        yield return Pass(1.8f, "back-out", mate, Theirs);
        // It pulls away while they're still getting in.
        Say(mate, Passersby.Riding, behind, 1);
        yield return Pass(2, "moving-in", mate, Theirs, drives: true);
        Say(driver, "foot", Van() + right * 2.2f);
        Say(mate, "foot", Van() - right * 2.2f);
        yield return Pass(1.8f, "driver-out", driver, Theirs);

        // And into the back of a police car.
        set = Time.time;
        yield return Pass(0.5f, "waiting", mate, Theirs);
        var stands = street.Life.JailCar(car).TransformPoint(1.8f, 0, 0.5f);
        Say(mate, "foot", stands);
        yield return Pass(0.6f, "by-the-car", mate, () => street.Life.JailCar(car));
        Say(mate, Passersby.Riding, stands, 0, car);
        yield return Pass(1.5f, "arrested-in", mate, () => street.Life.JailCar(car));
        Object.Destroy(eyes.gameObject);
    }

    /// <summary>Somebody robbing a house gets in their van and out again, seen from the street. The break-in draws them on foot, and the street draws the rest.</summary>
    [UnityTest, Timeout(100000)]
    public IEnumerator ABurglarClimbsIntoTheVanOnAJob()
    {
        yield return OnTheStreet(l => l.House.Business == null);
        var street = _game.Street;
        var people = Passersby.Open(street, null);
        typeof(Passersby).GetField("_wait", Hidden).SetValue(people, float.MaxValue);
        var hear = typeof(Passersby).GetMethod("Hear", Hidden, null, new[] { typeof(Passersby.Spot) }, null);
        var police = SharedPolice.For(street);
        int lot = street.NumberOf(_lot);
        var (at, turned) = Parking.Outside(lot);
        var van = Up(at, 0);
        var beside = van + Quaternion.Euler(0, turned, 0) * new Vector3(2, 0, 0.5f);
        const int who = 5;
        double clock = 100;
        float next = Time.time;
        Transform Theirs() => people.GetComponentsInChildren<Transform>(true).First(t => t.name == "Their van");
        IEnumerator Pass(string name, bool seated, float seconds)
        {
            var was = Vector3.positiveInfinity;
            float both = 0;
            bool climbed = false;
            for (float end = Time.time + seconds; Time.time < end;)
            {
                clock += Time.deltaTime;
                people.News.Hear();
                if (Time.time >= next)
                {
                    next += 0.1f;
                    var stands = seated ? van : beside;
                    var now = new Passersby.Spot { key = who, how = seated ? Passersby.Driving : Passersby.AtHome, job = lot + 1, outfit = "male_dad", van = "", time = clock, vanYaw = turned };
                    (now.x, now.z) = Road.From(stands.x, stands.z);
                    (now.vanX, now.vanZ) = Road.From(van.x, van.z);
                    hear.Invoke(people, new object[] { now });
                    var inside = _lot.FromStreet(stands);
                    police.Hear(new[] { new OnlineHouse.PoliceText { lot = lot, sirens = -1, burglars = new[] { new OnlineHouse.BurglarText { key = who, x = inside.x, z = inside.z, outfit = "male_dad" } } } });
                }
                yield return null;
                var walks = people.BodyOf(who);
                var works = _lot.View.GetComponentsInChildren<RobberBody>().FirstOrDefault(b => b.name == "Burglar 1");
                bool sits = Theirs().GetComponentsInChildren<RobberBody>().Any(b => b.gameObject.activeInHierarchy);
                Assert.IsTrue(walks || works || sits, $"{name}: they're nowhere to be seen");
                if ((walks ? 1 : 0) + (works ? 1 : 0) + (sits ? 1 : 0) > 1) both += Time.deltaTime;
                climbed |= walks;
                var body = walks ? walks : works;
                if (!body) continue;
                var spot = body.transform.position;
                if (!float.IsInfinity(was.x) && Time.deltaTime < 0.1f) Assert.Less(Vector3.Distance(was, spot), 0.1f + 9 * Time.deltaTime, $"{name}: they jumped from {was} to {spot}");
                was = spot;
            }
            Assert.Less(both, 0.15f, $"{name}: there were two of them");
            if (name != "standing") Assert.IsTrue(climbed, $"{name}: they never climbed");
        }
        yield return Pass("standing", false, 1.2f);
        Assert.IsTrue(police.ShowsBurglar(lot, who), "the break-in isn't drawing them");
        yield return Pass("in", true, 2);
        Assert.IsFalse(police.ShowsBurglar(lot, who), "they're standing in the middle of the van");
        yield return Pass("out", false, 2);
        Assert.IsTrue(police.ShowsBurglar(lot, who), "the break-in never took them back");
    }

    /// <summary>You're on a job, by the van, and the rest of your crew get in and out of it, parked and rolling, and then into the leader's once that's come back for you.</summary>
    [UnityTest, Timeout(100000)]
    public IEnumerator TheCrewClimbsInAndOutOnAJob()
    {
        yield return OnTheStreet(l => l.House.Business == null);
        var street = _game.Street;
        // There's no server, so this is what it would have said.
        var people = Passersby.Open(street, null);
        typeof(Passersby).GetField("_wait", Hidden).SetValue(people, float.MaxValue);
        typeof(Prototype).GetProperty("Passersby").SetValue(_game, people);
        var hear = typeof(Passersby).GetMethod("Hear", Hidden, null, new[] { typeof(Passersby.Spot) }, null);
        var ready = street.GetReady(_lot, _lot.House);
        yield return Until(() => ready.IsCompleted, 30);
        Assert.IsTrue(ready.IsCompleted && ready.Result && street.GoIn(_lot, _lot.House), "the house never went up");
        Call(_game, "BeginRobbery", _lot, null, null, null);
        yield return null;
        var job = _game.BreakIn;
        var view = _game.View;
        var jobVan = Read<VanOnJob>(_game, "_jobVan");
        Assert.IsNotNull(jobVan, "that's the old way of leaving");

        const int amy = 1, bo = 2, leader = 5;
        var from = job.House.Van;
        float rolled = 0, rolls = 0; // it faces along -X
        var stands = new System.Collections.Generic.Dictionary<int, System.Numerics.Vector3>();
        var seats = new System.Collections.Generic.Dictionary<int, int> { [amy] = -1, [bo] = -1 };
        System.Numerics.Vector3 Van() => from - System.Numerics.Vector3.UnitX * rolled;
        System.Numerics.Vector3 By(float back, float side) => Van() + new System.Numerics.Vector3(back, 0, side);
        (stands[amy], stands[bo]) = (By(4.4f, 0.8f), By(1.5f, 4));
        foreach (int mate in seats.Keys)
        {
            job.Mates.Add(mate);
            job.Wearing[mate] = mate == amy ? "female_burglar" : "male_burglar";
        }
        double clock = 100;
        bool isBack = false; // the leader is, in the van
        float next = Time.time;
        var eyes = new GameObject("Watching").AddComponent<Camera>();
        eyes.enabled = false;

        void Tell()
        {
            foreach (int mate in new[] { amy, bo })
            {
                job.States[job.Id(EntityKind.Robber, mate)] = new EntityState { Position = seats[mate] >= 0 ? Van() : stands[mate], Yaw = 180 };
                job.HearSeat(mate, seats[mate]);
            }
            job.HearVanAt(new JobVan(Van(), 270, rolls));
            if (!isBack) return;
            var world = street.transform.InverseTransformPoint(view.Frame.InWorld(Van()));
            var now = new Passersby.Spot { key = leader, how = Passersby.Driving, outfit = "male_dad", van = "", time = clock, vanYaw = Mathf.Repeat(view.Frame.WorldYaw(270) - street.transform.eulerAngles.y, 360) };
            (now.vanX, now.vanZ) = Road.From(world.x, world.z);
            (now.x, now.z) = (now.vanX, now.vanZ);
            hear.Invoke(people, new object[] { now });
        }

        IEnumerator Pass(string name, float seconds, int who)
        {
            var was = new System.Collections.Generic.Dictionary<int, (Vector3 world, Vector3 byVan)>();
            float shoot = Time.time, fastest = 0;
            int shot = 0, lost = 0, twice = 0, frames = 0;
            bool walked = false;
            string where = "";
            Vector3? vanWas = null;
            float jerk = 0;
            for (float end = Time.time + seconds; Time.time < end;)
            {
                clock += Time.deltaTime;
                rolled += rolls * Time.deltaTime;
                people.News.Hear();
                if (Time.time >= next)
                {
                    next = Time.time + 0.1f;
                    Tell();
                }
                yield return null;
                Assert.AreSame(job, _game.BreakIn, $"{name}: the job's over");
                var van = jobVan.Drawn;
                Assert.IsTrue(van && van.gameObject.activeInHierarchy, $"{name}: there's no van");
                if (vanWas is { } stood) jerk = Mathf.Max(jerk, Vector3.Distance(stood, van.position) - 2 * Time.deltaTime);
                vanWas = van.position;
                frames++;
                foreach (int mate in new[] { amy, bo })
                {
                    var body = view.RivalBody(job.Id(EntityKind.Robber, mate));
                    bool walks = body && body.gameObject.activeInHierarchy;
                    string skin = Outfits.Worn(job.Wearing[mate]);
                    int sits = van.GetComponentsInChildren<RobberBody>().Count(b => b.gameObject.activeInHierarchy && b.Skin == skin);
                    if (!walks && sits == 0) lost++;
                    if ((walks ? 1 : 0) + sits > 1) twice++;
                    if (!walks) { was.Remove(mate); continue; }
                    if (mate == who) walked |= seats[mate] >= 0;
                    var spot = body.transform.position;
                    if (was.TryGetValue(mate, out var before) && Time.deltaTime > 0)
                    {
                        // It takes them along, so it's by the van or by the ground, whichever they moved less by.
                        float moved = Mathf.Min(Vector3.Distance(before.world, spot), Vector3.Distance(before.byVan, van.InverseTransformPoint(spot)));
                        float speed = Mathf.Max(0, moved - 0.03f) / Time.deltaTime;
                        if (speed > fastest) (fastest, where) = (speed, $"slot {mate}, from {before.world} to {spot} in {Time.deltaTime:0.000} s, {moved * 100:0} cm");
                    }
                    was[mate] = (spot, van.InverseTransformPoint(spot));
                }
                if (Time.time < shoot || shot >= 7) continue;
                shoot += 0.2f;
                eyes.transform.position = view.Frame.InWorld(By(5.5f, 5.5f)) + Vector3.up * 2.6f;
                eyes.transform.LookAt(van.position + Vector3.up);
                Shoot(eyes, $"crew-{name}-{shot++}");
            }
            Debug.Log($"crew: {name}, {fastest:0.0} m/s at the fastest ({where}), the van's worst step {jerk * 100:0.0} cm, {lost} lost and {twice} twice in {frames} frames");
            if (name == "standing") yield break;
            Assert.Less(jerk, 0.03f, $"{name}: the van moved in steps");
            // Whoever's in the leader's van is put there by the street, which can be a frame behind.
            Assert.LessOrEqual(lost, isBack ? 2 : 0, $"{name}: somebody was nowhere to be seen");
            Assert.LessOrEqual(twice, isBack ? 2 : 0, $"{name}: there were two of somebody");
            Assert.Less(fastest, 9, $"{name}: they jumped, {where}");
            if (seats[who] >= 0) Assert.IsTrue(walked, $"{name}: they never climbed in");
        }

        yield return Pass("standing", 1.5f, amy);
        seats[amy] = 2;
        yield return Pass("in-the-back", 2.5f, amy);
        (seats[amy], stands[amy]) = (-1, By(0, 1.6f));
        yield return Pass("out-of-the-back", 3, amy);
        seats[amy] = 0;
        yield return Pass("at-the-wheel", 2.5f, amy);
        (seats[amy], stands[amy]) = (-1, By(0, 1.6f));
        yield return Pass("off-the-wheel", 2.5f, amy);
        seats[amy] = 0;
        yield return Pass("back-at-the-wheel", 2.5f, amy);
        stands[bo] = By(3.8f, 0.6f);
        yield return Pass("standing", 1.2f, bo);
        (rolls, seats[bo]) = (0.9f, 3);
        yield return Pass("in-while-it-rolls", 2, bo);
        (seats[amy], stands[amy]) = (-1, By(0, 1.6f));
        yield return Pass("out-while-it-rolls", 0.4f, amy);
        rolls = 0;
        yield return Pass("and-it-stops", 2, amy);

        // The leader's back for them, in the van the street draws.
        (seats[bo], stands[bo]) = (-1, By(0, 1.8f));
        yield return Pass("bo-gets-out", 2.5f, bo);
        typeof(Passersby).GetProperty("Mates").SetValue(people, new[] { new OnlineHouse.MateText { key = leader, leads = true, name = "Leader", how = Passersby.Driving, van = "" } });
        isBack = true;
        yield return Pass("standing", 1.5f, amy);
        Assert.AreSame(people.CrewVan, jobVan.Drawn, "that isn't the leader's van");
        stands[amy] = By(-0.8f, 1.8f);
        yield return Pass("standing", 1.2f, amy);
        seats[amy] = 1;
        yield return Pass("in-with-the-leader", 2.5f, amy);
        (seats[amy], stands[amy]) = (-1, By(0, 1.6f));
        yield return Pass("out-from-the-leader", 2.5f, amy);
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator TheRopesOneMove()
    {
        yield return OnTheStreet(l => true);
        var (street, walker) = (_game.Street, _game.Walker);
        var station = new OnlineHouse.StationText { on = true, rope = true };
        walker.You.Motor.Teleport(Up(Breakout.RopeAt - new V2(0, 1.1f)));
        (walker.You.Yaw, walker.You.Pitch) = (0, 0);
        yield return new WaitForSeconds(1); // for the jail to be put up
        street.Station.Hear(station);
        yield return null;
        Shoot(walker.Eyes, "rope-0");
        var stood = walker.Eyes.transform.position;
        // Asking for it takes a server, so this goes straight to the part that does it.
        Assert.IsTrue((bool)Call(walker, "RunSneaking", station, new RobberInput { Use = true }, walker.Feet, Time.deltaTime), "there's no rope there");
        Assert.IsTrue(Read<bool>(walker, "_onRope"), "they never took hold of it");
        _hands.Now.Move.Direction = Vector2.up;
        yield return Watch(walker, 1, Vector3.Distance(stood, Up(Breakout.RopeAt, 1.6f)), 1.5f);
        Shoot(walker.Eyes, "rope-1");
        Assert.Less(_hop, 0.4f, "the view hopped taking hold");

        _hop = 0;
        float highest = 0;
        for (float t = 0; t < 20 && Read<bool>(walker, "_onRope"); t += 0.5f)
            yield return Watch(walker, 0.5f, 0, 5, () => highest = Mathf.Max(highest, walker.Feet.y));
        _hands.Now.Move.Direction = Vector2.zero;
        Assert.IsFalse(Read<bool>(walker, "_onRope"), "they never got over");
        yield return new WaitForSeconds(0.5f);
        Shoot(walker.Eyes, "rope-2");
        Assert.Greater(highest, Breakout.WallTall - 0.2f, "they went through the wall");
        Assert.Greater(walker.Feet.z, Breakout.RopeEnds.Y - 0.5f, "they came down the wrong side");
        Assert.Less(_hop, 0.5f, "the view hopped on the way over");
    }
}
