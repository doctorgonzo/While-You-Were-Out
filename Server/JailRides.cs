using System.Collections.Concurrent;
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
    sealed class Ride(int id, Vector2 caught, int lot, (Vector2 at, float yaw, bool isSecond)? parked, int was = 0, bool comes = false)
    {
        public readonly int Id = id;
        public readonly Vector2 Caught = caught, From = parked?.at ?? caught;
        public readonly int Lot = lot; // the one they were robbing, or -1
        public readonly int Was = was; // the number it had while it was chasing them
        public readonly (Vector2 at, float yaw, bool isSecond)? Parked = parked;
        public readonly DateTime Began = DateTime.UtcNow;
        public readonly JailRide Car = new(parked?.at ?? caught, parked?.yaw, comes);
        public readonly bool Comes = comes;

        sealed record Heard(float So, float Rate, float Side, float Leans, float Speed, DateTime At);

        // Swapped whole, since anybody might be asking. With nobody minding the road it goes at its own speed.
        volatile Heard _heard = new(0, 1, 0, 0, 0, DateTime.UtcNow);
        RideAround? _going;
        const float Minded = 1; // seconds since anybody last did

        /// <summary>How far along it is, in seconds on an empty road. That never goes back.</summary>
        public float Now
        {
            get
            {
                var h = _heard;
                float since = MathF.Max(0, (float)(DateTime.UtcNow - h.At).TotalSeconds);
                return h.So + h.Rate * Math.Min(since, Minded) + Math.Max(0, since - Minded);
            }
        }

        public float Rate => _heard.Rate;
        public float Side => _heard.Side;
        public float Leans => _heard.Leans;

        /// <summary>Where it is, around whatever was in the way.</summary>
        public (Vector2 at, float yaw, float speed) Where
        {
            get
            {
                var h = _heard;
                float so = Now;
                var (at, yaw, speed) = RideAround.Beside(Car.At(so), h.Side, h.Leans);
                return (at, yaw, speed * h.Rate);
            }
        }

        /// <summary>Moves it on past whatever's in the road. Called with the rides held.</summary>
        public void Drive(IReadOnlyList<InTheRoad> things, IReadOnlyList<Vector2> people)
        {
            var now = DateTime.UtcNow;
            _going ??= new RideAround(Car);
            _going.Run(Math.Clamp((float)(now - _heard.At).TotalSeconds, 0, Minded), things, people);
            _heard = new(Math.Max(_going.So, Now), _going.Rate, _going.Side, _going.Leans, _going.Speed, now);
            _going.CatchUp(_heard.So);
        }

        public bool HasThem => Now < Car.Takes;
        public bool IsHere => Now >= Car.Arrives;
    }

    const int FirstRide = 1_000_000; // clear of the numbers Pursuits gives its own cars
    const float SameCar = 20, SeenLeaving = 90; // meters

    readonly List<(Ride ride, long who)> _rides = [];
    readonly bool _ridesOn;
    int _rideCount;

    // Whoever a car's been sent for. The police ask whether to stay with them, with locks of their own held, so this one needs none.
    readonly ConcurrentDictionary<long, Ride> _sent = new();

    /// <summary>Whether somebody's in cuffs with no car there for them yet.</summary>
    bool IsKept(long account)
    {
        if (!_sent.TryGetValue(account, out var ride)) return false;
        if (!ride.IsHere) return true;
        _sent.TryRemove(new(account, ride));
        return false;
    }

    /// <summary>All of them, past whatever's in the road.</summary>
    void DriveRides(IReadOnlyList<InTheRoad> things, IReadOnlyList<Vector2> people)
    {
        lock (_rides)
            foreach (var ride in _rides.Select(r => r.ride).Distinct()) ride.Drive(things, people);
    }

    /// <summary>In the back of a police car, if they're arrested anywhere but the jail. Whoever's caught with them goes in the same one. It's the one that came for them, if that's parked outside. Null puts them straight in the cell.</summary>
    Ride? TakeAway(long account)
    {
        bool plays = _walkers.IsHeard(account);
        if (!_ridesOn || !plays && !_walkers.IsLeftStanding(account) || _walkers.CuffedAt(account) is not { } from || !JailRide.Needed(from)) return null;
        lock (_rides)
        {
            int lot = _walkers.ArrestedOn(account);
            Ride New()
            {
                int id = FirstRide + ++_rideCount;
                if (_walkers.TakePoliceCar(account) is { } parked) return new(id, from, lot, parked);
                return _walkers.TakeChaseCar(account) is { } chased ? new(id, from, -1, (chased.at, chased.yaw, false), chased.id) : new(id, from, lot, null, 0, comes: true);
            }
            var ride = _rides.Find(r => (lot >= 0 && r.ride.Lot == lot || Vector2.Distance(r.ride.Caught, from) < SameCar) && r.ride.Now < r.ride.Car.Arrives + JailRide.Loads).ride
                ?? New();
            _rides.Add((ride, account));
            if (!ride.IsHere) _sent[account] = ride;
            return plays ? ride : null; // for somebody who's quit, it's only to be looked at: they're in the cell already
        }
    }

    /// <summary>Whether they're standing there in cuffs till a car comes, still playing or not.</summary>
    bool IsWaiting(long account)
    {
        if (_in.TryGetValue(account, out var p) && p.IsWaiting) return true;
        if (!_ridesOn || p == null || _walkers.IsHeard(account)) return false;
        lock (_rides) return _rides.FindLast(r => r.who == account).ride is { IsHere: false };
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
            var ride = _rides.FindLast(r => r.who == account && r.ride.HasThem && r.ride.IsHere).ride;
            if (ride == null) return null;
            var (at, yaw, _) = ride.Where;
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
        var (at, yaw, speed) = p.Ride.Where;
        if (!p.Ride.IsHere)
        {
            var sent = new Walkers.InCar(p.Ride.Id, yaw, MathF.Round(speed, 1), MathF.Round(p.Ride.Car.Takes - so, 1), MathF.Round(p.Ride.Car.Takes, 1))
            {
                Comes = MathF.Max(0.01f, MathF.Round(p.Ride.Car.Arrives - so, 2)), X = p.Stands.at.X, Y = p.Stands.y, Z = p.Stands.at.Y,
            };
            return new Walkers.Locked(p.Cell, p.Stands.at, p.Spot, (int)Math.Ceiling(p.Left), p.Fine, Jail.AfterWaiting(p.Fine, p.First), p.First, p.N) { Tries = p.Tries, Sent = sent, Under = p.Stands.y };
        }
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
            _rides.RemoveAll(r => r.ride.Now > r.ride.Car.Over || r.ride.Now > r.ride.Car.Takes + JailRide.Waits && !_walkers.IsAnybodyNear(r.ride.Where.at, SeenLeaving));
            return [.. _rides.DistinctBy(r => r.ride.Id).Select(r =>
            {
                var (at, yaw, speed) = r.ride.Where;
                return new Walkers.PoliceCar(r.ride.Id, r.who, at, yaw, speed, r.ride.HasThem) { From = r.ride.From, So = r.ride.Now, ParkedAt = r.ride.Parked == null ? -1 : r.ride.Lot, Facing = r.ride.Parked?.yaw ?? 0, IsSecond = r.ride.Parked?.isSecond == true, IsParked = r.ride.Parked != null, Comes = r.ride.Comes, Was = r.ride.Was, Rate = r.ride.Rate, Side = r.ride.Side, Leans = r.ride.Leans };
            })];
        }
    }
}
