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
}
