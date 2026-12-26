using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    // Getting your tools back out of the evidence room at the jail: in by a side door or the window, and out again before the
    // cops who walk up and down there see you. The same goes for letting somebody from your crew out of a cell. (docs/plan-station.md, steps 2 and 4)
    public sealed partial class StreetPlayer
    {
        const float PicksFor = 3, TakesFor = 2.5f;
        float _stationHeld;
        bool _stationBusy;
        float _pickedAt = -9;

        /// <summary>Working on a lock at the jail, which everybody can see.</summary>
        bool AtLock => _lockedUp ? _picking || _digging || _tying : Time.time - _pickedAt < 0.2f;

        /// <summary>True if there's something to do there, and that's what the keys are for.</summary>
        bool RunStation(RobberInput input, Vector3 here, float dt)
        {
            var station = _street.Station ? _street.Station.Now : null;
            if (Home == null || station == null || here.y > 1.5f) return Release();
            var feet = new System.Numerics.Vector2(here.x, here.z);
            bool inside = Jail.IsInside(feet), back = Jail.IsRestricted(feet);
            if (back && station.box && IsBy(here, Jail.Box, 1.7f, 1.2f))
            {
                Prompt = "Hold to take your tools back";
                if (Holds(input, TakesFor, dt)) TakeTools();
                return true;
            }
            if (back && ByLaundry(input, here)) return true;
            if (RunSneaking(station, input, here, dt)) return true;
            if (IsBy(here, inside ? Jail.InsideWindow : Jail.OutsideWindow, 0.9f, 1.5f, (Jail.InsideWindow + Jail.OutsideWindow) / 2))
            {
                Release();
                Prompt = station.window ? inside ? "Climb out" : "Climb in" : "Break the window";
                if (!input.Use || _stationBusy) return true;
                if (!station.window) OpenStation("window", 0);
                else
                {
                    ClimbThrough(Up(inside ? Jail.OutsideWindow : Jail.InsideWindow, 0.05f));
                }
                return true;
            }
            if (station.mates != 0 && back)
                for (int cell = 0; cell < Jail.Cells; cell++)
                {
                    if ((station.mates & 1 << cell) == 0 || Jail.IsInCell(cell, feet) || !IsBy(here, Jail.CellGate(cell), 1.9f, 1.1f, Jail.CellLock(cell))) continue;
                    Prompt = "Hold to let them out";
                    if (input.UseHeld && _stationHeld == 0 && !_stationBusy) Sounds.PlayFlat("lock_picking");
                    if (input.UseHeld && !_stationBusy) _pickedAt = Time.time;
                    if (Holds(input, Jail.FreeTakes, dt)) FreeCell(cell);
                    return true;
                }
            if ((station.gates & Jail.LobbyGate) == 0 && back && IsBy(here, Jail.LobbyGateAt, 1.7f, 1.2f))
            {
                Release();
                Prompt = "Open the gate";
                if (input.Use && !_stationBusy) OpenStation("gate", Jail.LobbyGate);
                return true;
            }
            var (door, doorAt) = Jail.NearestSideDoor(feet);
            if ((station.gates & door) != 0 || !IsBy(here, doorAt, 1.7f, 1.1f, door == Jail.WestDoor ? Jail.WestLock : Jail.EastLock)) return Release();
            if (inside)
            {
                Release();
                Prompt = "Open the door";
                if (input.Use && !_stationBusy) OpenStation("door", door);
                return true;
            }
            if (Toolbelt.Count(Home.Purse.Belt, Toolbelt.Picks) == 0)
            {
                Release();
                (Looking, LookingDetail) = ("Locked. You need lock picks", "");
                return true;
            }
            Prompt = "Hold to pick the lock";
            if (input.UseHeld && _stationHeld == 0 && !_stationBusy) Sounds.PlayFlat("lock_picking");
            if (input.UseHeld && !_stationBusy) _pickedAt = Time.time;
            if (Holds(input, PicksFor, dt)) OpenStation("door", door);
            return true;
        }

        const float ClimbTime = 0.8f, SillUp = 0.98f; // like a window in a house (RobberPlayer.Climb)
        const float PastGlass = 0.45f; // the wall's model has a pane and a bar in that window for good. Nothing this near is drawn on the way through, and it's narrower than the opening
        float _through = -1; // how far through the window they are, from 0 to 1
        Vector3 _throughFrom, _throughTo, _throughAt;

        void ClimbThrough(Vector3 to)
        {
            (_through, _throughFrom, _throughTo, _throughAt) = (0, _motor.transform.position, to, _motor.transform.position);
            (_canOut, Aiming) = (false, false);
            Sounds.Play("window_climb", _throughFrom);
        }

        /// <summary>Over the sill, and down the other side. True if there's nothing else you can do this frame.</summary>
        bool RunThrough()
        {
            if (_through < 0) return false;
            if (Vector3.Distance(_motor.transform.position, _throughAt) > 0.5f)
            {
                _through = -1; // somebody's put them somewhere else
                Eyes.nearClipPlane = You.Nearest;
                return false;
            }
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            var input = Controls != null ? Controls() : _controls.Read();
            Prompt = OtherPrompt = ToolPrompt = Looking = LookingDetail = null;
            HoldProgress = 0;
            _through = Mathf.Min(1, _through + dt / ClimbTime);
            float t = Mathf.SmoothStep(0, 1, _through);
            // Through the middle of it, wherever they started.
            var sill = Up((Jail.InsideWindow + Jail.OutsideWindow) / 2, 0);
            var at = t < 0.5f ? Vector3.Lerp(_throughFrom, sill, t * 2) : Vector3.Lerp(sill, _throughTo, t * 2 - 1);
            at.y = Mathf.Lerp(_throughFrom.y, _throughTo.y, t) + Mathf.Sin(t * Mathf.PI) * SillUp;
            _motor.Teleport(at);
            _throughAt = at;
            You.Turn(input.Turn);
            Outdoors.Hear(this, false, Dark, dt);
            You.Breathe(false, false, dt);
            Eyes.nearClipPlane = Mathf.Lerp(You.Nearest, PastGlass, Mathf.Min(t, 1 - t) * 5);
            if (_through >= 1)
            {
                _through = -1;
                Sounds.Play("land", at);
                You.Dip(0.05f);
            }
            You.See(dt, climbing: _through >= 0);
            return true;
        }

        /// <summary>Your body's about to be somewhere else close by. The view gets there in one move, as it does out of a van.</summary>
        void EaseOver() => You.Cab.GetOut();

        bool Release()
        {
            _stationHeld = 0;
            return false;
        }

        bool Holds(RobberInput input, float takes, float dt)
        {
            _stationHeld = input.UseHeld && !_stationBusy ? _stationHeld + dt : 0;
            HoldProgress = Mathf.Clamp01(_stationHeld / takes);
            if (_stationHeld < takes) return false;
            _stationHeld = 0;
            return true;
        }

        /// <summary>Near enough to one spot, and looking at it, or at another one.</summary>
        bool IsBy(Vector3 here, System.Numerics.Vector2 spot, float near, float height, System.Numerics.Vector2? at = null)
        {
            var looks = at ?? spot;
            return Vector2.Distance(new Vector2(here.x, here.z), new Vector2(spot.X, spot.Y)) < near && Vector3.Angle(Eyes.transform.forward, new Vector3(looks.X, height, looks.Y) - Eyes.transform.position) < 50;
        }

        async void OpenStation(string what, int gates)
        {
            _stationBusy = true;
            try
            {
                await Home.OpenStation(what);
                if (!this) return;
                _street.Station.Opened(what, gates); // everybody else hears about it with the next news
                if (what is "door" or Breakout.Charge or Breakout.Snip or Breakout.YardGate || what.StartsWith("north")) Freed(); // which counts what's left on the belt
            }
            catch (System.Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                if (this) Tell(Online.Explain(e));
            }
            finally
            {
                _stationBusy = false;
            }
        }

        async void FreeCell(int cell)
        {
            _stationBusy = true;
            try
            {
                await Home.FreeCell(cell);
                if (this) _street.Station.Freed(cell);
            }
            catch (System.Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                if (this) Tell(Online.Explain(e));
            }
            finally
            {
                _stationBusy = false;
            }
        }

        async void TakeTools()
        {
            _stationBusy = true;
            try
            {
                var (took, more) = await Home.TakeEvidence();
                if (!this) return;
                Sounds.PlayFlat("tool_switch");
                Tell($"You've got {took} back.{(more ? " There's no room for the rest." : "")}");
                if (!more) _street.Station.Emptied();
                Freed();
            }
            catch (System.Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                if (this) Tell(Online.Explain(e));
            }
            finally
            {
                _stationBusy = false;
            }
        }
    }
}
