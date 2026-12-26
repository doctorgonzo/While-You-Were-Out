using System;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// The car that came for them is the one that takes them to the jail. Whoever came in it and is still busy gets a lift in the other one, or
    /// goes on foot. (docs/plan-seamless.md, step 4)
    /// </summary>
    public sealed partial class BreakIn
    {
        /// <summary>Which of the police cars have left with somebody in the back: 1 for the first, and 2 for the one behind it.</summary>
        public int CarsTaken { get; private set; }

        /// <summary>The next one that would, where it's parked. The one behind goes first, or it'd be in the way. Null if there's none.</summary>
        public (Vector3 at, float yaw, bool isSecond)? CarLeft
        {
            get
            {
                if (!PoliceHere || PoliceGaveUp || Proving) return null;
                bool second = CopsSent > Responders && Time >= _copJoined[Responders] && (CarsTaken & 2) == 0;
                if (!second && (CarsTaken & 1) != 0) return null;
                var at = Police.Coming(OnLot, House.Van, 0, !second && Answering?.OtherWay == true, out float yaw, second ? SecondCar : 0);
                return (at, yaw, second);
            }
        }

        public void TakeCar(bool second) => CarsTaken |= second ? 2 : 1;

        /// <summary>The server's word on it.</summary>
        public void HearCarsTaken(int taken) => CarsTaken = taken;

        /// <summary>Whoever's home has told them it's all right. Everybody who's out of the car goes back to it. True while there's anybody still on the way.</summary>
        public bool SendCopsOff()
        {
            bool any = false;
            for (int i = 0; i < MostCops; i++)
            {
                if (!IsHere(i) || CopThinks[i] == CopMind.Gone) continue;
                if (CopThinks[i] == CopMind.Waiting) CopThink(i, CopMind.Gone); // they never got out
                else any = true;
                if (CopThinks[i] is not (CopMind.Leave or CopMind.Gone or CopMind.Down)) CopThink(i, CopMind.Leave);
            }
            return any;
        }

        const float OffDownTheRoad = 60; // meters
        readonly bool[] _onFoot = new bool[MostCops];

        bool HasCarFor(int cop) => (CarsTaken & 1 << CarFor(cop)) == 0;

        /// <summary>Their own, or the other one if there is another.</summary>
        int CarFor(int cop)
        {
            int own = cop / 2;
            if (cop == Beat || (CarsTaken & 1 << own) == 0) return own;
            int other = 1 - own;
            return (CarsTaken & 1 << other) == 0 && (other == 0 || CopsSent > Responders) ? other : own;
        }

        /// <summary>With no car left, off along the sidewalk from where it was, away from the van. True once they're far enough off.</summary>
        bool WalksOff(int cop, ref EntityState them, float dt)
        {
            if (cop == Beat || HasCarFor(cop)) return _onFoot[cop] = false;
            var from = CarOf(cop) + new Vector3(cop % 2 == 0 ? -0.6f : 0.6f, 0, 1.3f);
            if (!_onFoot[cop] && Flat(them.Position - from).Length() > 0.8f) return false;
            _onFoot[cop] = true;
            Vector3 to;
            if (OnLot < 0) to = them.Position + Vector3.UnitX;
            else
            {
                var here = Road.OutOfLot(OnLot, them.Position.X, them.Position.Z);
                var (along, left) = Road.From(here.X, here.Y);
                int on = OnLot % 2 == 0 ? 1 : -1;
                var next = Road.At(along + on, MathF.Sign(left) * (Road.Half + Road.Edge) / 2);
                var at = Road.InLot(OnLot, next.X, next.Y);
                to = new Vector3(at.X, them.Position.Y, at.Y);
            }
            var way = to - them.Position;
            if (way.Length() > 0.01f) them.Position += Vector3.Normalize(way) * CopWalks * dt;
            DogLegs.Face(ref them, HouseLayout.YawOf(way), dt);
            return Flat(them.Position - from).Length() > OffDownTheRoad;
        }
    }
}
