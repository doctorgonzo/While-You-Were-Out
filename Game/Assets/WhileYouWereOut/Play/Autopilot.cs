using System;
using System.Collections;
using System.IO;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>Plays the prototype house by itself, through the same controls a person has. For testing.</summary>
    public sealed class Autopilot : IRobberControls
    {
        public const string RouteKey = "WhileYouWereOut.Autopilot", ShotsKey = "WhileYouWereOut.Shots";

        readonly Prototype _game;
        readonly string _shots;
        RobberInput _input;

        public bool Done { get; private set; }
        public string Problem { get; private set; }

        /// <summary>route is full, shock or pit. Pictures are saved if a folder is given.</summary>
        public Autopilot(Prototype game, string route, string shots = null)
        {
            _game = game;
            _shots = shots;
            game.StartCoroutine(Run(route));
        }

        /// <summary>The run asked for from the editor's menu, or null to let a person play.</summary>
        public static Autopilot FromEditor(Prototype game)
        {
#if UNITY_EDITOR
            string route = UnityEditor.SessionState.GetString(RouteKey, "");
            string shots = UnityEditor.SessionState.GetString(ShotsKey, "");
            if (route != "") return new Autopilot(game, route, shots == "" ? null : shots);
#endif
            return null;
        }

        public RobberInput Read()
        {
            var input = _input;
            _input.Turn = Vector2.zero;
            _input.Move.Jump = _input.Use = _input.Swing = _input.Drop = _input.Light = false;
            return input;
        }

        BreakIn Job => _game.BreakIn;
        Vector3 Here => Frame.InHouse(_game.Player.transform.position).ToUnity(); // everything it does is in the house's terms, whichever way that faces
        HouseFrame Frame => _game.Player.Frame;

        IEnumerator Run(string route)
        {
            yield return null;
            yield return null;
            yield return route switch { "shock" => Shock(), "pit" => Pit(), _ => Full() };
            if (Problem == null)
            {
                float limit = 6;
                while (!_game.Tapes && (limit -= Time.deltaTime) > 0) yield return null;
                if (!_game.Tapes) Problem = "The tapes never opened";
                else if (_shots != null) yield return ShootTapes();
            }
            Done = true;
            Debug.Log(Problem != null ? "Autopilot problem: " + Problem : $"Autopilot finished {route}: {Job.Outcome}, ${Job.StolenValue}");
        }

        IEnumerator Full()
        {
            yield return Shoot("01-street");
            yield return WalkTo(4.5f, 0.9f);
            yield return LookAt(new Vector3(5f, 0.9f, 7f));
            yield return Shoot("02-casing");
            yield return Enter();
            yield return LookAt(new Vector3(9, 0.6f, 11));
            yield return Shoot("03-hall");

            // Past the plate, over the pit, and into the vault.
            yield return WalkTo(9.5f, 8.2f);
            yield return RunAndJump(new Vector3(9.5f, 0, 11.6f), z => z > 9.75f);
            yield return LookAt(Job.House.Cameras[2].Position.ToUnity());
            yield return Shoot("04-hall-camera");
            yield return Swing();
            Check(Job.StateOf(EntityKind.Camera, 2) == 1, "Couldn't smash the hall camera");
            yield return WalkTo(12.2f, 11.3f);
            yield return LookAt(new Vector3(12.35f, 0.7f, 11.87f));
            _input.UseHeld = true;
            yield return new WaitForSeconds(1.2f);
            yield return Shoot("05-vault");
            yield return new WaitForSeconds(2);
            _input.UseHeld = false;
            Check(Job.StateOf(EntityKind.Loot, 6) == LootState.Pocketed, "Couldn't take the vault cash");
            yield return WalkTo(9.5f, 12.4f);
            yield return RunAndJump(new Vector3(9.5f, 0, 9.2f), z => z < 11.25f);

            // Into the living room, over the plate.
            yield return WalkTo(9.4f, 6.5f);
            yield return WalkTo(7.2f, 6.5f);
            Check(Job.StateOf(EntityKind.ElectricFloor, 0) == 1, "The plate didn't turn the floor on");
            yield return WalkTo(7f, 4.4f);
            yield return LookAt(Job.House.Cameras[1].Position.ToUnity());
            yield return Swing();
            Check(Job.StateOf(EntityKind.Camera, 1) == 1, "Couldn't smash the living room camera");
            yield return WalkTo(7f, 6.5f);
            yield return WalkTo(5.3f, 6.75f);
            yield return LookAt(new Vector3(5.3f, 0.75f, 7.6f));
            yield return Use();
            Check(Job.Held == 0, "Couldn't take the TV");
            yield return Shoot("06-tv");

            // Nobody jumps with a TV, so toss it over the live floor and follow it.
            yield return WalkTo(7.2f, 6.5f);
            yield return WalkTo(9.5f, 6.5f);
            yield return WalkTo(9.5f, 5.3f);
            yield return LookAt(new Vector3(9.5f, 0, 3.55f));
            yield return Shoot("07-electric-floor");
            _input.Drop = true;
            yield return new WaitForSeconds(0.3f);
            Check(Job.Held < 0 && Job.States[1].Position.Z < 4, $"The TV landed at {Job.States[1].Position}, not past the electric floor");
            yield return WalkTo(8.5f, 6.8f);
            yield return RunAndJump(new Vector3(8.5f, 0, 3.4f), z => z < 5.2f);
            yield return LookAt(Job.States[1].Position.ToUnity() + Vector3.up * 0.25f);
            yield return Use();
            Check(Job.Held == 0, "Couldn't pick the TV back up");
            yield return WalkTo(8.5f, 3.5f);
            yield return WalkTo(8.5f, 1f);
            yield return WalkTo(5f, -3.7f);
            yield return LookAt(new Vector3(4.5f, 1.2f, -5));
            yield return Use();
            Check(Job.StateOf(EntityKind.Loot, 0) == LootState.InVan, "Couldn't load the van");

            // Break a window and climb in and out, then leave.
            yield return WalkTo(6.5f, 1.9f);
            yield return LookAt(new Vector3(6.5f, 1.5f, 3));
            yield return Swing();
            Check(Job.StateOf(EntityKind.Window, 1) == 1, "Couldn't break the window");
            yield return Use();
            yield return new WaitForSeconds(1.2f);
            Check(Job.House.IsInside(Here.ToRules()), "Couldn't climb in");
            yield return LookAt(new Vector3(6.5f, 1.5f, 3));
            yield return Use();
            yield return new WaitForSeconds(1.2f);
            Check(!Job.House.IsInside(Here.ToRules()), "Couldn't climb out");
            yield return WalkTo(5f, -3.7f);
            yield return LookAt(new Vector3(4.5f, 1.2f, -5));
            yield return Shoot("08-van");
            _input.UseHeld = true;
            yield return new WaitForSeconds(1);
            _input.UseHeld = false;
            Check(Job.Outcome == Outcome.Escaped, "Couldn't drive off");
            yield return new WaitForSeconds(0.8f);
            yield return Shoot("09-got-away");
        }

        IEnumerator Shock()
        {
            yield return Enter();
            yield return WalkTo(9.4f, 6.5f);
            yield return WalkTo(8.5f, 6.5f);
            yield return WalkTo(8.5f, 4.4f);
            Check(Job.CauseOfDeath == "Electrocuted", "Walked over a live floor and lived");
        }

        IEnumerator Pit()
        {
            yield return Enter();
            yield return WalkTo(9.5f, 8.5f);
            yield return WalkTo(9.5f, 10.5f);
            yield return new WaitForSeconds(1);
            Check(Job.CauseOfDeath == "Fell in the pit", "Walked into the pit and lived");
        }

        IEnumerator Enter()
        {
            yield return WalkTo(8.5f, 1.5f);
            yield return LookAt(new Vector3(8.5f, 1.2f, 3));
            yield return Use();
            yield return new WaitForSeconds(0.5f);
            yield return WalkTo(8.5f, 3.6f);
            yield return WalkTo(9.5f, 3.7f);
            yield return WalkTo(9.5f, 5.5f);
        }

        IEnumerator ShootTapes()
        {
            var screen = _game.Tapes;
            screen.Playing = false;
            for (int i = 0; i < screen.Tapes.Count; i++)
            {
                screen.Select(i);
                var seen = screen.Tapes[i].Frames.FindAll(f => f.SawRobber);
                if (seen.Count > 0) screen.Seek(seen[seen.Count * 2 / 3].Time);
                yield return new WaitForSeconds(0.3f);
                yield return Shoot("1" + i + "-tape-" + screen.Tapes[i].Name.Replace(' ', '-').ToLowerInvariant());
            }
            screen.Seek(screen.Tapes[screen.Selected].Length);
            yield return new WaitForSeconds(0.2f);
            yield return Shoot("19-tape-end");
        }

        void Check(bool ok, string problem)
        {
            if (!ok) Problem ??= $"{problem} (at {Here}, {Job.Time:0.0}s, prompt \"{_game.Player.Prompt}\", {Job.CauseOfDeath})";
        }

        bool Stopped => Problem != null || Job.Over;

        IEnumerator WalkTo(float x, float z)
        {
            float limit = 12;
            var goal = new Vector3(x, 0, z);
            while (!Stopped)
            {
                var to = Vector3.ProjectOnPlane(goal - Here, Vector3.up);
                if (to.magnitude < 0.12f) break;
                Aim(to, 0);
                _input.Move.Direction = Vector2.up * Mathf.Clamp(to.magnitude * 3, 0.3f, 1);
                if ((limit -= Time.deltaTime) < 0)
                {
                    Check(false, $"Got stuck walking to {x}, {z}");
                    break;
                }
                yield return null;
            }
            _input.Move.Direction = Vector2.zero;
            yield return null;
        }

        IEnumerator RunAndJump(Vector3 toward, Func<float, bool> takeOff)
        {
            bool jumped = false;
            float limit = 5;
            _input.Move.Sprint = true;
            while (!Stopped)
            {
                var to = Vector3.ProjectOnPlane(toward - Here, Vector3.up);
                if (to.magnitude < 0.25f) break;
                Aim(to, 0);
                _input.Move.Direction = Vector2.up;
                if (!jumped && takeOff(Here.z)) _input.Move.Jump = jumped = true;
                if ((limit -= Time.deltaTime) < 0)
                {
                    Check(false, "Got stuck jumping");
                    break;
                }
                yield return null;
            }
            _input.Move.Sprint = false;
            _input.Move.Direction = Vector2.zero;
            yield return new WaitForSeconds(0.2f);
        }

        IEnumerator LookAt(Vector3 point)
        {
            if (Stopped) yield break;
            yield return new WaitForSeconds(0.1f);
            for (int i = 0; i < 2; i++)
            {
                var to = point - Frame.InHouse(_game.Player.Eyes.transform.position).ToUnity();
                Aim(to, -Mathf.Asin(to.normalized.y) * Mathf.Rad2Deg);
                yield return null;
                yield return null;
            }
        }

        void Aim(Vector3 direction, float pitch)
        {
            float yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            _input.Turn = new Vector2(Mathf.DeltaAngle(_game.Player.Yaw, Frame.WorldYaw(yaw)), pitch - _game.Player.Pitch);
        }

        IEnumerator Use()
        {
            if (Stopped) yield break;
            _input.Use = true;
            yield return new WaitForSeconds(0.2f);
        }

        IEnumerator Swing()
        {
            if (Stopped) yield break;
            _input.Swing = true;
            yield return new WaitForSeconds(0.6f);
        }

        IEnumerator Shoot(string name)
        {
            if (_shots == null || Problem != null) yield break;
            Directory.CreateDirectory(_shots);
            yield return null;
            ScreenCapture.CaptureScreenshot(Path.Combine(_shots, name + ".png"));
            yield return null;
            yield return null;
        }
    }
}
