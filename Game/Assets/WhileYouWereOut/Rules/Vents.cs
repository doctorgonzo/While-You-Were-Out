using System;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// What's behind the posters at the jail: a hole somebody can dig, and the way along the back of the cells to a grate in the showers or
    /// the broom closet. Nobody walks in there. They go forward and back along a line, on their stomach. (docs/plan-jailbreak.md, step 1)
    /// </summary>
    public static class Vents
    {
        /// <summary>Seconds with the spoon, in as many goes as they like, how near the poster they have to be, and how fast they crawl.</summary>
        public const float DigTakes = 20, Reach = 1.3f, Crawls = 1.1f;

        /// <summary>Seconds before anybody notices the cell's empty. Its gate's still shut, so it's longer than for one that's standing open.</summary>
        public const float NoticedAfter = 120;

        /// <summary>How high somebody's eyes are in there.</summary>
        public const float Eyes = 0.45f;

        const float Inside = 0.7f, Behind = 0.75f, Grate = 8.12f, Past = 0.9f, Up = 3.2f;

        /// <summary>The ones with a poster: 2, 5, 8, and 11 in each block.</summary>
        public static bool Has(int cell) => cell % 3 == 1;

        /// <summary>Which cells get filled first. The ones with a poster, or nobody would ever find out.</summary>
        public static readonly int[] Order = Enumerable.Range(0, Jail.Cells).OrderBy(c => Has(c) ? 0 : 1).ToArray();

        readonly struct Way
        {
            public readonly Vector2 From, Hole, Turn, To;
            public readonly float Out; // which way the cell is from the wall
            public Way(int cell)
            {
                var room = Jail.RoomOf(cell);
                bool west = cell % 12 < 6; // of the block, so the wall's on the west of it
                float wall = west ? room.X0 : room.X1, z = room.Z0 + Up;
                Out = west ? 1 : -1;
                var middle = Jail.Building.Middle;
                (From, Hole) = (middle + new Vector2(wall + Out * Inside, z), middle + new Vector2(wall, z));
                (Turn, To) = (middle + new Vector2(wall - Out * Behind, z), middle + new Vector2(wall - Out * Behind, Grate + Past));
            }
        }

        static readonly Way[] Ways = Enumerable.Range(0, Jail.Cells).Select(c => Has(c) ? new Way(c) : default).ToArray();

        /// <summary>The hole itself, in the wall behind the poster.</summary>
        public static Vector2 Hole(int cell) => Ways[cell].Hole;

        /// <summary>A spoon on concrete isn't quiet: whoever's right outside the cell hears it, whichever way they're looking.</summary>
        public static bool Hears(Officer cop, int cell)
        {
            var from = Ways[cell].Hole - new Vector2(cop.X, cop.Z);
            return Math.Abs(from.Y) < 3 && Math.Abs(from.X) < 14;
        }

        /// <summary>Which way somebody looks at the poster.</summary>
        public static float LooksAt(int cell) => Ways[cell].Out > 0 ? 270 : 90;

        /// <summary>Where they start from on the floor of the cell, and where they come out.</summary>
        public static Vector2 StartsAt(int cell) => Ways[cell].From;
        public static Vector2 ComesOut(int cell) => Ways[cell].To;

        const float ToTurn = Inside + Behind;

        /// <summary>How far it is from the floor of the cell to the floor at the other end, and to the grate, which has to be pushed off.</summary>
        public static float Long(int cell) => ToTurn + Ways[cell].To.Y - Ways[cell].Turn.Y;
        public static float ToGrate(int cell) => Long(cell) - Past - 0.75f;

        /// <summary>Through the wall, so they aren't in their cell any more.</summary>
        public static bool IsBehind(float far) => far > Inside + 0.2f;

        /// <summary>Where somebody is who's crawled this far, and which way they're facing on the way out.</summary>
        public static (Vector2 at, float yaw) At(int cell, float far)
        {
            var way = Ways[cell];
            if (far < ToTurn) return (Vector2.Lerp(way.From, way.Turn, Math.Max(0, far / ToTurn)), LooksAt(cell));
            return (new Vector2(way.Turn.X, Math.Min(way.To.Y, way.Turn.Y + far - ToTurn)), 0);
        }

        /// <summary>How far along it the nearest spot to this is, and how far off that is.</summary>
        public static (float far, float off) Nearest(int cell, Vector2 at)
        {
            var way = Ways[cell];
            float across = Math.Clamp((way.From.X - at.X) * way.Out, 0, ToTurn), along = Math.Clamp(at.Y - way.Turn.Y, 0, way.To.Y - way.Turn.Y);
            float first = Vector2.Distance(at, At(cell, across).at), second = Vector2.Distance(at, At(cell, ToTurn + along).at);
            return first <= second ? (across, first) : (ToTurn + along, second);
        }

        /// <summary>Near enough to a poster that somebody busy there is digging, and not at a lock.</summary>
        public static bool IsByPoster(Vector2 at)
        {
            if (!Jail.IsInside(at)) return false;
            for (int cell = 1; cell < Jail.Cells; cell += 3)
                if (Vector2.Distance(at, Ways[cell].Hole) < Reach + 0.3f && Jail.IsInCell(cell, at)) return true;
            return false;
        }

        /// <summary>Somewhere only people on their stomach can be, which is how everybody else's game knows to draw them that way.</summary>
        public static bool IsIn(Vector2 at)
        {
            if (!Jail.IsInside(at)) return false;
            for (int cell = 1; cell < Jail.Cells; cell += 3)
                if (Nearest(cell, at) is var (far, off) && off < 0.15f && IsBehind(far) && far < Long(cell) - Past + 0.3f) return true;
            return false;
        }
    }
}
