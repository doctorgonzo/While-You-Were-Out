using System;
using System.Collections.Generic;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    public enum HangingKind { Piano, Cans }

    /// <summary>Something that waits up at the ceiling until whatever it's wired to goes off. It works once.</summary>
    public readonly struct Hanging
    {
        public const int Most = 20;
        public const float Ceiling = 2.8f; // above the floor, where the ceiling starts

        public readonly HangingKind Kind;
        public readonly Tile Tile;
        public readonly int Turn;

        public Hanging(HangingKind kind, Tile tile, int turn) => (Kind, Tile, Turn) = (kind, tile, turn & 3);

        public Node Node => new Node(Tile, Node.OnCeiling);
        public float Yaw => Turn * 90;
        public Vector3 Point => Tile.Center + Vector3.UnitY * Ceiling;

        /// <summary>The space it needs. For paint cans, that's everywhere they swing, which is back and forth the way they face.</summary>
        public Vector3 Box => Kind == HangingKind.Piano ? Piano : new Vector3(0.6f, Ceiling, 2.7f);

        // The piano hangs just over people's heads, so it's there to be seen by anyone who looks up.
        public static readonly Vector3 Piano = new Vector3(1.4f, 0.9f, 0.6f), Wreck = new Vector3(1.5f, 0.28f, 0.8f);
        public const float CreakTime = 0.35f, LandTime = 0.97f; // from when it's set off

        /// <summary>How far a piano has dropped by this long after it was set off.</summary>
        public static float DropAt(float time)
        {
            float fall = Math.Max(0, time - CreakTime);
            return Math.Min(fall * fall * 4.95f, Ceiling - Piano.Y);
        }

        public const float Rope = 1.45f, SwingDelay = 0.25f, SwingTime = 6f; // to the middle of a can

        /// <summary>How far over the cans have swung, in radians, this long after they were set off.</summary>
        public static float SwingAt(float time)
        {
            float t = Math.Max(0, time - SwingDelay);
            return 1.3f * MathF.Exp(-0.25f * t) * MathF.Cos(3 * t);
        }

        /// <summary>How far a point is from this, across it and along it.</summary>
        public (float across, float along) From(Vector3 p)
        {
            var ahead = HouseLayout.Facing(Yaw);
            var off = p - Tile.Center;
            return (off.X * ahead.Z - off.Z * ahead.X, off.X * ahead.X + off.Z * ahead.Z);
        }
    }

    /// <summary>Gas fills whatever it can get to from where it's let out, and it's gone as soon as it finds a way outside.</summary>
    public static class Gas
    {
        public const int MostTiles = 40;
        public const float TilesPerSecond = 6, Lasts = 40;

        /// <summary>
        /// How long it hangs about in a room with a way out left open, before it's all blown out. It used to be not at all, so a trap by the
        /// front door was no use once a burglar had come in through it. (Issue 37)
        /// </summary>
        public const float LeakyGas = 8, LeakySmoke = 15;

        /// <summary>Where it has got to after this long. passes says whether a line on the grid lets it by.</summary>
        public static List<Tile> Spread(HouseLayout house, Tile from, float time, Func<(int x, int z, int y, bool alongX), bool> passes, float leakyFor = LeakyGas)
        {
            var filled = Fill(house, from, passes, out bool leaky);
            int reached = Reach(filled.Count, leaky, time, leakyFor);
            filled.RemoveRange(reached, filled.Count - reached);
            return filled;
        }

        /// <summary>How many of the tiles it's ever going to fill are full by now.</summary>
        public static int Reach(int filled, bool leaky, float time, float leakyFor) => leaky && time > leakyFor ? 0 : Math.Min(filled, 1 + (int)(time * TilesPerSecond));

        /// <summary>Everywhere it's going to get to, nearest first, and whether any of it gets out of the house.</summary>
        public static List<Tile> Fill(HouseLayout house, Tile from, Func<(int x, int z, int y, bool alongX), bool> passes, out bool leaky)
        {
            leaky = false;
            var filled = new List<Tile> { from };
            var seen = new HashSet<Tile> { from };
            for (int i = 0; i < filled.Count; i++)
            {
                var t = filled[i];
                for (int way = 0; way < 4; way++)
                {
                    if (!passes(way switch { 0 => (t.X, t.Z, t.Y, false), 1 => (t.X + 1, t.Z, t.Y, false), 2 => (t.X, t.Z, t.Y, true), _ => (t.X, t.Z + 1, t.Y, true) })) continue;
                    var next = way switch { 0 => new Tile(t.X - 1, t.Z, t.Y), 1 => new Tile(t.X + 1, t.Z, t.Y), 2 => new Tile(t.X, t.Z - 1, t.Y), _ => new Tile(t.X, t.Z + 1, t.Y) };
                    if (!house.Rooms.Contains(next))
                    {
                        leaky = true;
                        continue;
                    }
                    if (filled.Count < MostTiles && seen.Add(next)) filled.Add(next);
                }
            }
            return filled;
        }
    }
}
