using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    // The other ways out of the jail, and what a crew can do there: somebody's uniform, the sheets over the wall, the charge, the fence, the
    // lever, the breaker, and the gates that take picks. The server counts all of it. (docs/plan-jailbreak.md, steps 2 to 4)
    public sealed partial class StreetPlayer
    {
        const float FlashFor = 0.4f;

        readonly TapOrHold _bunkKey = new TapOrHold();
        bool _tying, _onRope, _wasChanged, _wasKnown, _wasLit, _onKey;
        float _rope, _nextGrunt, _nextStep;

        void NewToSneaking() => (_tying, _onRope, _wasChanged, _wasKnown, _wasLit, _rope) = (false, false, false, false, false, 0);

        /// <summary>A tap sits down, and holding it ties the sheets together. True while they're tying.</summary>
        bool TieSheets(OnlineHouse.CellText cell, RobberInput input, Vector3 here, out bool tapped)
        {
            var feet = new System.Numerics.Vector2(here.x, here.z);
            // The server takes somebody by the gate, or by the poster, to be busy with that.
            bool can = !_bunk && !cell.rope && cell.tries > 0 && System.Numerics.Vector2.Distance(feet, Jail.CellGate(cell.cell)) > Jail.PickReach && !(Vents.Has(cell.cell) && cell.dug < 1 && System.Numerics.Vector2.Distance(feet, Vents.Hole(cell.cell)) < Vents.Reach + 0.2f);
            _bunkKey.Run(input.Use, _onKey && !input.UseHeld, can, Time.time);
            _onKey = input.UseHeld;
            tapped = _bunkKey.Tapped;
            _tying = can && _bunkKey.Holding;
            if (can) Prompt = "Sit down, or hold to tie sheets";
            if (_tying) HoldProgress = cell.tied;
            if (_tying) Work("sheet_knot", 1.3f, here);
            return _tying;
        }

        /// <summary>The noise something makes every so often, for as long as it's going on.</summary>
        void Work(string sound, float every, Vector3 at)
        {
            if (Time.time < _nextGrunt) return;
            _nextGrunt = Time.time + every;
            Sounds.PlayVaried(sound, at + Vector3.up * 0.8f, 0.7f);
        }

        /// <summary>On your way out of there. True if that's what the key's for.</summary>
        bool RunSneaking(OnlineHouse.StationText station, RobberInput input, Vector3 here, float dt)
        {
            var me = Told is { open: true } out_ ? out_ : null;
            if (me != null)
            {
                bool changed = me.changed >= 1;
                if (changed && !_wasChanged)
                {
                    Tell("Walk. Stay away from the cops.");
                    Sounds.PlayFlat("locker_shut");
                }
                if (me.known && !_wasKnown)
                {
                    Tell("\"Hey. You don't work here.\"");
                    if (_street.Station) _street.Station.Say("jail_guard_hey", here);
                }
                (_wasChanged, _wasKnown) = (changed, me.known);
                if (!changed && IsBy(here, Breakout.Lockers, Breakout.LockersReach, 1.2f, Breakout.Lockers + new System.Numerics.Vector2(0, 0.4f)))
                {
                    Prompt = "Hold to put on a uniform";
                    HoldProgress = me.changed;
                    if (!input.UseHeld) return true;
                    if (_nextGrunt < Time.time - 1) Sounds.PlayFlat("locker_open");
                    _pickedAt = Time.time;
                    Work("uniform_change", 3, here);
                    return true;
                }
                if (!me.rope && IsBy(here, Breakout.Pile, Breakout.PileReach, 0.3f))
                {
                    Prompt = "Hold to tie sheets together";
                    HoldProgress = me.tied;
                    if (!input.UseHeld) return true;
                    _pickedAt = Time.time;
                    Work("sheet_knot", 1.3f, here);
                    return true;
                }
                if (me.rope && !station.rope && IsBy(here, Breakout.RopeAt, Breakout.RopeReach, 2.5f, Breakout.RopeEnds))
                {
                    Release();
                    Prompt = "Hang the sheets";
                    if (input.Use && !_stationBusy) OpenStation("rope", 0);
                    return true;
                }
            }
            if (station.rope && IsBy(here, Breakout.RopeAt, Breakout.RopeReach, 2.5f, Breakout.RopeEnds))
            {
                Release();
                Prompt = "Climb";
                if (input.Use) (_onRope, _rope, _yaw, _pitch) = (true, 0.05f, 0, 20);
                return true;
            }
            int which = Breakout.WorkAt(new System.Numerics.Vector2(here.x, here.z));
            if (which < 0) return false;
            var (what, at, takes, gate, tool, prompt) = Breakout.Works[which];
            if (gate != 0 && (station.gates & gate) != 0 || !IsBy(here, at, Breakout.Reach, 1.1f)) return false;
            string no = what switch
            {
                Breakout.Charge when station.fuse > 0 => "Run!",
                Breakout.Lever when !station.lever => "Locked, for now",
                Breakout.Breaker when station.dark > 0 => "The power's out",
                _ => tool != null && Toolbelt.Count(Home.Purse.Belt, tool) == 0 ? $"You need {Toolbelt.Find(tool).One}" : null,
            };
            if (no != null)
            {
                Release();
                (Looking, LookingDetail) = (no, "");
                return true;
            }
            Prompt = prompt;
            if (takes <= 0)
            {
                Release();
                if (input.Use && !_stationBusy) OpenStation(what, gate);
                return true;
            }
            if (input.UseHeld && !_stationBusy)
            {
                _pickedAt = Time.time;
                if (tool == Toolbelt.Picks && _stationHeld == 0) Sounds.PlayFlat("lock_picking");
                if (tool == Toolbelt.Cutters) Work("wire_cut", 1.2f, here);
            }
            if (!Holds(input, takes, dt)) return true;
            if (what == Breakout.Lever) Sounds.PlayFlat("breaker_throw");
            OpenStation(what, what == Breakout.Charge ? 0 : gate);
            return true;
        }

        /// <summary>Up the wall, over it, and down the other side. True if there's nothing else you can do this frame.</summary>
        bool RunRope()
        {
            if (!_onRope) return false;
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            var input = Controls != null ? Controls() : _controls.Read();
            Prompt = OtherPrompt = ToolPrompt = Looking = LookingDetail = null;
            HoldProgress = 0;
            (_canOut, Aiming) = (false, false);
            _yaw = Mathf.Repeat(_yaw + input.Turn.x, 360);
            _pitch = Mathf.Clamp(_pitch + input.Turn.y, -85, 85);
            float goes = input.Move.Direction.y;
            // Once they're at the top, there's only one way left.
            _rope += _rope >= Breakout.ClimbUp - 1.2f ? dt : goes * dt * (goes < 0 ? 2 : 1);
            if (Mathf.Abs(goes) > 0.1f && _rope < Breakout.ClimbUp) Work("sheet_climb", 0.9f, _motor.transform.position);
            Prompt = _rope < Breakout.ClimbUp - 1.2f ? "Climb" : null;
            HoldProgress = Mathf.Clamp01(_rope / Breakout.ClimbUp);
            if (_rope <= 0 || _rope >= Breakout.ClimbTakes)
            {
                _onRope = false;
                bool over = _rope > 0;
                _motor.Teleport(Up(over ? Breakout.RopeEnds : Breakout.RopeAt, 0.05f));
                if (over && Told != null) Tell("You're over. Run.");
                return false;
            }
            var (at, y) = Breakout.OnRope(_rope);
            _motor.Teleport(Up(at, y + 0.03f));
            Eyes.transform.SetPositionAndRotation(Up(at, y + Rules.BreakIn.EyeHeight), Quaternion.Euler(_pitch, _yaw, 0));
            Outdoors.Hear(this, false, Dark, dt);
            MindTheLight();
            return true;
        }

        /// <summary>You'd know it if one of those was on you.</summary>
        void MindTheLight()
        {
            var feet = new System.Numerics.Vector2(Feet.x, Feet.z);
            var station = _street.Station;
            bool lit = station && Told is { open: true } && station.Lights && (Jail.IsInside(feet) && Jail.IsOutdoors(feet) || Breakout.IsBehindTheWall(feet)) && Breakout.IsLit(feet, station.Town);
            if (lit && !_wasLit)
            {
                Sounds.PlayFlat("searchlight_on");
                Jolt.Flash(new Color(1, 0.97f, 0.85f, 0.5f), FlashFor);
                Tell("The light's on you. Move.");
            }
            _wasLit = lit;
        }

        /// <summary>Whoever looks in on solitary. You only ever hear them.</summary>
        void ListenForThem(OnlineHouse.CellText cell)
        {
            if (cell.cell != Jail.Solitary || !_street.Station || _crawling) return;
            float until = Vents.UntilHatch(_street.Station.Town);
            if (until >= Vents.HearsThem || Time.time < _nextStep) return;
            var door = Up(Jail.CellGate(cell.cell), 0) + Vector3.back * (0.6f + until);
            if (until > 0)
            {
                _nextStep = Time.time + 0.45f;
                Sounds.Play("officer_step", door);
                return;
            }
            _nextStep = Time.time + Vents.HatchOpen + 0.5f;
            Sounds.Play("locker_open", door + Vector3.up * 1.5f);
        }
    }
}
