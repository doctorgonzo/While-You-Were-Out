using System.Collections.Generic;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The van outside the house you're robbing. Parked, it's part of the house, with its doors open and the loot in it. With somebody at the
    /// wheel it's the street's: your own, or the crew leader's. They're never both there. (docs/plan-seamless.md, step 4)
    /// </summary>
    public sealed class VanOnJob
    {
        readonly BreakIn _job;
        readonly HouseView _view;
        readonly Neighborhood _street;
        readonly Passersby _others;
        JobVan _told; // where the rules had it after the last time it moved

        public VanOnJob(BreakIn job, HouseView view, Neighborhood street, Passersby others) => (_job, _view, _street, _others) = (job, view, street, others);

        /// <summary>The leader's driving it, or has gone off in it.</summary>
        bool TheyreOut => _others && _others.Leader != null && (_others.LeaderDrives || BreakIn.IsAway(_job.VanOf(_job.Me)));

        /// <summary>Whichever one there is to look at. Null while the crew's can't be seen.</summary>
        public Transform Drawn => _job.Me.Seat == 0 && _street.Van ? _street.Van.transform : TheyreOut && _others.CrewVan ? _others.CrewVan : _view.Van;

        /// <summary>Your own, while you're driving it.</summary>
        public YourVan Mine => _street.Van;

        /// <summary>What's on in it, or -1.</summary>
        public int Radio => _job.Me.Seat == 0 ? _station : _job.Me.Seat > 0 && TheyreOut ? _others.CrewRadio : -1;

        int _station;
        public void Retune() => _station = Stations.Last = (_station + 1) % Stations.Count;

        /// <summary>Out on the street, where the rules have it.</summary>
        public StreetPlayer.Pose At => Pose(_job.VanOf(_job.Me));

        StreetPlayer.Pose Pose(JobVan van) =>
            new StreetPlayer.Pose { At = _street.transform.InverseTransformPoint(_view.Frame.InWorld(van.At)), Yaw = Mathf.Repeat(_view.Frame.WorldYaw(van.Yaw) - _street.transform.eulerAngles.y, 360) };

        /// <summary>Your own, brought out for you to drive.</summary>
        public void TakeWheel()
        {
            (_told, _station) = (_job.VanOf(_job.Me), Stations.Last);
            var van = _street.ParkVan(Pose(_told));
            StreetPlayer.SetDriver(van.transform, true, Skins.OnJob);
            Show();
        }

        /// <summary>And left where it's stopped, with the doors open again.</summary>
        public void LeaveWheel()
        {
            if (_street.Van) _street.Van.PutAway();
            Show();
        }

        /// <summary>One frame at the wheel. The rules hear where it's got to, and if it couldn't have, it hasn't.</summary>
        public void Drive(RobberInput input, bool dark, float dt)
        {
            var van = _street.Van;
            var now = _job.VanOf(_job.Me);
            if (!_job.Over && now != _told) van.PutBack(Pose(now), now.Speed); // the server's put it back
            van.Drive(input.Move.Direction, dt);
            van.LightsOn = dark;
            if (_job.Over) return; // it's off the lot, and only waiting to hear so
            var frame = _view.Frame;
            if (!_job.TryRoll(frame.InHouse(van.transform.position), frame.HouseYaw(van.transform.eulerAngles.y), dt) && !_job.Over)
            {
                van.PutBack(Pose(now), 0);
                _job.TryRoll(now.At, now.Yaw, dt); // time goes by all the same
            }
            _told = _job.VanOf(_job.Me);
        }

        JobVan _from, _to, _shown; // null until it's first been drawn
        float _since, _gap = 0.1f;

        /// <summary>
        /// Moves the one outside the house along, before anybody's drawn getting into it. With one of the crew at the wheel, the server only says
        /// where it is several times a second, so in between it's on its way there.
        /// </summary>
        public void Roll(float dt)
        {
            const float longest = 0.5f; // any longer and it was parked
            var now = _job.VanOf(_job.Me);
            if (_shown == null || _job.Me.Seat == 0 || (now.At - _shown.At).Length() > 5) (_from, _to, _shown) = (now, now, now);
            else if (now.At != _to.At || now.Yaw != _to.Yaw)
            {
                if (_since < longest) _gap = Mathf.Lerp(_gap, _since, 0.3f);
                (_from, _to, _since) = (_shown, now, 0);
            }
            _since += dt;
            float t = Mathf.Clamp01(_since / Mathf.Max(_gap * 1.3f, 0.05f)); // a little slower than that, so it doesn't stop and start when one's late
            _shown = t >= 1 ? _to : new JobVan(_from.At + (_to.At - _from.At) * t, Mathf.LerpAngle(_from.Yaw, _to.Yaw, t), _to.Speed);
            Put();
            LetGo(BreakIn.IsAway(now));
        }

        bool _driven; // by one of the crew, and still ours to draw

        /// <summary>Tells the street where it's got to while one of the crew's driving, and hands it over once it's off the lot.</summary>
        void LetGo(bool isAway)
        {
            if (!_others || _job.Me.Seat == 0) return;
            string driver = RiderIn(0);
            if (driver != null && !isAway) _driven = true;
            if (!_driven || _shown == null) return;
            if (driver != null) _wore = driver;
            _others.JobDrew(Pose(_shown), _shown.Speed, _wore, driver == null ? null : RidersIn());
            if (!isAway) return;
            _others.TakeOver();
            _driven = false;
        }

        string _wore;

        List<(int seat, string skin)> RidersIn()
        {
            var riders = new List<(int, string)>();
            for (int seat = 1; seat <= BreakIn.MostSeats; seat++)
                if (RiderIn(seat) is { } skin) riders.Add((seat, skin));
            return riders;
        }

        void Put()
        {
            var at = _shown ?? _job.VanOf(_job.Me);
            if (_job.Me.Seat != 0 && !TheyreOut) _view.MoveVan(at.At.ToUnity(), at.Yaw);
        }

        /// <summary>One of the crew on their way into a seat, or out of it. (Boarding)</summary>
        sealed class Climb
        {
            public Boarding Way;
            public bool Out, Slid;
            public float Time;
        }

        readonly Dictionary<int, Climb> _climbs = new Dictionary<int, Climb>();
        readonly Dictionary<int, int> _sat = new Dictionary<int, int>(); // the seat each of them had

        /// <summary>
        /// Moves one of the crew on if they're getting in or out, instead of them being in the seat from one moment to the next. Was is how they were
        /// last shown. True while they are, with where they've got to in the house's terms.
        /// </summary>
        public bool Climbs(int mate, EntityState? was, EntityState now, float dt, out EntityState at, out bool slid)
        {
            const int absent = (int)RobberFlags.Absent;
            (at, slid) = (now, false);
            int seat = _job.SeatOf(mate);
            bool sat = _sat.TryGetValue(mate, out int from);
            var van = Drawn;
            _climbs.TryGetValue(mate, out var on);
            if (seat >= 0)
            {
                _sat[mate] = seat;
                if (!sat)
                {
                    on = was is { } stood && (stood.State & absent) == 0 ? Begin(stood.Position, seat) : null;
                }
            }
            else if (sat)
            {
                _sat.Remove(mate);
                float back = on is { Out: false } ? on.Time : -1; // they'd only got so far in
                on = (now.State & absent) == 0 ? Begin(now.Position, from) : null;
                if (on != null) (on.Out, on.Time) = (true, back < 0 ? 0 : Mathf.Max(0, on.Way.Takes - back));
                if (on != null && back < 0) Sounds.Play("van_door", van.position + Vector3.up);
            }
            if (on == null)
            {
                _climbs.Remove(mate); // too far off to be seen doing it
                return false;
            }
            _climbs[mate] = on;
            on.Time += dt;
            if (!van || on.Time >= on.Way.Takes || seat < 0 && (now.State & absent) != 0)
            {
                _climbs.Remove(mate);
                return false;
            }
            if (on.Way.OpensTheBack && van.TryGetComponent<VanDoors>(out var doors)) doors.Hold();
            var (local, way, sliding) = on.Way.At(on.Out ? on.Way.Takes - on.Time : on.Time);
            at.Position = _view.Frame.InHouse(van.TransformPoint(local.ToUnity()));
            // Over to where they're standing by the end of it, wherever they've walked to and however far the van's rolled since.
            if (on.Out) at.Position += (now.Position - _view.Frame.InHouse(van.TransformPoint(on.Way.At(0).at.ToUnity()))) * (on.Time / on.Way.Takes);
            var facing = van.TransformDirection(way.ToUnity()) * (on.Out ? -1 : 1);
            at.Yaw = _view.Frame.HouseYaw(Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg);
            at.State = (int)(sliding ? RobberFlags.Crouched : RobberFlags.None);
            if (sliding && !on.Slid && !on.Out) Sounds.Play("van_door", van.TransformPoint(local.ToUnity()) + Vector3.up);
            slid = on.Slid = sliding;
            return true;

            Climb Begin(System.Numerics.Vector3 feet, int into)
            {
                if (!van) return null;
                var beside = van.InverseTransformPoint(_view.Frame.InWorld(feet)).ToRules();
                beside.Y = 0;
                return Boarding.Van(beside, into) is { } found ? new Climb { Way = found } : null;
            }
        }

        /// <summary>Every frame of the job: the right one's there, where it should be, with everybody who's in it.</summary>
        public void Show()
        {
            bool mine = _job.Me.Seat == 0, theirs = !mine && TheyreOut;
            Put();
            _view.TakeVan(mine || theirs);
            if (_others) (_others.VanAway, _others.JobSeat, _others.JobRadio) = (theirs, Mathf.Max(0, _job.Me.Seat), mine ? Radio : -1);
            if (_others)
            {
                _others.JobRiders.Clear();
                if (theirs) _others.JobRiders.AddRange(RidersIn());
            }
            var van = mine ? _street.Van ? _street.Van.transform : null : theirs ? null : _view.Van;
            if (!van) return;
            for (int seat = 0; seat <= BreakIn.MostSeats; seat++)
            {
                string skin = RiderIn(seat) ?? (_job.Me.Seat == seat ? Skins.OnJob : null);
                StreetPlayer.SetSeat(van, seat, skin != null, skin);
            }
        }

        /// <summary>What whichever of the crew's in this seat has on, or null if none of them is. Not while they're still climbing in.</summary>
        string RiderIn(int seat)
        {
            foreach (int mate in _job.Mates)
                if (_job.SeatOf(mate) == seat && !(_climbs.TryGetValue(mate, out var on) && !on.Out)) return Outfits.Worn(_job.Wearing.TryGetValue(mate, out var wears) ? wears : null);
            return null;
        }

        /// <summary>It's over, so none of this is anybody else's business.</summary>
        public void End()
        {
            if (!_others) return;
            if (_job.DroveOff) LetGo(true);
            (_others.OnJob, _others.VanAway, _others.JobSeat, _others.JobRadio) = (false, false, 0, -1); // or the crew's is hidden for a frame
            _others.JobRiders.Clear();
        }
    }
}
