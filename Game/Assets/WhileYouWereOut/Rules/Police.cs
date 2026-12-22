using System;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>How long the police take. A house gets them in 60 to 80 seconds, wherever it is, and it's never quite the same twice. (docs/plan-cops.md)</summary>
    public static class Police
    {
        /// <summary>The alarm panel beeps for this long before it calls anyone. Cutting the power in that time stops it.</summary>
        public const float CallDelay = 10;

        /// <summary>How long before they arrive the sirens can be heard, and how fast they come.</summary>
        public const float SirensFor = 10, Speed = 11;

        const int ToHouses = 70;

        /// <summary>Shops have more windows to look in by, and more friends at the station.</summary>
        const int ToShops = 45;

        /// <summary>A bank's alarm goes straight to the station.</summary>
        const int ToBanks = 30;

        /// <summary>Seconds from the alarm going off until they're there, on average.</summary>
        public static int Average(int lot, bool shop = false) =>
            Business.On(lot) is { Id: Business.BankId } ? ToBanks : shop || Business.On(lot) != null ? ToShops : ToHouses;

        /// <summary>
        /// Where their car is with this far to go, measured the way the house on that lot is, and the way it's facing. It keeps to the road, bends
        /// and all, and pulls in behind the van at the end. Coming the other way, it cuts across in front of the van. Lot -1 is a street that's never been said.
        /// </summary>
        public static Vector3 Coming(int lot, Vector3 van, float left, bool otherWay, out float yaw)
        {
            var spot = van + new Vector3(StopsShort, 0, 0);
            yaw = otherWay ? 90 : 270;
            if (left <= 0) return spot;
            if (lot < 0) return spot + new Vector3(otherWay ? -left : left, 0, 0);
            var stop = Road.OutOfLot(lot, spot.X, spot.Z);
            var (along, side) = Road.From(stop.X, stop.Y);
            int from = lot % 2 == 0 != otherWay ? 1 : -1; // which way along the street they're coming from. They drive on the right
            float pulls = otherWay ? 4 : 12, k = Math.Clamp(1 - left / pulls, 0, 1);
            var map = Road.At(along + from * left, from + (side - from) * k * k * (3 - 2 * k));
            var at = Road.InLot(lot, map.X, map.Y);
            yaw = (Road.Turned(along + from * left, from > 0 ? 270 : 90) - Road.Lot(lot).yaw + 720) % 360;
            return new Vector3(at.X, van.Y, at.Y);
        }

        /// <summary>How far behind the van they stop.</summary>
        public const float StopsShort = 6.5f;

        /// <summary>For one break-in. Chance is from 0 to 1.</summary>
        public static float Response(int lot, double chance, bool shop = false) => Average(lot, shop) * (6 + 2 * (float)chance) / 7;
    }

    /// <summary>
    /// How well a cop at a run has got going. They're faster than any burglar in a straight line, but they can't turn: a sharp corner costs
    /// them more than half a second, and so does stopping for a door. (docs/plan-cops.md)
    /// </summary>
    public struct Stride
    {
        /// <summary>Flat out, in meters a second. A burglar sprints at 6.</summary>
        public const float FlatOut = 6.6f;

        const float GetsGoing = 0.7f, Slowest = 0.35f; // seconds, and a share of flat out

        Vector2 _going; // the way they've been running lately, and shorter than 1 until they're up to speed

        /// <summary>How fast they can run that way right now.</summary>
        public float Toward(Vector2 way) => FlatOut * (way.Length() < 0.001f ? Slowest : Math.Clamp(Vector2.Dot(Vector2.Normalize(way), _going), Slowest, 1));

        /// <summary>The way they really went this step, or nothing if they didn't.</summary>
        public void Went(Vector2 way, float dt) =>
            _going = Vector2.Lerp(way.Length() < 0.001f ? Vector2.Zero : Vector2.Normalize(way), _going, MathF.Exp(-dt / GetsGoing));
    }
}
