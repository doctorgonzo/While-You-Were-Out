using System;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// Somebody, or a dog, that whoever runs the server has put out on the street to try things on. Everybody there sees them. They stand
    /// where they were put, or walk up and down by the clock, so they're in the same place in every game.
    /// </summary>
    public sealed class Extra
    {
        public const string Cop = "cop", Person = "person", Dog = "dog";

        /// <summary>Past every number an officer on their round could have.</summary>
        public const int FirstId = 2100000000;

        const float Walking = 1.4f, Range = 8, Sidewalk = 4.75f; // meters a second, and meters either way

        public int Id;
        public string What, Skin;
        public PatrolKind Kind;
        public bool HasDog, Walks;
        public float X, Z, Yaw;

        public static bool Is(int id) => id >= FirstId;

        public Officer AsOfficer
        {
            get
            {
                var (along, left) = Road.From(X, Z);
                return new Officer { Id = Id, Kind = Kind, X = X, Z = Z, Yaw = Yaw, Skin = Skin, HasDog = HasDog, Heading = Road.Turned(along, left > 0 ? 270 : 90) };
            }
        }

        /// <summary>Where they've got to.</summary>
        public (Vector2 at, float yaw, float speed) At(DateTime town)
        {
            if (!Walks) return (new Vector2(X, Z), Yaw, 0);
            var (along, left) = Road.From(X, Z);
            double around = 4 * Range / Walking, into = town.Ticks / (double)TimeSpan.TicksPerSecond % around;
            // Out one way, back past where they started, out the other way, and back.
            float so = (float)(into * Walking), off = so < Range ? so : so < 3 * Range ? 2 * Range - so : so - 4 * Range;
            float now = along + off;
            return (Road.At(now, left < 0 ? -Sidewalk : Sidewalk), Road.Turned(now, so < Range || so >= 3 * Range ? 90 : 270), Walking);
        }
    }
}
