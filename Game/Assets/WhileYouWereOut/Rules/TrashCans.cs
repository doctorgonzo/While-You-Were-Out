using System;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// A trash can out on the street: kicked over, stood up again, carried off, and dumped on somebody. The server has one of these for each
    /// can anybody's touched, and so does every game that can see it. Left alone for a while, it's as good as new. (Issue 59)
    /// </summary>
    public sealed class TrashCan
    {
        public const string Kicked = "kick", Stood = "stand", Taken = "take", Put = "put", Dumped = "dump";

        public const float Reach = 3.5f, Throws = 5; // meters, with room for lag. The last is how far off whoever it's dumped on can be
        public const float PoursAt = 0.55f, StaysDirty = 60, LeftAlone = 300; // seconds. The first is how long until it's coming out
        public const float Wide = 0.27f, SpillsAt = 1.35f;
        const int Dents = 4;

        /// <summary>The one on this lot is numbered like the lot is, and the one in a square goes below 0.</summary>
        public static int InSquare(int square) => -1 - square;

        /// <summary>Whether there could be a can by that number standing around here, before anybody's moved it.</summary>
        public static bool IsAbout(int id, Vector2 at)
        {
            if (id < 0) return -1 - id is var square && square >= 0 && square < Road.MostSquares && Vector2.Distance(Court.Middle(square), at) < 40;
            if (id >= Road.MostSquares * Road.PerSquare * 2) return false;
            var p = Road.InLot(id, at.X, at.Y);
            const float from = -HouseLayout.Yard - 1, to = HouseLayout.LotSize + HouseLayout.Yard + 1;
            return p.X > from && p.X < to && p.Y > from && p.Y < to;
        }

        /// <summary>Goes up every time anything happens to it. 0 is one nobody's touched.</summary>
        public int N;
        public Vector2 At;

        /// <summary>By the compass. It's the way it fell, or the way whoever put it down was looking.</summary>
        public float Way;
        public bool Down;

        /// <summary>With the lid on, and everything still in it.</summary>
        public bool Full = true;
        public int Kicks;

        /// <summary>What came out of it, and which way it went. The lid's lying next to it.</summary>
        public Vector2 Spill;
        public float SpillWay;

        public bool IsDented => Kicks >= Dents;

        static Vector2 Toward(float yaw) => new Vector2(MathF.Sin(yaw * MathF.PI / 180), MathF.Cos(yaw * MathF.PI / 180));

        /// <summary>Over it goes, or it gets another dent in it if it's over already.</summary>
        public void Kick(float way)
        {
            Kicks++;
            if (Down) return;
            (Down, Way) = (true, way);
            if (Full) Empty(At + Toward(way) * SpillsAt, way);
        }

        void Empty(Vector2 onto, float way) => (Full, Spill, SpillWay) = (false, onto, way);

        public void Stand() => Down = false;

        /// <summary>One that's lying there gets stood up on the way.</summary>
        public void Take() => Down = false;

        public void PutAt(Vector2 at, float way) => (At, Way, Down) = (at, way, false);

        public void DumpOn(Vector2 somebody, float way) => Empty(somebody, way);
    }
}
