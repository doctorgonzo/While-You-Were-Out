using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// The inside of a police car, for when there's somebody in the back. The model's one solid piece with its windows painted on, so its
    /// sides are swapped for ones with holes where the windows are, and this is what's behind them. Everything's in meters from the middle of
    /// the car, on the ground, with Z toward the front, and only fits police_car. (docs/plan-seamless.md, step 4)
    /// </summary>
    public static class CopCar
    {
        /// <summary>From the middle to the side, up to the bottom of the car, and up to the top and bottom of the windows.</summary>
        public const float Side = 0.88f, Under = 0.34f, Sill = 0.9f, Lintel = 1.3f;

        /// <summary>How big people are in there. It's a low car.</summary>
        public const float Fits = 0.85f, DriverFits = 0.82f; // up front they sit up straighter

        // Where these colors are in the palette, counting from the top left.
        public const int Roof = 10, Metal = 13, Silver = 22, Black = 15, Gray = 16, Vinyl = 33;

        /// <summary>Where that is in the picture.</summary>
        public static Vector2 Paint(int color) => new Vector2((color % 8 + 0.5f) / 8, 1 - (color / 8 + 0.5f) / 8);

        public readonly struct Block
        {
            public readonly Vector3 Middle, Size;
            public readonly int Color;
            public Block(float x0, float x1, float y0, float y1, float z0, float z1, int color) =>
                (Middle, Size, Color) = (new Vector3(x0 + x1, y0 + y1, z0 + z1) / 2, new Vector3(x1 - x0, y1 - y0, z1 - z0), color);
        }

        /// <summary>Where people's feet are: behind the front seat that's empty, behind the driver, in between, and up front. The last one's the driver.</summary>
        public static readonly Vector3[] Seats = { new Vector3(0.5f, Under, -0.54f), new Vector3(-0.5f, Under, -0.54f), new Vector3(0, Under, -0.54f), new Vector3(0.42f, Under, 0.45f), new Vector3(-0.42f, Under, 0.45f) };
        public const int Driver = 4;

        /// <summary>Yours, which is the first of those.</summary>
        public static readonly Vector3 Eyes = new Vector3(0.48f, 1.14f, -0.52f);

        public static readonly IReadOnlyList<Block> Inside = Furnish().ToList();

        static IEnumerable<Block> Furnish()
        {
            const float w = Side - 0.01f;
            yield return new Block(-w, w, 0.345f, 0.36f, -1, 1.36f, Roof); // the floor
            yield return new Block(-w, w, 1.335f, 1.35f, -0.84f, 0.74f, Gray); // the lining under the roof
            // The bench in the back, and the shelf behind it.
            yield return new Block(-0.84f, 0.84f, 0.36f, 0.55f, -0.98f, -0.4f, Vinyl);
            yield return new Block(-0.84f, 0.84f, 0.55f, 0.95f, -1, -0.84f, Vinyl);
            yield return new Block(-w, w, 0.94f, 0.962f, -1.54f, -0.99f, Roof);
            // What's between them and the police: solid up to here, and then bars.
            yield return new Block(-w, w, 0.36f, 0.92f, 0.01f, 0.03f, Metal);
            for (int i = -8; i <= 8; i++) yield return new Block(i * 0.1f - 0.006f, i * 0.1f + 0.006f, 0.92f, 1.335f, 0.014f, 0.026f, Silver);
            yield return new Block(-w, w, 1.12f, 1.135f, 0.012f, 0.028f, Silver);
            foreach (int side in new[] { -1, 1 })
            {
                float x = side * 0.42f;
                yield return new Block(x - 0.26f, x + 0.26f, 0.36f, 0.55f, 0.16f, 0.66f, Black);
                yield return new Block(x - 0.26f, x + 0.26f, 0.5f, 1.02f, 0.06f, 0.18f, Black);
                yield return new Block(x - 0.13f, x + 0.13f, 1.04f, 1.2f, 0.08f, 0.15f, Black);
                // The back doors have nothing on them to open them with.
                float door = side * (w - 0.03f);
                yield return new Block(door - 0.03f, door + 0.03f, 0.68f, 0.74f, -0.74f, -0.1f, Gray);
            }
            yield return new Block(-w, w, 0.62f, 0.88f, 1, 1.34f, Black); // the dashboard
            yield return new Block(-w, w, 0.36f, 0.62f, 1.3f, 1.34f, Roof);
            yield return new Block(-0.05f, 0.05f, 0.88f, 0.95f, 1.02f, 1.1f, Metal); // the radio's display
        }

        /// <summary>A piece of the car's side, which is flat. Low and High are at each end, back and front.</summary>
        public readonly struct Panel
        {
            public readonly float Back, Front, LowBack, LowFront, HighBack, HighFront;
            public Panel(float back, float front, float lowBack, float lowFront, float highBack, float highFront) =>
                (Back, Front, LowBack, LowFront, HighBack, HighFront) = (back, front, lowBack, lowFront, highBack, highFront);
        }

        // The car's outline from the side, from the back to the front, and the windows in it.
        static readonly Vector2[] Outline = { new Vector2(-2.35f, 0.9f), new Vector2(-1.55f, 0.96f), new Vector2(-0.85f, 1.38f), new Vector2(0.75f, 1.36f), new Vector2(1.45f, 0.84f), new Vector2(2.35f, 0.72f) };
        public static readonly Vector2[] Windows = { new Vector2(-0.78f, -0.12f), new Vector2(-0.02f, 0.68f) };

        /// <summary>One side of it, with holes for the windows. The other side's the same.</summary>
        public static IEnumerable<Panel> Panels()
        {
            var ends = Outline.Select(o => o.X).Concat(Windows.SelectMany(w => new[] { w.X, w.Y })).OrderBy(z => z).ToArray();
            for (int i = 1; i < ends.Length; i++)
            {
                float back = ends[i - 1], front = ends[i], middle = (back + front) / 2;
                if (Windows.Any(w => middle > w.X && middle < w.Y))
                {
                    yield return new Panel(back, front, Under, Under, Sill, Sill);
                    yield return new Panel(back, front, Lintel, Lintel, Top(back), Top(front));
                }
                else yield return new Panel(back, front, Under, Under, Top(back), Top(front));
            }
        }

        /// <summary>How high the car is this far along.</summary>
        public static float Top(float z)
        {
            for (int i = 1; i < Outline.Length; i++)
                if (z <= Outline[i].X) return Outline[i - 1].Y + (Outline[i].Y - Outline[i - 1].Y) * (z - Outline[i - 1].X) / (Outline[i].X - Outline[i - 1].X);
            return Outline[Outline.Length - 1].Y;
        }

        /// <summary>Whether this is part of the solid sides, which are what the panels are instead of.</summary>
        public static bool IsSide(Vector3 a, Vector3 b, Vector3 c)
        {
            float x = Math.Abs(a.X);
            return Math.Abs(x - Side) < 0.002f && Math.Abs(a.X - b.X) < 0.001f && Math.Abs(a.X - c.X) < 0.001f;
        }

        /// <summary>
        /// The model's front and back glass is one sheet each that can only be seen from outside, so from the seats there was none. This has it
        /// there from both sides. The side windows are panes with an inside already.
        /// </summary>
        public static int[] BothSides(int[] glass, Func<int, Vector3> at)
        {
            var all = new List<int>(glass);
            for (int i = 0; i + 2 < glass.Length; i += 3)
            {
                Vector3 a = at(glass[i]), b = at(glass[i + 1]), c = at(glass[i + 2]);
                var out_ = Vector3.Cross(b - a, c - a);
                if (Math.Abs(out_.Y) > 0.01f && Math.Abs(out_.Z) > 0.01f) all.AddRange(new[] { glass[i], glass[i + 2], glass[i + 1] }); // only those two slope
            }
            return all.ToArray();
        }

        /// <summary>Who sits where, when these are the people in the back: the first seats first, however they were listed.</summary>
        public static int SeatOf(IEnumerable<int> keys, int key, bool withYou)
        {
            int at = keys.Where(k => k < key).Distinct().Count() + (withYou ? 1 : 0);
            return at < Driver ? at : -1;
        }
    }
}
