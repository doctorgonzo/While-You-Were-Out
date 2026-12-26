using System;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// The rest of the ways out of the jail: in somebody else's uniform, over the back wall on tied sheets, and what a crew can do from outside.
    /// (docs/plan-jailbreak.md, steps 2 and 4)
    /// </summary>
    public static class Breakout
    {
        static Vector2 On(float x, float z) => Jail.Building.Middle + new Vector2(x, z);

        /// <summary>How far that is from the middle of the jail, east and north.</summary>
        static Vector2 Off(Vector2 at) => at - Jail.Building.Middle;

        // The uniform

        /// <summary>In front of the lockers in the staff room, and how long it takes to change.</summary>
        public static readonly Vector2 Lockers = On(35.8f, -21.7f);
        public const float LockersReach = 1.9f, ChangeTakes = 4;

        /// <summary>Any nearer than this and a cop knows who's in it. Any faster and they wonder what the hurry is.</summary>
        public const float KnowsFace = 3, Hurrying = 4.2f;

        /// <summary>Whether this cop works it out. Being near's enough, if they can see them at all. The rest takes looking.</summary>
        public static bool SeesThrough(Officer cop, Vector2 at, bool wrong)
        {
            var from = new Vector2(cop.X, cop.Z);
            return Vector2.Distance(from, at) < KnowsFace ? !StreetChases.Hidden(from, at, Jail.Building.BlocksSight) : wrong && JailRound.Notices(cop, at);
        }

        // The sheets

        /// <summary>The pile in the laundry, how long it takes to tie them, where the rope hangs, and how long it stays there.</summary>
        public static readonly Vector2 Pile = On(12.25f, 9.57f), RopeAt = On(-6, 32.25f), RopeEnds = On(-6, 34.2f);
        public const float PileReach = 1.7f, TieTakes = 5, RopeReach = 1.3f, RopeStays = 120;

        /// <summary>Seconds up the inside, and all the way to the ground on the other side.</summary>
        public const float ClimbUp = 12, ClimbTakes = ClimbUp + 2.5f, WallTall = 6;

        /// <summary>Where somebody is who's been climbing this long.</summary>
        public static (Vector2 at, float y) OnRope(float so)
        {
            const float over = 1.2f;
            if (so <= ClimbUp - over) return (RopeAt, Math.Max(0, so) / (ClimbUp - over) * WallTall);
            if (so <= ClimbUp) return (Vector2.Lerp(RopeAt, RopeEnds, (so - ClimbUp + over) / over), WallTall + 0.2f);
            return (RopeEnds, Math.Max(0, 1 - (so - ClimbUp) / (ClimbTakes - ClimbUp)) * WallTall);
        }

        /// <summary>The same thing the other way around, or -1 for somebody who isn't on it.</summary>
        public static float SoFar(Vector2 at, float y)
        {
            const float over = 1.2f;
            var off = Off(at);
            if (Math.Abs(off.X + 6) > 0.4f) return -1;
            if (Vector2.Distance(at, RopeAt) < 0.35f) return y / WallTall * (ClimbUp - over);
            if (Vector2.Distance(at, RopeEnds) < 0.35f) return ClimbUp + (1 - Math.Clamp(y / WallTall, 0, 1)) * (ClimbTakes - ClimbUp);
            return y > WallTall - 0.3f && at.Y > RopeAt.Y && at.Y < RopeEnds.Y ? ClimbUp - over + (at.Y - RopeAt.Y) / (RopeEnds.Y - RopeAt.Y) * over : -1;
        }

        /// <summary>Off the ground, on the rope, which is how everybody else's game knows to draw them that way.</summary>
        public static bool IsOnRope(Vector2 at, float y) => y > 0.15f && SoFar(at, y) >= 0;

        /// <summary>Just outside the back wall. Nobody gets there from inside without a rope, a tunnel, or a hole.</summary>
        public static bool IsBehindTheWall(Vector2 at) => Off(at) is var off && off.Y > Jail.Building.Half.Y && Math.Abs(off.X) < Jail.Building.Half.X;

        // The searchlights on the two towers at the back. They go by the clock, and only at night.

        public const float LightWide = 2.6f, LitFor = 0.5f;

        static readonly (float x, float z, float at)[] West = { (2, 31.8f, 0), (2, 31.8f, 1.5f), (-38, 31.8f, 11), (-33.2f, 36.6f, 13), (-33.2f, 36.6f, 16), (-38, 31.8f, 18), (2, 31.8f, 28) },
            East = { (36, 22, 0), (36, 22, 2), (34, 31.8f, 5), (-8, 31.8f, 14), (6, 22, 17), (6, 22, 19), (-8, 31.8f, 22), (34, 31.8f, 31), (36, 22, 34) };

        /// <summary>Where one of them's pointing: 0 is the west one, and 1 the east.</summary>
        public static Vector2 LightAt(int which, DateTime town)
        {
            var stops = which == 0 ? West : East;
            double every = stops[stops.Length - 1].at * 1000.0;
            float into = (float)(JailRound.Ms(town) % every / 1000);
            for (int i = 1; i < stops.Length; i++)
                if (into <= stops[i].at)
                {
                    var (a, b) = (stops[i - 1], stops[i]);
                    return Vector2.Lerp(On(a.x, a.z), On(b.x, b.z), (into - a.at) / (b.at - a.at));
                }
            return On(stops[0].x, stops[0].z);
        }

        /// <summary>Whether somebody there is in either of them. It takes night, and power.</summary>
        public static bool IsLit(Vector2 at, DateTime town) => Vector2.Distance(at, LightAt(0, town)) < LightWide || Vector2.Distance(at, LightAt(1, town)) < LightWide;

        // For a crew. What each one needs, and how long it takes, in seconds.

        public const string Charge = "charge", Snip = "fence", Lever = "lever", Breaker = "breaker", YardGate = "yard", DockButton = "dock";

        public const float PlantTakes = 2, Fuse = 10, CutTakes = 6, PickTakes = 3, LeverTakes = 1, StaysOpen = 600, LeverAgain = 600, CellsStayOpen = 45, DarkFor = 60, BreakerAgain = 300, LooksIntoIt = 25;

        /// <summary>Everything that's worked by somebody standing at it. The bit's the gate it opens, or 0.</summary>
        public static readonly (string what, Vector2 at, float takes, int gate, string tool, string prompt)[] Works =
        {
            (Charge, On(12, 33.4f), PlantTakes, Jail.WeakWall, Toolbelt.Charge, "Hold to plant the charge"),
            (Snip, On(12, 29.5f), CutTakes, Jail.CutFence, Toolbelt.Cutters, "Hold to cut the fence"),
            (Lever, On(0.55f, -7.9f), LeverTakes, 0, null, "Hold to open every cell"),
            (Breaker, On(41.5f, 15.6f), LeverTakes, 0, null, "Hold to cut the power"),
            (YardGate, On(-12, 16), PickTakes, Jail.YardGate, Toolbelt.Picks, "Hold to pick the lock"),
            ("north a", On(-30, 12), PickTakes, Jail.NorthGateA, Toolbelt.Picks, "Hold to pick the lock"),
            ("north b", On(30, 12), PickTakes, Jail.NorthGateB, Toolbelt.Picks, "Hold to pick the lock"),
            (DockButton, On(29, 15.7f), 0, Jail.Dock, null, "Open the loading dock"),
        };

        public const float Reach = 1.9f;

        /// <summary>Which of those somebody's standing at, or -1. The charge only goes on from outside, and the button's only inside.</summary>
        public static int WorkAt(Vector2 feet, float reach = Reach)
        {
            int best = -1;
            float nearest = reach;
            for (int i = 0; i < Works.Length; i++)
            {
                float far = Vector2.Distance(feet, Works[i].at);
                if (far >= nearest || Works[i].what == Charge && Off(feet).Y < Jail.Building.Half.Y || Works[i].what == DockButton && Off(feet).Y > 16) continue;
                (best, nearest) = (i, far);
            }
            return best;
        }

        /// <summary>Where the cops go to see what blew up.</summary>
        public static readonly Vector2 Hole = On(12, 31.2f);
    }
}
