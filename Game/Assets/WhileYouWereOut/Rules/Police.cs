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
        /// <param name="behind">How far behind the usual spot it stops, along the road from the van, whichever way it came. (BreakIn.SpotOf)</param>
        public static Vector3 Coming(int lot, Vector3 van, float left, bool otherWay, out float yaw, float behind = 0)
        {
            var spot = van + new Vector3(StopsShort, 0, 0);
            yaw = otherWay ? 90 : 270;
            if (left <= 0 && behind == 0) return spot;
            left = Math.Max(0, left);
            // They brake for the last of it, and make up for it further back, so they're still there on time.
            if (left < Brakes) left = left / Brakes * left * (2 - left / Brakes);
            if (lot < 0) return spot + new Vector3((otherWay ? -left : left) + behind, 0, 0);
            var stop = Road.OutOfLot(lot, spot.X, spot.Z);
            var (along, side) = Road.From(stop.X, stop.Y);
            int from = lot % 2 == 0 != otherWay ? 1 : -1; // which way along the street they're coming from. They drive on the right
            along += (lot % 2 == 0 ? 1 : -1) * behind;
            float pulls = otherWay ? 7 : 12, k = Math.Clamp(1 - left / pulls, 0, 1);
            var map = Road.At(along + from * left, from + (side - from) * k * k * k * (k * (6 * k - 15) + 10));
            var at = Road.InLot(lot, map.X, map.Y);
            // Pointing the way they're going, and not sliding over sideways. (Issue 48)
            float steers = MathF.Atan((side - from) * 30 * k * k * (1 - k) * (1 - k) / pulls) * from * 180 / MathF.PI;
            yaw = (Road.Turned(along + from * left, from > 0 ? 270 : 90) - Road.Lot(lot).yaw + steers + 720) % 360;
            return new Vector3(at.X, van.Y, at.Y);
        }

        /// <summary>
        /// Where their car is this long after it set off again, measured like Coming. It backs up from behind the van first, pulls out around it,
        /// and carries on the way it was going. With two of them, the one behind has to go first.
        /// </summary>
        public static Vector3 Leaving(int lot, Vector3 van, float time, bool otherWay, out float yaw, float behind = 0)
        {
            float back = otherWay ? 0 : BacksUp, backing = otherWay ? 0 : 3, on = Math.Max(0, time - backing);
            const float top = 9, getsGoing = 2;
            float went = on < top / getsGoing ? getsGoing * on * on / 2 : top * on - top * top / getsGoing / 2;
            float u = time < backing ? Math.Max(0, time) / backing : 1, gone = went - back * u * u * (3 - 2 * u);
            var spot = van + new Vector3(StopsShort, 0, 0);
            yaw = otherWay ? 90 : 270;
            if (lot < 0) return spot + new Vector3((otherWay ? gone : -gone) + behind, 0, 0);
            var stop = Road.OutOfLot(lot, spot.X, spot.Z);
            var (along, side) = Road.From(stop.X, stop.Y);
            int from = lot % 2 == 0 != otherWay ? 1 : -1;
            along += (lot % 2 == 0 ? 1 : -1) * behind - from * gone;
            float pulls = otherWay ? 10 : 7, k = Math.Clamp(went / pulls, 0, 1);
            var map = Road.At(along, side + (from - side) * k * k * k * (k * (6 * k - 15) + 10));
            var at = Road.InLot(lot, map.X, map.Y);
            float steers = MathF.Atan((from - side) * 30 * k * k * (1 - k) * (1 - k) / pulls) * from * 180 / MathF.PI;
            yaw = (Road.Turned(along, from > 0 ? 270 : 90) - Road.Lot(lot).yaw + steers + 720) % 360;
            return new Vector3(at.X, van.Y, at.Y);
        }

        const float BacksUp = 5; // meters

        /// <summary>How long the first car waits for the second to back up and get past it.</summary>
        public const float AfterTheSecond = 7;

        /// <summary>How far behind the van they stop.</summary>
        public const float StopsShort = 6.5f;

        const float Brakes = 30; // meters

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
