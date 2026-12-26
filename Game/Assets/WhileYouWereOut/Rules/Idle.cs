using System;
using System.Linq;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// The house going on by itself once everybody's out: the alarm keeps ringing, the police still come, look around and leave,
    /// things on timers run out, and whatever's swinging comes to rest. The next one in walks into it as it is. (Issue 34, step 3.4)
    /// </summary>
    public sealed partial class BreakIn
    {
        /// <summary>Nobody's in there.</summary>
        public bool Empty => Robbers.All(r => r.Left);

        /// <summary>Running with nobody in it, which the house needs because Over is about whoever's acting.</summary>
        bool _idling;

        /// <summary>Still something going on that somebody walking in would walk into: the police on their way or still here, somebody next door calling them, or whoever lives here still out in the yard.</summary>
        public bool StillGoing => !PoliceGaveUp && PoliceAt < float.MaxValue || BeatOut || AnyKept || NeighborCalling || ResidentOut && _headsHome < LongestWayHome;

        /// <summary>Moves an empty house on, a short step at a time so nothing jumps through a wall.</summary>
        public void Idle(float seconds)
        {
            if (!Empty || seconds <= 0) return;
            foreach (var r in Robbers) States[r.Id] = Gone; // out of sight and out of reach
            _idling = true;
            try
            {
                for (float done = 0; done < seconds && StillGoing; done += IdleStep)
                {
                    float dt = Math.Min(IdleStep, seconds - done);
                    Time += dt;
                    RunAppliances();
                    ResidentHeadsHome(dt);
                    RunPatrols(dt);
                    RunNeighbors(dt);
                    RunDog(0, dt);
                    RunLooseDog(dt);
                    RunCops(dt);
                    RunWires(dt);
                    RunHangings(dt);
                }
            }
            finally { _idling = false; }
            foreach (var r in Robbers) r.Time = Math.Max(r.Time, Time);
        }

        const float IdleStep = 0.1f;
    }
}
