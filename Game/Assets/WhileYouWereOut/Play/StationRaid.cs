using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    // Getting your tools back out of the evidence room at the police station: in by the side door or the window, and out again before the
    // cop who walks up and down there sees you. The same goes for letting somebody from your crew out of a cell. (docs/plan-station.md, steps 2 and 4)
    public sealed partial class StreetPlayer
    {
        const float PicksFor = 3, TakesFor = 2.5f;
        float _stationHeld;
        bool _stationBusy;
        float _pickedAt = -9;

        /// <summary>Working on a lock at the station, which everybody can see.</summary>
        bool AtLock => _lockedUp ? _picking : Time.time - _pickedAt < 0.2f;

        /// <summary>True if there's something to do there, and that's what the keys are for.</summary>
        bool RunStation(RobberInput input, Vector3 here, float dt)
        {
            var station = _street.Station ? _street.Station.Now : null;
            if (Home == null || station == null || here.y > 1.5f) return Release();
            bool inside = PoliceStation.IsInside(here.x, here.z);
            if (inside && PoliceStation.IsRestricted(new System.Numerics.Vector2(here.x, here.z)) && station.box && IsBy(here, PoliceStation.Box, 1.7f, 1.2f))
            {
                Prompt = "Hold to take your tools back";
                if (Holds(input, TakesFor, dt)) TakeTools();
                return true;
            }
            if (IsBy(here, inside ? PoliceStation.InsideWindow : PoliceStation.OutsideWindow, 0.9f, 1.5f, new System.Numerics.Vector2(PoliceStation.SideDoor.X, PoliceStation.WindowZ)))
            {
                Release();
                Prompt = station.window ? inside ? "Climb out" : "Climb in" : "Break the window";
                if (!input.Use || _stationBusy) return true;
                if (!station.window) OpenStation("window");
                else
                {
                    var to = inside ? PoliceStation.OutsideWindow : PoliceStation.InsideWindow;
                    _motor.Teleport(new Vector3(to.X, 0.05f, to.Y));
                    Jolt.Flash(Color.black, 0.3f);
                    Sounds.PlayFlat("window_climb");
                }
                return true;
            }
            if (station.mates != 0 && here.z > PoliceStation.HallAt && here.z < PoliceStation.CellsAt)
                for (int cell = 0; cell < PoliceStation.Cells; cell++)
                {
                    if ((station.mates & 1 << cell) == 0 || !IsBy(here, PoliceStation.CellGate(cell), 1.9f, 1.1f, PoliceStation.CellLock(cell))) continue;
                    Prompt = "Hold to let them out";
                    if (input.UseHeld && _stationHeld == 0 && !_stationBusy) Sounds.PlayFlat("lock_picking");
                    if (input.UseHeld && !_stationBusy) _pickedAt = Time.time;
                    if (Holds(input, PoliceStation.FreeTakes, dt)) FreeCell(cell);
                    return true;
                }
            var gate = new System.Numerics.Vector2(PoliceStation.LobbyGateX, PoliceStation.HallAt);
            if ((station.gates & PoliceStation.LobbyGate) == 0 && here.z > PoliceStation.HallAt && IsBy(here, gate, 1.7f, 1.2f))
            {
                Release();
                Prompt = "Open the gate";
                if (input.Use && !_stationBusy) OpenStation("gate");
                return true;
            }
            if (station.door || !IsBy(here, PoliceStation.SideDoor, 1.7f, 1.1f, PoliceStation.SideDoorLock)) return Release();
            if (inside)
            {
                Release();
                Prompt = "Open the door";
                if (input.Use && !_stationBusy) OpenStation("door");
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
            if (Holds(input, PicksFor, dt)) OpenStation("door");
            return true;
        }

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

        async void OpenStation(string what)
        {
            _stationBusy = true;
            try
            {
                await Home.OpenStation(what);
                if (!this) return;
                _street.Station.Opened(what); // everybody else hears about it with the next news
                if (what == "door") Freed(); // which counts what's left on the belt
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
