using System;

namespace WhileYouWereOut.Rules
{
    public enum CarIs { Parked, Driving, Gone }

    /// <summary>
    /// The cars at the curb, going to work and back. Only some of the houses have one, and whoever lives in those walks out to it, drives off the
    /// way it's facing, and comes back in from the other end, so it's parked the same way around as before. Like everything else that people do
    /// here, it all comes from the lot and the town's clock. (docs/plan-people.md)
    /// </summary>
    public static class OwnersCars
    {
        const float Slowest = 6.4f, Fastest = 7.6f, Braking = 3, PullsOut = 14; // meters a second, seconds, and meters

        /// <summary>Seconds between somebody getting to their car and it moving, and between it stopping and them being out of it.</summary>
        public const float GetsIn = 1.8f;

        /// <summary>Seconds that it's still on the road for once it's stopped, so it can finish pulling in.</summary>
        public const float Settles = 1;

        // The rest of the traffic has numbers from none up. There and back are two different ones, so being held up on the way out isn't being late home.
        public static int LeavingId(int lot) => -1 - 2 * lot;
        public static int ComingId(int lot) => -2 - 2 * lot;

        static float SpeedOf(int lot) => new Luck(lot + 1, 51).Next(Slowest, Fastest);

        /// <summary>How long it takes to get this far, starting from a stop. It's the same for stopping.</summary>
        static float Takes(float far, float speed) => far / speed + Braking / 2;
        static float FarOff(float seconds, float speed) => seconds < Braking ? speed * seconds * seconds / (2 * Braking) : speed * (seconds - Braking / 2);

        /// <summary>
        /// Where one is at a moment. Walks is how late its owner is on foot, and late is how long the road's held up each of its two trips, by
        /// number. Going is only filled in while it's driving.
        /// </summary>
        public static CarIs At(in ParkedCar car, int perSide, double clock, float walks, Func<int, float> late, out Motorist going)
        {
            going = default;
            if (!(car.Owner is int lot)) return CarIs.Parked;
            double coming = clock - (late?.Invoke(ComingId(lot)) ?? 0);
            // One that's been held up can still be on its way when it's past the time they'd have been in.
            var outing = Lives.OutNow(lot, clock);
            if (outing == null || outing.What != Errand.None) outing = Lives.OutNow(lot, coming);
            if (!(outing?.Drives(perSide) is { } times)) return CarIs.Parked;
            float speed = SpeedOf(lot);
            int way = car.Left > 0 ? -1 : 1;
            float west = Road.WestEnd - Road.OutOfSight, east = Road.NorthEnd(perSide) + Road.OutOfSight;
            float there = Takes(way > 0 ? east - car.Along : car.Along - west, speed), back = Takes(way > 0 ? car.Along - west : east - car.Along, speed);
            if (coming >= times.stops - back)
            {
                float left = (float)(times.stops - coming);
                if (left < -Settles) return CarIs.Parked;
                going = On(car, ComingId(lot), way, Math.Max(0, left), -1, speed);
                return CarIs.Driving;
            }
            double since = clock - walks - (late?.Invoke(LeavingId(lot)) ?? 0) - times.starts;
            if (since < 0) return CarIs.Parked;
            if (since >= there) return CarIs.Gone;
            going = On(car, LeavingId(lot), way, (float)since, 1, speed);
            return CarIs.Driving;
        }

        /// <summary>This one, stopped where it parks, but still on the road: something's in its spot, so it's next to it.</summary>
        public static Motorist Standing(in ParkedCar car, int lot) => On(car, ComingId(lot), car.Left > 0 ? -1 : 1, 0, -1, 1);

        static Motorist On(in ParkedCar car, int id, int way, float seconds, int side, float speed)
        {
            // From the curb over to its lane, or the other way around.
            float far = FarOff(seconds, speed), k = Math.Min(1, far / PullsOut);
            k = k * k * (3 - 2 * k);
            return new Motorist
            {
                Id = id, Model = car.Model, Way = way, Along = car.Along + side * way * far, Left = car.Left + (-way * Motorists.Lane - car.Left) * k, Speed = speed * Math.Min(1, seconds / Braking),
            };
        }
    }
}
