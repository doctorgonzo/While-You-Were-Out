using System.Collections.Concurrent;
using System.Numerics;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// A cop walking somebody in from the car, and out again when they're let go. Like the ride, it's never written down: quitting on the way in
/// puts them in the cell, and quitting on the way out, they're out. Off unless the settings say jailWalk. (docs/plan-seamless.md, step 4)
/// </summary>
public sealed partial class Lockup
{
    sealed class Walk(int id, Vector2 from, int cell, int spot, bool isOut, DateTime began)
    {
        public readonly int Id = id, Cell = cell, Spot = spot;
        public readonly Vector2 From = from;
        public readonly bool IsOut = isOut;
        public readonly DateTime Began = began;
        public readonly JailWalk Way = new(from, cell, spot, isOut);
        public DateTime Heard = DateTime.UtcNow;
        public float Now => (float)(DateTime.UtcNow - Began).TotalSeconds;
        public bool HasThem => Now < Way.Takes;
    }

    const float SeenWalking = 90; // meters

    readonly List<(Walk walk, long who)> _walks = [];
    readonly ConcurrentDictionary<long, Walk> _goingOut = new(); // free already, as far as anything that counts goes
    readonly bool _walksOn;
    int _walkCount;

    bool IsWalkedOut(long account) => _goingOut.TryGetValue(account, out var walk) && walk.HasThem;

    /// <summary>One more on their way, behind anybody who set off from the same place just now.</summary>
    Walk SetOff(long account, Vector2 from, int cell, int spot, bool isOut, DateTime began)
    {
        lock (_walks)
        {
            while (_walks.Any(w => w.walk.IsOut == isOut && Vector2.Distance(w.walk.From, from) < 2 && Math.Abs((w.walk.Began - began).TotalSeconds) < JailWalk.Apart - 0.1)) began = began.AddSeconds(JailWalk.Apart);
            var walk = new Walk(++_walkCount, from, cell, spot, isOut, began);
            _walks.RemoveAll(w => w.who == account);
            _walks.Add((walk, account));
            return walk;
        }
    }

    /// <summary>Whoever quit halfway isn't being walked anywhere any more.</summary>
    void Forsake(long account)
    {
        lock (_walks) _walks.RemoveAll(w => w.who == account);
    }

    /// <summary>Caught at the jail, they're walked in from right there.</summary>
    Walk? WalkFromHere(long account, int cell, int spot) =>
        _walksOn && _walkers.IsHeard(account) && _walkers.SpotOf(account) is { at: var from } && !JailRide.Needed(from) ? SetOff(account, from, cell, spot, false, DateTime.UtcNow) : null;

    /// <summary>Where they are between the car and the cell. Their time's running already. Null once they're in it, or if they quit. Called with them held.</summary>
    Walkers.Locked? WalkedIn(long account, Prisoner p, DateTime now)
    {
        bool quit = now - p.Heard > QuitAfter;
        if (p.Walks && !quit && p.Ride is { HasThem: false } ride) p.Walk = SetOff(account, JailWalk.FromCar(ride.Car), p.Cell, p.Spot, false, ride.Began.AddSeconds(ride.Car.Takes));
        p.Walks = false;
        if (quit && p.Walk != null)
        {
            p.Walk = null;
            Forsake(account);
        }
        if (p.Walk is not { HasThem: true } walk) return null;
        p.Left = Math.Max(Math.Min(p.Left, JailWalk.AtLeast), p.Left - Math.Clamp((now - p.Heard).TotalSeconds, 0, MostAtOnce));
        p.Heard = now;
        return new Walkers.Locked(p.Cell, walk.Way.At(walk.Now).at, p.Spot, (int)Math.Ceiling(p.Left), p.Fine, Jail.AfterWaiting(p.Fine, p.First), p.First, p.N) { Tries = p.Tries, Walk = walk.Way.At(walk.Now).yaw };
    }

    /// <summary>They've paid, or done their time, so somebody comes for them. Nobody comes for a game that isn't there to see it.</summary>
    void WalkOut(long account, Prisoner p, int pays)
    {
        if (!_walksOn || !_walkers.IsHeard(account) || _walkers.SpotOf(account) is not { at: var at })
        {
            LetGo(account, p, pays);
            return;
        }
        // The cop first, so there's never a moment when they're out of the cell with nobody walking them.
        var walk = _goingOut[account] = SetOff(account, Jail.IsInCell(p.Cell, at) ? Jail.KeepIn(p.Cell, at) : Jail.InCell(p.Cell, p.Spot), p.Cell, p.Spot, true, DateTime.UtcNow);
        // Unless somebody got there first.
        if (!LetGo(account, p, pays) && _in.ContainsKey(account) && _goingOut.TryRemove(KeyValuePair.Create(account, walk))) Forsake(account);
    }

    /// <summary>Where they are between the cell and the front door. Null once they're there, or if they quit.</summary>
    Walkers.Locked? WalkedOut(long account)
    {
        if (!_goingOut.TryGetValue(account, out var walk)) return null;
        var now = DateTime.UtcNow;
        if (!walk.HasThem || now - walk.Heard > QuitAfter)
        {
            _goingOut.TryRemove(KeyValuePair.Create(account, walk));
            if (walk.HasThem) Forsake(account);
            return null;
        }
        walk.Heard = now;
        var (at, yaw) = walk.Way.At(walk.Now);
        return new Walkers.Locked(walk.Cell, at, walk.Spot, 0, 0, 0, false, 0) { Walk = yaw };
    }

    /// <summary>The ones there are to see near a spot, theirs included. A game works out the rest from where it began.</summary>
    /// <param name="walked">What they've just been told about themselves, so the two always agree.</param>
    List<object> WalksNear(long account, Vector2 here, bool walked)
    {
        lock (_walks)
        {
            if (_walks.Count == 0) return [];
            _walks.RemoveAll(w => w.walk.Now > w.walk.Way.Over);
            // Somebody who's quit isn't anywhere to be seen, so nobody's walking them. The cop still goes back.
            return [.. _walks.Where(w => !w.walk.HasThem || _walkers.IsHeard(w.who)).Where(w => w.who == account || Vector2.Distance(w.walk.Way.At(w.walk.Now).at, here) < SeenWalking || Vector2.Distance(w.walk.Way.CopAt(w.walk.Now).at, here) < SeenWalking).Select(w => new
            {
                id = w.walk.Id, key = _walkers.KeyOf(w.who), mine = w.who == account && walked, isOut = w.walk.IsOut, cell = w.walk.Cell, spot = w.walk.Spot, fromX = w.walk.From.X, fromZ = w.walk.From.Y, so = MathF.Round(w.walk.Now, 2),
            })];
        }
    }
}
