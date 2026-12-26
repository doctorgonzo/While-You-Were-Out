using System;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>Driving off with the police there. If any of them's after you, or near enough to hear it start, they come after the van. (docs/plan-cops.md)</summary>
    public sealed partial class BreakIn
    {
        const float HearsVan = 18, BackAtTheWheel = 1.2f, SoonestBack = 2, LatestBack = 7;

        /// <summary>They drove off, and the police know it. Where it goes from there is up to the street.</summary>
        public bool Pursued { get => Me.Pursued; private set => Me.Pursued = value; }

        bool IsVanHeard => CopsAbout && (Chasing || Enumerable.Range(0, MostCops).Any(c => IsHere(c) && CopThinks[c] is not (CopMind.Gone or CopMind.Down) && Flat(Cops[c].Position - VanOf(Me).At).Length() < HearsVan));

        /// <summary>
        /// The car that goes after them: where it is as the house has it, which way it's facing, how many seconds till somebody's back at the wheel, and
        /// whose round it's off, or 0. Null if there isn't one here, and it's up to whoever hears it on the radio.
        /// With anybody still in the house, the ones who were called stay for them.
        /// </summary>
        public (Vector3 at, float yaw, float wait, int officer)? CarAfterThem()
        {
            if (!Pursued) return null;
            float Back(int cop, Vector3 car) => CopThinks[cop] == CopMind.Waiting ? 1 : Math.Clamp(Flat(Cops[cop].Position - car).Length() / Stride.FlatOut + BackAtTheWheel, SoonestBack, LatestBack);
            if (Empty && PoliceHere && !PoliceGaveUp)
            {
                var up = Enumerable.Range(0, Math.Min(2, CopsSent)).Where(c => CopThinks[c] is not (CopMind.Gone or CopMind.Down)).ToList();
                float wait = up.Count == 0 ? LatestBack : up.Min(c => Back(c, CarAt(0)));
                if ((CarsTaken & 1) == 0) return (Police.Coming(OnLot, House.Van, 0, Answering?.OtherWay == true, out float yaw, _spots[0]), yaw, wait, 0);
                if (CarLeft is { } car) return (car.at, car.yaw, wait, 0); // or they've both gone to the jail, and it's up to the radio
            }
            if (BeatOut && ChasedBy is { } by && by.Kind != PatrolKind.OnFoot) return (_beatFrom, YawFromStreet(by.Heading), Back(Beat, _beatFrom), by.Id);
            if (Empty && CarIsComing) return (Police.Coming(OnLot, House.Van, (PoliceAt - Time) * Police.Speed, Answering?.OtherWay == true, out float facing, _spots[0]), facing, 0, 0);
            return null;
        }

        /// <summary>Everybody who came for them has gone after the van, and there's nobody left in the house.</summary>
        public void AllGoAfterThem()
        {
            if (!Pursued || !Empty || PoliceHere && !PoliceGaveUp && CarLeft == null) return;
            for (int i = 0; i < MostCops; i++) CopThinks[i] = CopMind.Gone;
            if (PoliceAt == float.MaxValue) return;
            (PoliceAt, PoliceGaveUp) = (Math.Min(PoliceAt, Time), true);
        }
    }
}
