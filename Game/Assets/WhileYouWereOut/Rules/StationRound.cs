using System;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// The cop who walks up and down behind the desk at the police station. It comes from the time, like the patrols, so everybody sees the same
    /// thing: along the hall past the cells, a look in at the evidence, and back. A window breaking brings them to see what it was, once
    /// they've had a moment to think about it. (docs/plan-station.md, step 2)
    /// </summary>
    public static class StationRound
    {
        /// <summary>Below everybody who sits in a parked car, who have the numbers just under zero.</summary>
        public const int Id = -1000000;
        public const string Skin = "female_police_officer_2";

        const float Walks = 1.1f, Hurries = 2.2f, West = PoliceStation.Middle - 8.5f, East = PoliceStation.RoomDoorX, Hall = (PoliceStation.HallAt + PoliceStation.CellsAt) / 2, InRoom = PoliceStation.HallAt - 1.7f;
        const float LooksAtCells = 6, LooksIn = 2.5f, Along = (East - West) / Walks, Whole = LooksAtCells + Along + LooksIn + Along;

        /// <summary>Seconds between the noise and setting off, and how long they look around in there.</summary>
        public const float Wonders = 4, LooksAround = 7;
        const float StepsIn = (Hall - InRoom) / Hurries;

        /// <summary>A noise, and where along the hall they were when they heard it. At 0 there hasn't been one.</summary>
        public readonly struct Noise
        {
            public readonly long At;
            public readonly float From;
            public Noise(long at, float from) => (At, From) = (at, from);
        }

        /// <summary>How long a noise keeps them, in seconds.</summary>
        public static float Takes(Noise noise) => Wonders + Math.Abs(East - noise.From) / Hurries + StepsIn + LooksAround + StepsIn;

        public static long Ms(DateTime town) => (town.Ticks - DateTime.UnixEpoch.Ticks) / TimeSpan.TicksPerMillisecond;

        /// <param name="late">How many seconds behind they are, from running after somebody.</param>
        public static Officer At(DateTime town, float late, Noise noise)
        {
            long now = Ms(town) - (long)(late * 1000);
            float so = (now - noise.At) / 1000f, takes = Takes(noise);
            if (noise.At == 0 || so < 0) return Round((now / 1000.0) % Whole);
            if (so < takes) return Checking(so, noise.From);
            // They come out of there right where they'd have been looking in from, so their round picks up from that.
            return Round((LooksAtCells + Along + LooksIn + (now - noise.At) / 1000.0 - takes) % Whole);
        }

        /// <summary>Whether they'd see somebody at the lock of their cell. Bars don't hide much.</summary>
        public static bool Notices(Officer cop, Vector2 at)
        {
            const float within = 9;
            var way = at - new Vector2(cop.X, cop.Z);
            float far = way.Length(), turn = cop.Yaw * MathF.PI / 180;
            return far < within && (far < 0.5f || Vector2.Dot(way / far, new Vector2(MathF.Sin(turn), MathF.Cos(turn))) > 0.25f);
        }

        static Officer Make(float x, float z, float yaw, float speed, string doing = null) => new Officer { Id = Id, Kind = PatrolKind.OnFoot, X = x, Z = z, Yaw = yaw, Heading = yaw, Speed = speed, Skin = Skin, Doing = doing };

        static Officer Round(double t)
        {
            float s = (float)t;
            if (s < LooksAtCells) return Make(West, Hall, 20, 0);
            if ((s -= LooksAtCells) < Along) return Make(West + s * Walks, Hall, 90, Walks);
            if ((s -= Along) < LooksIn) return Make(East, Hall, 180, 0);
            s -= LooksIn;
            return Make(Math.Max(West, East - s * Walks), Hall, 270, Walks);
        }

        static Officer Checking(float s, float from)
        {
            float way = East - from, there = Math.Abs(way) / Hurries;
            if (s < Wonders) return Make(from, Hall, 90, 0, "radio_talk");
            if ((s -= Wonders) < there) return Make(from + Math.Sign(way) * s * Hurries, Hall, way < 0 ? 270 : 90, Hurries);
            if ((s -= there) < StepsIn) return Make(East, Hall - s * Hurries, 180, Hurries);
            if ((s -= StepsIn) < LooksAround) return Make(East, InRoom, 180 - 70 * MathF.Sin(s / LooksAround * 2 * MathF.PI), 0);
            s -= LooksAround;
            return Make(East, Math.Min(Hall, InRoom + s * Hurries), 0, Hurries);
        }
    }
}
