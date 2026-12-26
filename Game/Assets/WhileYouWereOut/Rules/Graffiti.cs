using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>Something that can be sprayed on a wall, at its real size in meters. (0.8.10)</summary>
    public sealed class Piece
    {
        public readonly string Model, Name, Can;
        public readonly float Width, Height;

        public Piece(string model, string name, float width, float height, string can) => (Model, Name, Width, Height, Can) = (model, name, width, height, can);
    }

    /// <summary>One of them on a wall. It's measured from the lot's corner like everything else in a house, and at a storage lot, from the middle of the lot at the road.</summary>
    public sealed class Tag
    {
        public long Id;
        public int Lot, Piece;

        /// <summary>Its middle, on the face of the wall, and the way the wall faces.</summary>
        public Vector3 At;
        public float Yaw;
        public float Scale = 1;

        /// <summary>On a wall of a room, where the street can't see it.</summary>
        public bool Inside;

        public float Width => Graffiti.Pieces[Piece].Width * Scale;
        public float Height => Graffiti.Pieces[Piece].Height * Scale;
    }

#pragma warning disable UAL0010, UAL0013 // the list never changes, so there's nothing to clean up
    /// <summary>Which walls take paint, what fits where, and what it costs whoever lives there. (0.8.10)</summary>
    public static class Graffiti
    {
        /// <summary>For the storage lot in the first square, which nobody owns and isn't a lot like the others. The next square's is one less, and so on.</summary>
        public const int Storage = -1;
        public static int StorageIn(int square) => Storage - square;
        public static bool IsStorage(int lot) => lot <= Storage && lot > Storage - Road.MostSquares;

        public const int MostOnPlace = 5;
        public const long FadesAfter = 24 * 3600; // seconds, on places nobody owns
        public const float CoverTakes = 1.6f, SmallestScale = 0.5f, Reach = 2.6f, CleanTakes = 4;

        /// <summary>Half of how thick a wall is, so its face is this far from the line it's drawn on.</summary>
        public const float Face = 0.1f;

        // In the order the pictures are numbered, and only ever added to: walls remember them by where they are in here.
        public static readonly Piece[] Pieces =
        {
            new Piece("graffiti_01_snek", "Snek", 1.52f, 2.3f, "black"),
            new Piece("graffiti_02_nobody_home", "Nobody Home", 2.48f, 1.51f, "white"),
            new Piece("graffiti_03_fresh", "Fresh", 3.54f, 1.43f, "teal"),
            new Piece("graffiti_04_nice_house", "Nice House", 1.69f, 1.24f, "black"),
            new Piece("graffiti_05_rad", "Rad", 2.16f, 1.3f, "pink"),
            new Piece("graffiti_06_night_crew", "Night Crew", 3.32f, 1.57f, "blue"),
            new Piece("graffiti_07_cassette", "Cassette", 1.65f, 1.52f, "orange"),
            new Piece("graffiti_08_boombox", "Boombox", 2.38f, 2.36f, "chrome"),
            new Piece("graffiti_09_punk_skull", "Punk Skull", 1.14f, 1.93f, "white"),
            new Piece("graffiti_10_no_rules", "No Rules", 1.2f, 0.77f, "red"),
            new Piece("graffiti_11_smile", "Smile", 1.11f, 1.19f, "yellow"),
            new Piece("graffiti_12_tv_eye", "TV Eye", 1.4f, 1.89f, "teal"),
            new Piece("graffiti_13_alien", "Alien", 1.13f, 1.74f, "green"),
            new Piece("graffiti_14_forever", "Forever", 1.22f, 1.46f, "red"),
            new Piece("graffiti_15_circle_a", "Circle A", 1.2f, 1.3f, "black"),
            new Piece("graffiti_16_bandit_smiley", "Bandit", 1.23f, 1.3f, "yellow"),
            new Piece("graffiti_17_peeker", "Peeker", 1.98f, 1.19f, "black"),
            new Piece("graffiti_18_class_of_91", "Class of '91", 2.16f, 1.02f, "blue"),
            new Piece("graffiti_19_good_time", "Good Time", 1.44f, 0.87f, "pink"),
            new Piece("graffiti_20_while_you_were_out", "While You Were Out", 5f, 1.96f, "orange"),
            new Piece("graffiti_21_shred", "Shred", 2.3f, 1.26f, "pink"),
            new Piece("graffiti_22_tag_cluster", "Tags", 2.53f, 1.82f, "blue"),
            new Piece("graffiti_23_bomb", "Bomb", 1.47f, 2.08f, "black"),
            new Piece("graffiti_24_king_of_the_block", "King of the Block", 1.95f, 1.8f, "yellow"),
            new Piece("graffiti_25_trash_king", "Trash King", 1.82f, 2.01f, "chrome"),
            new Piece("graffiti_gang_01", "Crowbar and rose", 1.56f, 1.71f, "red"),
            new Piece("graffiti_gang_02", "Masked raccoon", 1.61f, 1.58f, "orange"),
            new Piece("graffiti_gang_03", "Ski mask skull", 1.57f, 1.69f, "blue"),
            new Piece("graffiti_gang_04", "Snake and key", 1.55f, 1.82f, "green"),
            new Piece("graffiti_gang_05", "Black cat", 1.56f, 1.63f, "black"),
            new Piece("graffiti_gang_06", "Flaming hubcap", 1.57f, 1.71f, "orange"),
            new Piece("graffiti_gang_07", "Moth", 1.63f, 1.52f, "teal"),
            new Piece("graffiti_gang_08", "Lock pick crown", 1.56f, 1.66f, "yellow"),
        };

        /// <summary>A bare stretch of wall, seen from the side it faces. From is its left or right end at the floor, whichever Along leads away from.</summary>
        readonly struct Stretch
        {
            public readonly Vector3 From, Along;
            public readonly float Length, Tall;

            public Stretch(Vector3 from, Vector3 along, float length, float tall) => (From, Along, Length, Tall) = (from, along, length, tall);
        }

        /// <summary>The color of can for a piece as games tell each other about it, one more than where it is in the list, or null.</summary>
        public static string CanFor(int number) => number > 0 && number <= Pieces.Length ? Pieces[number - 1].Can : null;

        const float Margin = 0.12f;

        /// <summary>How long it takes to paint, with the can held down the whole time.</summary>
        public static float Seconds(Tag tag, bool covering) => Math.Clamp(4 + tag.Width * tag.Height * 1.2f, 5, 15) * (covering ? CoverTakes : 1);

        /// <summary>Whether there's a bare wall there at all, however small.</summary>
        public static bool IsWall(HouseLayout house, Vector3 at, float yaw) => HouseWall(house, at, (int)MathF.Round(yaw / 90) & 3) != null;

        /// <summary>
        /// A piece on the wall somebody's pointing at, slid along and shrunk to miss the corners, windows, and doors. Null if there's no
        /// wall there, or not enough of one. House is null for a storage lot.
        /// </summary>
        public static Tag Place(HouseLayout house, int lot, Vector3 at, float yaw, int piece)
        {
            if (piece < 0 || piece >= Pieces.Length || !float.IsFinite(at.X + at.Y + at.Z + yaw) || at.Length() > 1000) return null;
            int turn = (int)MathF.Round(yaw / 90) & 3;
            if ((IsStorage(lot) ? StorageWall(at, turn) : HouseWall(house, at, turn)) is not { } wall) return null;
            var what = Pieces[piece];
            float room = wall.Length - 2 * Margin, tall = wall.Tall - 2 * Margin;
            float scale = Math.Min(1, Math.Min(room / what.Width, tall / what.Height));
            if (scale < SmallestScale) return null;
            float wide = what.Width * scale / 2 + Margin, high = what.Height * scale / 2 + Margin;
            float along = Math.Clamp(Vector3.Dot(at - wall.From, wall.Along), wide, Math.Max(wide, wall.Length - wide));
            float up = Math.Clamp(at.Y - wall.From.Y, high, Math.Max(high, wall.Tall - high));
            var middle = wall.From + wall.Along * along + Vector3.UnitY * up;
            return new Tag { Lot = lot, Piece = piece, At = middle, Yaw = turn * 90, Scale = scale, Inside = !IsStorage(lot) && house.IsInside(middle + Way(turn) * 0.5f) };
        }

        /// <summary>Whether the wall it's on is still there, with nothing cut in it since.</summary>
        public static bool Stands(HouseLayout house, Tag tag)
        {
            int turn = (int)MathF.Round(tag.Yaw / 90) & 3;
            if (tag.Piece < 0 || tag.Piece >= Pieces.Length) return false;
            if (!IsStorage(tag.Lot) && house == null) return false;
            if ((IsStorage(tag.Lot) ? StorageWall(tag.At, turn) : HouseWall(house, tag.At, turn)) is not { } wall) return false;
            float along = Vector3.Dot(tag.At - wall.From, wall.Along);
            return along - tag.Width / 2 > -0.01f && along + tag.Width / 2 < wall.Length + 0.01f && (IsStorage(tag.Lot) || house.IsInside(tag.At + Way(turn) * 0.5f) == tag.Inside);
        }

        /// <summary>The ones this would go over. They're gone once it's done.</summary>
        public static List<Tag> Covers(Tag tag, IEnumerable<Tag> others) => others.Where(o => Overlaps(tag, o)).ToList();

        static bool Overlaps(Tag a, Tag b)
        {
            int turn = (int)MathF.Round(a.Yaw / 90) & 3;
            if (a.Lot != b.Lot || ((int)MathF.Round(b.Yaw / 90) & 3) != turn) return false;
            var off = b.At - a.At;
            var along = Side(turn);
            if (Math.Abs(Vector3.Dot(off, Way(turn))) > 0.3f) return false;
            float wide = (a.Width + b.Width) / 2 - Math.Abs(Vector3.Dot(off, along)), tall = (a.Height + b.Height) / 2 - Math.Abs(off.Y);
            // Edges that only just touch are two pieces next to each other.
            return wide > 0 && tall > 0 && Math.Min(wide, a.Width) * Math.Min(tall, a.Height) > 0.15f * Math.Min(a.Width * a.Height, b.Width * b.Height);
        }

        // What each piece takes off what the owner's nice things pay, by how well off they are. The rich have more to be embarrassed about.
        static readonly int[] CutBy = { 5, 8, 12, 16 };

        /// <summary>How much of it's gone, in percent, for a house worth this much with this many of other people's pieces showing.</summary>
        public static int CutPercent(int value, int pieces) => CutBy[NiceThings.Tier(value)] * Math.Clamp(pieces, 0, MostOnPlace);

        /// <summary>On the street's map.</summary>
        public static Vector2 OnMap(int lot, Vector3 at) => IsStorage(lot) ? StorageLot.Middle(Storage - lot) + new Vector2(at.X, at.Z) : Road.OutOfLot(lot, at.X, at.Z);

        static Vector3 Way(int turn) => turn == 0 ? Vector3.UnitZ : turn == 1 ? Vector3.UnitX : turn == 2 ? -Vector3.UnitZ : -Vector3.UnitX;
        static Vector3 Side(int turn) => turn % 2 == 0 ? Vector3.UnitX : Vector3.UnitZ;

        static Stretch? HouseWall(HouseLayout house, Vector3 at, int turn)
        {
            if (house == null || at.Y < -0.1f) return null;
            var way = Way(turn);
            bool alongX = turn % 2 == 0;
            float across = alongX ? at.Z - way.Z * Face : at.X - way.X * Face;
            int line = (int)MathF.Round(across), story = HouseLayout.StoryOf(at.Y), here = (int)MathF.Floor(alongX ? at.X : at.Z);
            if (Math.Abs(across - line) > 0.2f) return null;
            // Walls that come away from this one on this side end it. The rest of it's in another room, or round a corner.
            int row = turn < 2 ? line : line - 1;
            var solid = new HashSet<int>();
            var cut = new HashSet<int>();
            foreach (var e in house.Edges)
            {
                if (e.Y != story) continue;
                if (e.AlongX == alongX)
                {
                    if (e.IsWall && (alongX ? e.Z : e.X) == line) solid.Add(alongX ? e.X : e.Z);
                }
                else if ((alongX ? e.Z : e.X) == row) cut.Add(alongX ? e.X : e.Z);
            }
            if (!solid.Contains(here)) return null;
            int from = here, to = here + 1;
            while (solid.Contains(from - 1) && !cut.Contains(from)) from--;
            while (solid.Contains(to) && !cut.Contains(to)) to++;
            float face = line + (alongX ? way.Z : way.X) * Face, floor = story * HouseLayout.StoryHeight;
            return new Stretch(alongX ? new Vector3(from, floor, face) : new Vector3(face, floor, from), Side(turn), to - from, HouseLayout.StoryHeight);
        }

        /// <summary>The ends and the back of the row of units. The front's all doors.</summary>
        static Stretch? StorageWall(Vector3 at, int turn)
        {
            const float half = StorageLot.RowHalf, front = StorageLot.FrontAt, deep = StorageLot.RowDepth, tall = StorageLot.RowHeight - 0.3f;
            if (at.Y < -0.1f || at.Y > StorageLot.RowHeight) return null;
            if (turn == 0 && Math.Abs(at.Z - front - deep) < 0.3f && Math.Abs(at.X) < half) return new Stretch(new Vector3(-half, 0, front + deep), Vector3.UnitX, 2 * half, tall);
            int side = turn == 1 ? 1 : -1;
            if (turn % 2 == 0 || Math.Abs(at.X - side * half) > 0.3f || at.Z < front || at.Z > front + deep) return null;
            return new Stretch(new Vector3(side * half, 0, front), Vector3.UnitZ, deep, tall);
        }
    }
}
