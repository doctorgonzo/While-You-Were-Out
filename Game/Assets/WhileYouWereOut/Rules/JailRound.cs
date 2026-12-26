using System;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// The two cops on duty at the jail. It comes from the time, like the patrols, so everybody sees the same thing. One walks up and down
    /// cellblock A, with a look in at the showers. The other has the hall, a look in at the evidence, and cellblock B, and is the one who comes to see what a window breaking
    /// was, once they've had a moment to think about it. (docs/plan-station.md, step 2, and docs/plan-map.md, step 4)
    /// </summary>
    public static class JailRound
    {
        /// <summary>Below everybody who sits in a parked car, who have the numbers just under zero.</summary>
        public const int Block = -1000000, Hall = Block - 1;
        public static bool IsOne(int id) => id is Block or Hall;
        public static readonly int[] Both = { Block, Hall };

        /// <summary>What her lines and his end in.</summary>
        public static string VoiceOf(int id) => id == Block ? "_b" : "_a";
        static string SkinOf(int id) => id == Block ? "female_police_officer_2" : "male_police_officer_3";

        /// <summary>Somewhere they walk, or stand for a while looking one way.</summary>
        readonly struct Leg
        {
            public readonly Vector2 From, To;
            public readonly float Takes, Yaw, Speed;
            public Leg(Vector2 from, Vector2 to, float speed) => (From, To, Takes, Yaw, Speed) = (from, to, Vector2.Distance(from, to) / speed, YawOf(to - from), speed);
            public Leg(Vector2 at, float yaw, float takes) => (From, To, Takes, Yaw, Speed) = (at, at, takes, yaw, 0);
        }

        static float YawOf(Vector2 way) => (MathF.Atan2(way.X, way.Y) * 180 / MathF.PI + 360) % 360;
        static Vector2 On(float x, float z) => Jail.Building.Middle + new Vector2(x, z);

        const float Walks = 1.1f, WalksHall = 1.1f, Hurries = 5f, Main = -18.5f, LooksIn = 10;

        static readonly Vector2 BlockSouth = On(-30, -14.5f), BlockNorth = On(-30, 6.5f), HallWest = On(17, Main), AtDoor = On(30, Main), BlockB = On(30, -6), InRoom = On(30, -23.2f), ByShowers = On(-32.6f, 10), InShowers = On(-37, 10);

        static readonly Leg[] InBlock = { new Leg(BlockSouth, 200, 4), new Leg(BlockSouth, BlockNorth, Walks), new Leg(BlockNorth, ByShowers, Walks), new Leg(ByShowers, InShowers, Walks), new Leg(InShowers, 270, 3), new Leg(InShowers, ByShowers, Walks), new Leg(ByShowers, BlockNorth, Walks), new Leg(BlockNorth, BlockSouth, Walks) },
            InHall = { new Leg(AtDoor, 180, LooksIn), new Leg(AtDoor, HallWest, WalksHall), new Leg(HallWest, 290, 4), new Leg(HallWest, AtDoor, WalksHall), new Leg(AtDoor, 0, 3), new Leg(AtDoor, BlockB, WalksHall), new Leg(BlockB, 0, 3), new Leg(BlockB, AtDoor, WalksHall) };

        static float Sum(Leg[] legs)
        {
            float all = 0;
            foreach (var leg in legs) all += leg.Takes;
            return all;
        }

        static readonly float BlockTakes = Sum(InBlock), HallTakes = Sum(InHall);

        /// <summary>How far into their round the one in the hall is when they set off for cellblock B.</summary>
        static readonly float ToBlockB = HallTakes - InHall[5].Takes - InHall[6].Takes - InHall[7].Takes;

        /// <summary>Seconds it takes one of them to be back where they were.</summary>
        public static float Whole(int id) => id == Block ? BlockTakes : HallTakes;

        /// <summary>Seconds between the noise and setting off, and how long they look around in there.</summary>
        public const float Wonders = 1.8f, LooksAround = 4;
        static readonly float StepsIn = Vector2.Distance(AtDoor, InRoom) / Hurries;

        /// <summary>A noise, and where the one in the hall was when they heard it. At 0 there hasn't been one.</summary>
        public readonly struct Noise
        {
            public readonly long At;
            public readonly Vector2 From;
            public Noise(long at, Vector2 from) => (At, From) = (at, from);

            /// <summary>One that they hear right now.</summary>
            public static Noise Now(DateTime town, float late, Noise before = default) => JailRound.At(Hall, town, late, before) is var cop ? new Noise(Ms(town) - (long)(late * 1000), new Vector2(cop.X, cop.Z)) : default;
        }

        /// <summary>How long a noise keeps them, in seconds. The evidence room's door is straight along from anywhere they'd be.</summary>
        public static float Takes(Noise noise) => Wonders + Vector2.Distance(AtDoor, noise.From) / Hurries + StepsIn + LooksAround + StepsIn;

        public static long Ms(DateTime town) => (town.Ticks - DateTime.UnixEpoch.Ticks) / TimeSpan.TicksPerMillisecond;

        /// <param name="late">How many seconds behind they are, from running after somebody.</param>
        public static Officer At(int id, DateTime town, float late, Noise noise)
        {
            long now = Ms(town) - (long)(late * 1000);
            var legs = id == Block ? InBlock : InHall;
            float so = (now - noise.At) / 1000f, takes = Takes(noise);
            if (id == Block || noise.At == 0 || so < 0) return Along(id, legs, (float)(now / 1000.0 % Whole(id)));
            if (so < takes) return Checking(so, noise.From);
            // Out of there, they go straight back to look in on cellblock B, so nobody can count on a window to keep them busy.
            return Along(id, legs, (float)(((now - noise.At) / 1000.0 - takes + ToBlockB) % HallTakes));
        }

        /// <summary>Whether they're near enough to come running when somebody's out, or lets somebody out. It's a big place.</summary>
        public static bool Hears(Officer cop, Vector2 at) => Vector2.Distance(new Vector2(cop.X, cop.Z), at) < Earshot;
        const float Earshot = 30;

        /// <summary>The moment to wait for, in block A.</summary>
        public static bool IsInShowers(Officer cop) => cop.X < ByShowers.X - 2 && cop.Z > ByShowers.Y - 1;

        /// <summary>Whether they'd see somebody at the lock of their cell. Bars don't hide much.</summary>
        public static bool Notices(Officer cop, Vector2 at)
        {
            float within = cop.InTheDark ? 9 : 18;
            var way = at - new Vector2(cop.X, cop.Z);
            float far = way.Length(), turn = cop.Yaw * MathF.PI / 180;
            return far < within && (far < 0.5f || Vector2.Dot(way / far, new Vector2(MathF.Sin(turn), MathF.Cos(turn))) > 0.25f) && !StreetChases.Hidden(new Vector2(cop.X, cop.Z), at, Jail.Building.BlocksSight);
        }

        static Officer Make(int id, Vector2 at, float yaw, float speed, string doing = null) => new Officer { Id = id, Kind = PatrolKind.OnFoot, X = at.X, Z = at.Y, Yaw = yaw, Heading = yaw, Speed = speed, Skin = SkinOf(id), Doing = doing };

        static Officer Along(int id, Leg[] legs, float s)
        {
            foreach (var leg in legs)
            {
                if (s < leg.Takes) return Make(id, Vector2.Lerp(leg.From, leg.To, s / leg.Takes), leg.Yaw, leg.Speed);
                s -= leg.Takes;
            }
            return Make(id, legs[0].From, legs[0].Yaw, 0);
        }

        static Officer Checking(float s, Vector2 from)
        {
            var way = AtDoor - from;
            float there = way.Length() / Hurries;
            if (s < Wonders) return Make(Hall, from, there > 0.05f ? YawOf(-way) : 180, 0, "radio_talk"); // they've turned away to hear the radio
            if ((s -= Wonders) < there) return Make(Hall, Vector2.Lerp(from, AtDoor, s / there), YawOf(way), Hurries);
            if ((s -= there) < StepsIn) return Make(Hall, Vector2.Lerp(AtDoor, InRoom, s / StepsIn), 180, Hurries);
            if ((s -= StepsIn) < LooksAround) return Make(Hall, InRoom, 180 - 70 * MathF.Sin(s / LooksAround * 2 * MathF.PI), 0);
            s -= LooksAround;
            return Make(Hall, Vector2.Lerp(InRoom, AtDoor, Math.Min(1, s / StepsIn)), 0, Hurries);
        }
    }
}
