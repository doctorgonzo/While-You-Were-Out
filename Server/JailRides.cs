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
    sealed class Ride(int id, Vector2 from)
    {
        public readonly int Id = id;
        public readonly Vector2 From = from;
        public readonly DateTime Began = DateTime.UtcNow;
        public readonly JailRide Car = new(from);
        public float Now => (float)(DateTime.UtcNow - Began).TotalSeconds;
        public bool HasThem => Now < Car.Takes;
    }

    const int FirstRide = 1_000_000; // clear of the numbers Pursuits gives its own cars
    const float SameCar = 20, SeenLeaving = 90; // meters
    const double SameTime = JailRide.Loads; // seconds, since it doesn't wait for anybody after that

    readonly List<(Ride ride, long who)> _rides = [];
    readonly bool _ridesOn;
    int _rideCount;

    /// <summary>In the back of a police car, if they're arrested anywhere but the jail. Whoever's caught with them goes in the same one. Null puts them straight in the cell.</summary>
    Ride? TakeAway(long account)
    {
        if (!_ridesOn || !_walkers.IsHeard(account) || _walkers.SpotOf(account) is not { at: var from } || !JailRide.Needed(from)) return null;
        lock (_rides)
        {
            var ride = _rides.Find(r => Vector2.Distance(r.ride.From, from) < SameCar && (DateTime.UtcNow - r.ride.Began).TotalSeconds < SameTime).ride ?? new Ride(FirstRide + ++_rideCount, from);
            _rides.Add((ride, account));
            return ride;
        }
    }

    bool IsRiding(long account) => _in.TryGetValue(account, out var p) && p.IsRiding;

    /// <summary>Where they are on the way there. Null once they've arrived, or if they quit: closing the game's no way out of it, and it's no way to wait in the car. Called with them held.</summary>
    static Walkers.Locked? OnTheWay(Prisoner p, DateTime now)
    {
        if (p.Ride == null) return null;
        if (now - p.Heard > QuitAfter) p.Ride = null;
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
                return new Walkers.PoliceCar(r.ride.Id, r.who, at, yaw, speed, r.ride.HasThem) { From = r.ride.From, So = r.ride.Now };
            })];
        }
    }
}
