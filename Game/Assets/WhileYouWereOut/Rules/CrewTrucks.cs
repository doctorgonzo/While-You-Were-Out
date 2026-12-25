using System;
using System.Collections.Generic;
using System.Linq;

namespace WhileYouWereOut.Rules
{
    /// <summary>A crew's truck: where it stops, and where it is on the way there and back. Along and left are along the road, like everything on the street.</summary>
    public sealed class CrewTruck
    {
        const float Speed = 9, Braking = 3, Off = 0.12f, Booth = -2.5f; // meters and seconds. Off is from the curb

        public readonly CrewVisit Visit;
        public readonly string Model;
        public readonly int Spot;

        /// <summary>Half its length, half its width, and how tall it is.</summary>
        public readonly float Half, Side, High;

        /// <summary>Along the street, to the gap between houses they've come to work at.</summary>
        public readonly float Gap;

        /// <summary>How far on from the gap it stops, and how far to the left of the middle of the road.</summary>
        public readonly float Past, Left;

        /// <summary>When it stops, and when it sets off again, in seconds since they set out.</summary>
        public readonly float Arrives, Leaves;

        public bool IsNorth => Spot % 2 == 0;
        public bool IsAtBooth => Visit.Company == Crews.Telephone && !IsNorth;

        /// <summary>Which way along the street it drives. People drive on the right.</summary>
        public int Way => IsNorth ? -1 : 1;

        CrewTruck(CrewVisit visit, int spot, int perSide)
        {
            (Visit, Spot) = (visit, spot);
            (Model, Half, Side, High) = visit.Company switch
            {
                Crews.Electric => ("bucket_truck", 3.85f, 1.2f, 2.5f),
                Crews.Telephone => ("telecom_van", 2.75f, 1.05f, 2.5f),
                Crews.Sewer => ("sewer_truck", 4, 1.25f, 2.8f),
                Crews.Gas => ("gas_truck", 2.75f, 1.05f, 1.9f),
                Crews.Water => ("water_truck", 2.8f, 1.05f, 2.3f),
                Crews.Sanitation => ("garbage_truck", 4, 1.4f, 3f),
                Crews.Oil => ("oil_truck", 3.5f, 1.2f, 2.6f),
                _ => ("cable_van", 2.75f, 1.05f, 2.5f),
            };
            Gap = IsAtBooth ? Booth : Road.PlotStart(spot / 2);
            // The bucket has to reach the pole, and the sewer truck keeps cars off whoever's down the hole. Everybody else pulls up outside the next house.
            Past = Way * (visit.Company == Crews.Electric ? 1.6f : visit.Company == Crews.Sewer ? -0.6f : IsAtBooth || !HasHouseAhead ? 0 : PoliceStop - Half);
            Left = -Way * (Road.Half - Side - Off);
            float stops = Gap + Past, east = Road.NorthEnd(perSide) + Road.OutOfSight, west = Road.WestEnd - Road.OutOfSight;
            Arrives = Takes(Math.Abs((IsNorth ? east : west) - stops));
            Leaves = visit.Lasts - Takes(Math.Abs((IsNorth ? west : east) - stops));
        }

        /// <summary>
        /// How far on from the gap the front of the truck can be. The first police car to a robbery there stops just past it, and then there's
        /// the van. (Issue 76)
        /// </summary>
        const float PoliceStop = 5.75f;

        /// <summary>Whether there's a house next to the gap, the way it's going, and not a corner.</summary>
        bool HasHouseAhead => !IsNorth || Spot / 2 % Road.PerBlock != 0;

        static float Takes(float far) => (far - Speed * Braking / 2) / Speed + Braking;

        /// <summary>How far from its spot, this long before stopping there. It's the same leaving.</summary>
        static float FarOff(float seconds) => seconds < Braking ? Speed * seconds * seconds / (2 * Braking) : Speed * (seconds - Braking / 2);

        /// <summary>How far past its spot it is, or short of it if that's less than nothing.</summary>
        public float Away(float into) => into < Arrives ? -FarOff(Arrives - into) : into > Leaves ? FarOff(into - Leaves) : 0;

        public bool IsParked(float into) => into > Arrives && into < Leaves;

        /// <summary>How fast it's going.</summary>
        public float SpeedAt(float into) => IsParked(into) ? 0 : Speed * Math.Min(1, (into < Arrives ? Arrives - into : into - Leaves) / Braking);

        /// <summary>Where it is this far past its spot: down the middle, past whatever's parked, and in to the curb at the end.</summary>
        public (float along, float left) At(float away)
        {
            float k = Math.Min(1, Math.Abs(away) / 14);
            k = k * k * (3 - 2 * k);
            return (Gap + Past + Way * away, Left + (-Way * 0.6f - Left) * k);
        }

        /// <summary>How far in front of the gap the manhole is.</summary>
        public const float Manhole = Road.Plot / 4;
        const float Out = 7, In = 3; // seconds after it stops, and before it goes

        /// <summary>
        /// The bit of road that's theirs while they work, cones, sign, manhole, and all: how far it goes past the front and the back of the
        /// truck, and out into the road. CrewsAtWork stands the things in it.
        /// </summary>
        public (float before, float behind, float beside) Cones(float into)
        {
            if (into < Arrives + Out || into > Leaves - In || Visit.Company == Crews.Sanitation) return (0, 0, 0);
            if (Visit.Company != Crews.Sewer) return (1.3f, 3.8f, 0.2f);
            // From the furthest cone past the hole, and the nearest one to the middle of the road.
            return (Manhole + 1.6f + 0.3f - Way * Past - Half, 3.8f, Road.Half - Off - 2 * Side - 0.6f + 0.2f);
        }

        /// <summary>One crew's, or null if there's nothing on this street for them to work on.</summary>
        public static CrewTruck Of(CrewVisit visit, int perSide)
        {
            var spots = SpotsFor(visit.Company, perSide);
            return spots.Count == 0 ? null : new CrewTruck(visit, spots[visit.Id % spots.Count], perSide);
        }

        /// <summary>Everybody's truck, given who's out. Two crews never get the same spot: whoever's listed first has it.</summary>
        public static List<CrewTruck> For(IEnumerable<CrewVisit> visits, int perSide)
        {
            var trucks = new List<CrewTruck>();
            foreach (var visit in visits)
            {
                if (Of(visit, perSide) is { } truck && !trucks.Exists(t => t.Spot == truck.Spot)) trucks.Add(truck);
            }
            return trucks;
        }

        // In the gaps between houses, so that they never take the spot where somebody has to pull up.
        static List<int> SpotsFor(string company, int perSide)
        {
            var spots = Enumerable.Range(0, perSide * 2).Where(s => !ParkedCars.IsAt(s));
            return (company switch
            {
                Crews.Telephone => spots.Where(s => s == 1 || Crews.BoxAt(s) == company), // or the phone booth's broken again
                Crews.Sewer => spots.Where(s => s % 2 == 0 && s / 2 % 2 == 1), // just behind a manhole
                Crews.Electric or Crews.Gas or Crews.Water or Crews.Oil or Crews.Cable => spots.Where(s => Crews.BoxAt(s) == company),
                _ => spots,
            }).ToList();
        }
    }
}
