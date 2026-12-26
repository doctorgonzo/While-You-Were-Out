using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WhileYouWereOut.Play;
using WhileYouWereOut.Rules;

/// <summary>How long going in and out takes, and the oldest tests again in a house that's sideways to the world. (docs/plan-seamless.md, step 3)</summary>
public sealed class DoorTests
{
    // Nobody wrote down what it was before. The worst of the runs since, on the slow laptop, was 243 ms, with models loading.
    const float SlowestFrame = 0.25f;
    const float Sideways = 90;
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    readonly List<GameObject> _made = new List<GameObject>();
    Prototype _game;
    Neighborhood.Lot _lot;

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (_game)
        {
            foreach (var part in new Component[] { _game.Tapes, _game.View, _game.Player, _game.Surveillance, _game.Walker, _game.Street })
                if (part) Object.Destroy(part.gameObject);
            Object.Destroy(_game.gameObject);
        }
        foreach (var made in _made) Object.Destroy(made);
        _made.Clear();
        yield return null;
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

    static IEnumerator Until(System.Func<bool> done, float limit)
    {
        for (float end = Time.realtimeSinceStartup + limit; !done() && Time.realtimeSinceStartup < end;) yield return null;
    }

    // How long it takes

    /// <summary>In and out of a house, and then a shop. Neither's allowed to stop the game for long enough to notice much.</summary>
    [UnityTest, Timeout(100000)]
    public IEnumerator GoingInNeverTakesTooLong([Values] bool shop)
    {
        AudioListener.volume = 0;
        void Call(string name, params object[] with) => typeof(Prototype).GetMethod(name, Hidden).Invoke(_game, with);
        var hands = new Hands();
        _game = new GameObject("Prototype").AddComponent<Prototype>();
        _game.Controls = hands;
        yield return null;
        Call("ClearAway");
        _game.FixedHour = 12;
        Call("OpenStreet", new HouseLayout(), null);
        yield return null;
        _lot = _game.Street.Lots.First(l => !l.IsMine && l.House.TryGetFrontDoor(out _, out _) && (shop ? l.House.Business?.IsOpenAt(12) == true : l.House.Business == null));
        _lot.House.TryGetFrontDoor(out var door, out _);
        var step = _lot.Doorstep;
        var away = Vector3.ProjectOnPlane(step - _lot.ToStreet(door.Center.ToUnity()), Vector3.up).normalized;
        var (at, turned) = Parking.Outside(_game.Street.NumberOf(_lot));
        typeof(Prototype).GetField("_parked", Hidden).SetValue(_game, new StreetPlayer.Pose { At = new Vector3(at.X, 0, at.Y), Yaw = turned });
        Call("GoWalking", null, new StreetPlayer.Pose { At = step + away * 1.5f, Yaw = Quaternion.LookRotation(-away).eulerAngles.y, Pitch = 5 });
        _game.Walker.Controls = hands.Read;
        yield return null;
        // The street's still going up when it opens, and that isn't the door's doing.
        var street = _game.Street;
        yield return Until(() => street.IsUpWithin(60), 30);
        yield return new WaitForSeconds(1);

        float worst = 0;
        bool Watched(bool done)
        {
            worst = Mathf.Max(worst, Time.unscaledDeltaTime);
            return done;
        }
        hands.Now.Move.Direction = Vector2.up;
        yield return Until(() => Watched(!_game.Walker || _game.Walker.Prompt == "Open"), 10);
        hands.Now.Use = _game.Walker;
        yield return Until(() => Watched(_game.Player && _game.BreakIn.House.IsInside(_game.Player.Spot)), 15);
        Assert.IsTrue(_game.Player && _game.BreakIn.House.IsInside(_game.Player.Spot), "couldn't walk in");
        for (float end = Time.realtimeSinceStartup + 1; Time.realtimeSinceStartup < end; Watched(false)) yield return null;
        Debug.Log($"door test, {(shop ? "shop" : "house")}: {worst * 1000:0} ms for the slowest frame going in");
        Assert.Less(worst, SlowestFrame, "going in stopped the game");
        if (!shop) yield break; // walking out of a robbery is something else

        worst = 0;
        hands.Now.Use = false;
        hands.Now.Move.Direction = Vector2.down;
        yield return Until(() => Watched(_game.Walker), 12);
        hands.Now.Move.Direction = Vector2.zero;
        Assert.IsTrue(_game.Walker, "couldn't walk out again");
        for (float end = Time.realtimeSinceStartup + 1.5f; Time.realtimeSinceStartup < end; Watched(false)) yield return null;
        Debug.Log($"door test, shop: {worst * 1000:0} ms for the slowest frame coming out");
        Assert.Less(worst, SlowestFrame, "coming out stopped the game");
    }

    // Sideways

    /// <summary>The practice house, turned to face another way and put somewhere else before anybody's moved.</summary>
    IEnumerator Play(string route)
    {
        AudioListener.volume = 0;
        _game = new GameObject("Prototype").AddComponent<Prototype>();
        var pilot = new Autopilot(_game, route);
        _game.Controls = pilot;
        yield return Until(() => _game.Player, 5); // the pilot waits two frames
        Assert.IsTrue(_game.Player, "the job never started");
        _game.View.transform.SetPositionAndRotation(new Vector3(300, 0, -40), Quaternion.Euler(0, Sideways, 0));
        var frame = _game.View.Frame;
        typeof(RobberPlayer).GetProperty(nameof(RobberPlayer.Frame)).GetSetMethod(true).Invoke(_game.Player, new object[] { frame });
        _game.Player.You.Stand(frame.InWorld(_game.BreakIn.House.Start));
        _game.Player.Face(frame.WorldYaw(0));
        Physics.SyncTransforms();
        yield return Until(() => pilot.Done, 150);
        Assert.IsNull(pilot.Problem, pilot.Problem);
        Assert.IsTrue(pilot.Done, "ran out of time");
    }

    [UnityTest, Timeout(200000)]
    public IEnumerator AWholeRobberyWorksSideways()
    {
        yield return Play("full");
        Assert.AreEqual(Outcome.Escaped, _game.BreakIn.Outcome);
        CollectionAssert.AreEquivalent(new[] { "TV", "Vault cash" }, _game.BreakIn.Stolen.Select(l => l.Name));
        foreach (var tape in _game.Tapes.Tapes) Assert.IsTrue(tape.Frames.Any(f => f.SawRobber), tape.Name + " never saw the burglar");
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator ALiveFloorKillsSideways()
    {
        yield return Play("shock");
        Assert.AreEqual(Outcome.Died, _game.BreakIn.Outcome);
    }

    [UnityTest, Timeout(100000)]
    public IEnumerator ThePitKillsSideways()
    {
        yield return Play("pit");
        Assert.AreEqual(Outcome.Died, _game.BreakIn.Outcome);
    }

    /// <summary>Every running jump over a gap this wide, from all along its near edge. Returns how many made it.</summary>
    int Clears(int tiles, float frame)
    {
        var turn = Quaternion.Euler(0, Sideways, 0);
        var middle = new Vector3(500, 0, 0);
        foreach (float z in new[] { -2.5f, tiles + 2.5f })
        {
            var box = Look.Box("Edge", null, middle + turn * new Vector3(0, -1.5f, z), new Vector3(3, 3, 5), Color.gray);
            box.transform.rotation = turn;
            _made.Add(box);
        }
        Physics.SyncTransforms();
        int cleared = 0;
        for (float takeOff = -0.6f; takeOff <= 0.3f; takeOff += 0.05f)
        {
            var motor = RobberMotor.Create(middle + turn * new Vector3(0, 0.02f, -2.5f));
            Vector3 Here() => Quaternion.Inverse(turn) * (motor.transform.position - middle);
            bool jumped = false;
            for (float t = 0; t < 3; t += frame)
            {
                bool jump = !jumped && Here().z >= takeOff && motor.Grounded;
                jumped |= jump;
                motor.Step(new MoveInput { Direction = Vector2.up, Sprint = true, Jump = jump }, Sideways, frame);
                if (Here().z > tiles + 1 || Here().y < -1.5f) break;
            }
            if (Here().z > tiles + 1 && Here().y > -0.1f) cleared++;
            Object.DestroyImmediate(motor.gameObject);
        }
        return cleared;
    }

    [UnityTest]
    public IEnumerator ARunningJumpClearsOneTileSideways([Values(30, 60, 144)] int fps)
    {
        yield return null;
        Assert.Greater(Clears(1, 1f / fps), 5, "a decent run-up should make it");
    }

    [UnityTest]
    public IEnumerator ARunningJumpNeverClearsTwoTilesSideways([Values(30, 60, 144)] int fps)
    {
        yield return null;
        Assert.AreEqual(0, Clears(2, 1f / fps));
    }
}
