using System;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>What a cop would make of somebody out walking. (docs/plan-cops.md)</summary>
    public struct Looks
    {
        /// <summary>In a yard that isn't theirs, or their crew's, or a shop's.</summary>
        public bool InYard;

        /// <summary>By somebody else's house, where hanging around and filming are worth a look.</summary>
        public bool ByHouse;

        public bool Filming, Crouched, JustRobbed, Late;

        /// <summary>They've got a hand on a dog. It only matters to an officer whose dog it is.</summary>
        public bool Petting;

        /// <summary>One of the neighbors who knows their face has called about them in the last few minutes. That's enough to be followed for. (Memories)</summary>
        public bool Reported;

        /// <summary>What's left of their record, in busts.</summary>
        public float Record;
    }

    /// <summary>
    /// How interested the police get in somebody who hasn't done anything. It always needs a reason they could see, and it wears off.
    /// They never touch anybody over it: they watch, and then they follow. (docs/plan-cops.md)
    /// </summary>
    public static class Suspicion
    {
        /// <summary>The head turns, and then they come along behind. Below the last, they've stopped caring.</summary>
        public const float Watches = 0.3f, Follows = 0.7f, Forgets = 0.15f;

        public const float Rises = 0.15f, Fades = 0.06f; // a second
        public const float LingersAfter = 25, LingersWithin = 8, RunsAt = 4.5f, RunsNear = 14;

        /// <summary>Being out this late is a reason by itself, but only for a look.</summary>
        public static bool IsLate(float hour) => hour % 24 >= 22 || hour % 24 < 5;

        /// <summary>How interested they'd end up, if this went on. One reason gets a look, and two get them followed.</summary>
        public static float Of(Looks looks, bool lingering, bool running, bool watched)
        {
            float much = 0;
            if (looks.InYard) much += 0.4f;
            if (looks.Filming && looks.ByHouse) much += 0.35f;
            if (looks.Crouched) much += 0.35f;
            if (looks.Late) much += 0.35f;
            if (looks.JustRobbed) much += 0.35f;
            if (looks.Reported) much += Follows;
            if (lingering && looks.ByHouse) much += 0.35f;
            if (running) much += watched ? 0.45f : 0.2f; // from somebody who's looking right at them, it's worse
            return much + Math.Min(0.34f, looks.Record * 0.17f);
        }

        /// <summary>How near an officer somebody is with a hand on their dog, and how much of that they put up with, in seconds: one pat, and then not for long.</summary>
        public const float DogWithin = 3.2f, PatsAllowed = 3, PatsTooMany = 8;

        /// <summary>What they think of somebody who's had this much of their dog. The first pat only gets a look. (Issue 78)</summary>
        public static float OverDog(float petted) => petted < PatsAllowed ? 0 : petted < PatsTooMany ? 0.35f : 0.75f;

        /// <summary>How much further off, and how much faster, they notice somebody they know.</summary>
        public static float Keener(float record) => 1 + 0.25f * Math.Min(2, record);

        // The car across from your house

        /// <summary>How bad a record has to be, how often a car comes by, and how long it stays, in seconds.</summary>
        public const float BadRecord = 2, StaysFor = 480, ComesEvery = 1500, Chance = 0.4f;

        /// <summary>Whether there's a car across from this player's house now. The same answer for everybody, and it's worked out from the clock.</summary>
        public static bool IsParked(long account, float record, long seconds)
        {
            if (record < BadRecord) return false;
            long turn = seconds / (long)ComesEvery;
            return seconds % (long)ComesEvery < StaysFor && new Luck(turn * 7919 + account, 11).Next() < Chance;
        }

        /// <summary>Somebody sitting in an unmarked car over the road from a house, looking at it. Clear of where the vans park.</summary>
        public static Officer Across(int lot)
        {
            bool left = lot % 2 == 0;
            float along = Road.PlotStart(lot / 2) + (left ? 5 : 17), side = left ? -3 : 3;
            var at = Road.At(along, side);
            var front = Road.OutOfLot(lot, HouseLayout.LotSize / 2f, 0) - at;
            var luck = new Luck(lot, 12);
            return new Officer
            {
                Id = -lot - 1, Kind = PatrolKind.Unmarked, X = at.X, Z = at.Y, Yaw = (MathF.Atan2(front.X, front.Y) * 180 / MathF.PI + 360) % 360,
                Heading = Road.Turned(along, side > 0 ? 270 : 90), Skin = $"{(luck.Next() < 0.5 ? "female" : "male")}_detective_{1 + luck.Next(2)}",
            };
        }
    }
}
