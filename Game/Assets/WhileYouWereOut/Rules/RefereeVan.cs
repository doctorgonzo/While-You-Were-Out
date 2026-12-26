using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// The van on a job, for somebody who drives it off the lot. Their game says "getin 0" for the driver's seat or the number of another one, "getout",
    /// "roll" with the seconds, x, z, and yaw while they're driving, and "sit" with the seconds while they aren't. (DriveAway)
    /// </summary>
    public sealed partial class Referee
    {
        /// <summary>Filled in by the server, which knows who else is in the crew's van: the seat they get, if that one's free, or 0.</summary>
        public Func<int, int> FindSeat = seat => seat;

        JobVan _toldVan;
        bool? _toldRides;
        int _toldSeat = -1;
        readonly Dictionary<int, int> _toldSeats = new Dictionary<int, int>();

        /// <summary>Getting out leaves them beside it, and what their legs can do starts over from there.</summary>
        bool GetOut()
        {
            if (!Job.TryGetOut()) return false;
            (_stride, _airTime, _hover, _airFrom, _climbing) = (Slack, 0, 0, 0, -1);
            return true;
        }

        /// <summary>Where the van is, if somebody else is driving it or this game had it wrong, and which seat everybody's in.</summary>
        void TellVan(StringBuilder reply)
        {
            var me = Job.Robbers[_robber];
            if (!me.DrivesAway) return;
            var van = Job.VanOf(me);
            bool refused = _toldSeat == -2;
            // From the start, it's where every house has it.
            if (!refused && _toldVan == null) _toldVan = new JobVan(Job.House.Van, 270, 0);
            if (refused || me.Seat != 0 && (_toldVan.At != van.At || _toldVan.Yaw != van.Yaw || _toldVan.Speed != van.Speed))
                reply.Append(FormattableString.Invariant($"van {van.At.X:0.###} {van.At.Z:0.###} {van.Yaw:0.#} {van.Speed:0.##}\n"));
            _toldVan = van;
            // Whether the wheel's theirs to take, which for a crew isn't only the leader's once the leader's been arrested.
            if (me.Crew != 0 && _toldRides != me.RidesAlong)
            {
                _toldRides = me.RidesAlong;
                reply.Append("wheel ").Append(me.RidesAlong ? 0 : 1).Append('\n');
            }
            if (refused) reply.Append("seat 0 ").Append(me.Seat).Append('\n');
            _toldSeat = me.Seat;
            for (int slot = 1; slot < BreakIn.MostPeople; slot++)
            {
                if (!(LastIn(slot) is int r)) continue;
                int seat = Job.Robbers[r].Left ? -1 : Job.Robbers[r].Seat;
                if (seat == (_toldSeats.TryGetValue(slot, out int told) ? told : -1)) continue;
                _toldSeats[slot] = seat;
                reply.Append("seat ").Append(slot).Append(' ').Append(seat).Append('\n');
            }
        }

        /// <summary>Whoever was driving got them off the lot. Returns what their game needs to be told.</summary>
        public string DrivenOff()
        {
            Use();
            var reply = new StringBuilder();
            if (!Job.Rivals.Any()) _deck.Finish();
            foreach (int safe in Job.LockedSafes) Reveal(Job.House.Loot[safe], reply);
            return reply.Append("over ").Append(Job.Outcome).Append(" \n").ToString();
        }
    }
}
