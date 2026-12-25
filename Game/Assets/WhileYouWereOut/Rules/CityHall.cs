using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// City Hall, which anybody can walk into, day or night. It's also where everybody who's on foot comes from and goes to on the west side:
    /// there's an elevator that only the people who work there can use. (docs/plan-map.md, step 4)
    /// </summary>
    public static class CityHall
    {
        /// <summary>The elevator that works. It sticks out into the hall behind the lobby, with its doors facing south.</summary>
        public const float LiftX = 13.4f, LiftWide = 2.4f, LiftFront = -16, LiftBack = -14.15f, LiftDoor = 1.5f, LiftTall = 2.9f;

        public static readonly Building Building = Build();

        static Building Build()
        {
            var lot = Road.CityHall;
            return new Building(new Vector2((lot.x0 + lot.x1) / 2, (lot.z0 + lot.z1) / 2), new Vector2(lot.x1 - lot.x0, lot.z1 - lot.z0), CityHallPlan.Rooms, CityHallPlan.Walls, CityHallPlan.Openings,
                CityHallPlan.Solids.Append((LiftX - LiftWide / 2, LiftFront, LiftX + LiftWide / 2, LiftBack, LiftTall)));
        }

        /// <summary>Seconds they're in the elevator before its doors open, and after they've shut.</summary>
        const float Riding = 1.6f;

        // In through the metal detector, and out around the ropes beside it, so people going opposite ways aren't in each other's way. From the sidewalk to the elevator.
        static readonly Vector2[] In = { new Vector2(-0.6f, -36.5f), new Vector2(-0.6f, -31), new Vector2(0, -28), new Vector2(0, -19), new Vector2(1.2f, -17.4f), new Vector2(LiftX - 0.3f, -17.4f), new Vector2(LiftX, LiftFront + 0.95f) },
            Out = { new Vector2(0.6f, -36.5f), new Vector2(0.6f, -31), new Vector2(1, -28.3f), new Vector2(1.2f, -27.2f), new Vector2(3.35f, -26.3f), new Vector2(3.35f, -19.3f), new Vector2(3.8f, -18), new Vector2(LiftX + 0.3f, -18), new Vector2(LiftX, LiftFront + 0.95f) };

        /// <summary>How far it is from the sidewalk to the elevator.</summary>
        public const float Far = 36;

        /// <summary>A spot in it as it is along the road out front, which is straight there.</summary>
        static Vector2 ByRoad(Vector2 p) => new Vector2(Road.FootWest + p.X, Building.Middle.Y + p.Y - Road.At(Road.FootWest, 0).Y);

        /// <summary>Somebody coming out, as far as this much to the left of the middle of the road.</summary>
        public static Route Leave(float side, float pace, float after = 0)
        {
            var route = new Route(ByRoad(Out[^1])).Stay(Riding + after, 180);
            for (int i = Out.Length - 2; i >= 0; i--) route.Go(ByRoad(Out[i]), pace);
            return route.Go(new Vector2(Road.FootWest + Out[0].X, side), pace);
        }

        /// <summary>And somebody going in, from wherever they are on the road.</summary>
        public static Route Enter(this Route route, float side, float pace)
        {
            route.Go(new Vector2(Road.FootWest + In[0].X, side), pace);
            foreach (var spot in In) route.Go(ByRoad(spot), pace);
            return route.Stay(Riding, 180);
        }

        /// <summary>Behind its doors, where nobody sees them come or go.</summary>
        public static bool IsInLift(Vector2 at) => at - Building.Middle is var p && Math.Abs(p.X - LiftX) < LiftWide / 2 && p.Y > LiftFront + 0.5f && p.Y < LiftBack + 0.1f;

        /// <summary>The same two ways, on the map.</summary>
        public static IEnumerable<Vector2> WayOut => Out.Reverse().Select(p => Building.Middle + p);
        public static IEnumerable<Vector2> WayIn => In.Select(p => Building.Middle + p);
        public const float Rides = Riding;
    }
}
