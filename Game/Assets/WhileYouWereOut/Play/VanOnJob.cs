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

        /// <summary>Every frame of the job: the right one's there, where it should be, with everybody who's in it.</summary>
        public void Show()
        {
            bool mine = _job.Me.Seat == 0, theirs = !mine && TheyreOut;
            var at = _job.VanOf(_job.Me);
            if (!mine && !theirs) _view.MoveVan(at.At.ToUnity(), at.Yaw);
            _view.TakeVan(mine || theirs);
            if (_others) (_others.VanAway, _others.JobSeat, _others.JobRadio) = (theirs, Mathf.Max(0, _job.Me.Seat), mine ? Radio : -1);
            var van = mine ? _street.Van ? _street.Van.transform : null : theirs ? null : _view.Van;
            if (!van) return;
            for (int seat = 0; seat <= BreakIn.MostSeats; seat++)
            {
                string skin = _job.Me.Seat == seat ? Skins.OnJob : null;
                foreach (int mate in _job.Mates)
                    if (_job.SeatOf(mate) == seat) skin = Outfits.Worn(_job.Wearing.TryGetValue(mate, out var wears) ? wears : null);
                StreetPlayer.SetSeat(van, seat, skin != null, skin);
            }
        }

        /// <summary>It's over, so none of this is anybody else's business.</summary>
        public void End()
        {
            if (_others) (_others.VanAway, _others.JobSeat, _others.JobRadio) = (false, 0, -1);
        }
    }
}
