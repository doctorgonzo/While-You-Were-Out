using System.Numerics;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// The ride to the jail after an arrest. It's never written down: the cell is, right away, so quitting on the way there or restarting the server
/// puts them in it. Off unless the settings say jailRide, until the game can show it. (docs/plan-seamless.md, step 4)
/// </summary>
public sealed partial class Lockup
{
    /// <summary>A police car with somebody in the back. It goes the whole way whether or not they're still playing.</summary>
    sealed class Ride(int id, Vector2 caught, int lot, (Vector2 at, float yaw, bool isSecond)? parked)
    {
        public readonly int Id = id;
        public readonly Vector2 Caught = caught, From = parked?.at ?? caught;
        public readonly int Lot = lot; // the one they were robbing, or -1
        public readonly (Vector2 at, float yaw, bool isSecond)? Parked = parked;
        public readonly DateTime Began = DateTime.UtcNow;
        public readonly JailRide Car = new(parked?.at ?? caught, parked?.yaw);
        public float Now => (float)(DateTime.UtcNow - Began).TotalSeconds;
        public bool HasThem => Now < Car.Takes;
    }

    const int FirstRide = 1_000_000; // clear of the numbers Pursuits gives its own cars
    const float SameCar = 20, SeenLeaving = 90; // meters
    const double SameTime = JailRide.Loads; // seconds, since it doesn't wait for anybody after that

    readonly List<(Ride ride, long who)> _rides = [];
    readonly bool _ridesOn;
    int _rideCount;

    /// <summary>In the back of a police car, if they're arrested anywhere but the jail. Whoever's caught with them goes in the same one. It's the one that came for them, if that's parked outside. Null puts them straight in the cell.</summary>
    Ride? TakeAway(long account)
    {
        bool plays = _walkers.IsHeard(account);
        if (!_ridesOn || !plays && !_walkers.IsLeftStanding(account) || _walkers.CuffedAt(account) is not { } from || !JailRide.Needed(from)) return null;
        lock (_rides)
        {
            int lot = _walkers.ArrestedOn(account);
            var ride = _rides.Find(r => (lot >= 0 && r.ride.Lot == lot || Vector2.Distance(r.ride.Caught, from) < SameCar) && (DateTime.UtcNow - r.ride.Began).TotalSeconds < SameTime).ride
                ?? new Ride(FirstRide + ++_rideCount, from, lot, _walkers.TakePoliceCar(account));
            _rides.Add((ride, account));
            return plays ? ride : null; // for somebody who's quit, it's only to be looked at: they're in the cell already
        }
    }

    /// <summary>
    /// The car somebody who's quit is still seen in the back of, and where it is, till it gets there. As far as anything that counts goes they're in
    /// the cell, and that's where they are if they come back.
    /// </summary>
    (int id, Vector2 at, float yaw)? SeenRiding(long account)
    {
        if (!_ridesOn || _walkers.SpotOf(account) != null) return null; // that's as soon as the street counts them as quiet
        lock (_rides)
        {
            var ride = _rides.FindLast(r => r.who == account && r.ride.HasThem).ride;
            if (ride == null) return null;
            var (at, yaw, _) = ride.Car.At(ride.Now);
            return (ride.Id, at, yaw);
        }
    }

    /// <summary>Where they are on the way there. Null once they've arrived, or if they quit: closing the game's no way out of it, and it's no way to wait in the car. Called with them held.</summary>
    static Walkers.Locked? OnTheWay(Prisoner p, DateTime now)
    {
        if (p.Ride == null) return null;
        if (now - p.Heard > QuitAfter) (p.Ride, p.Walks) = (null, false);
        if (!p.IsRiding) return null;
        p.Heard = now;
        float so = p.Ride!.Now;
        var (at, yaw, speed) = p.Ride.Car.At(so);
        return new Walkers.Locked(p.Cell, at, p.Spot, (int)Math.Ceiling(p.Left), p.Fine, Jail.AfterWaiting(p.Fine, p.First), p.First, p.N)
        {
            Tries = p.Tries, Ride = new Walkers.InCar(p.Ride.Id, yaw, MathF.Round(speed, 1), MathF.Round(p.Ride.Car.Takes - so, 1), MathF.Round(p.Ride.Car.Takes, 1)),
        };
    }

    /// <summary>The cars there are to see. One that's dropped them off is gone once there's nobody around to see it go.</summary>
    List<Walkers.PoliceCar> RidesNow()
    {
        lock (_rides)
        {
            _rides.RemoveAll(r => r.ride.Now > r.ride.Car.Over || r.ride.Now > r.ride.Car.Takes + JailRide.Waits && !_walkers.IsAnybodyNear(r.ride.Car.At(r.ride.Now).at, SeenLeaving));
            return [.. _rides.DistinctBy(r => r.ride.Id).Select(r =>
            {
                var (at, yaw, speed) = r.ride.Car.At(r.ride.Now);
                return new Walkers.PoliceCar(r.ride.Id, r.who, at, yaw, speed, r.ride.HasThem) { From = r.ride.From, So = r.ride.Now, ParkedAt = r.ride.Parked == null ? -1 : r.ride.Lot, Facing = r.ride.Parked?.yaw ?? 0, IsSecond = r.ride.Parked?.isSecond == true };
            })];
        }
    }
}
