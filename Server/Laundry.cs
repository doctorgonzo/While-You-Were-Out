using System.Numerics;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Who's hiding in the laundry at the jail, and which cart the driver takes. The rest of it comes from the time, in LaundryRun. Nobody
/// can see somebody in there, unless a cop was after them when they climbed in. (docs/plan-jailbreak.md, step 1)
/// </summary>
public sealed class Laundry
{
    sealed class Hider
    {
        public int Cart;
        public DateTime Since = DateTime.UtcNow, SeenUntil;
        public bool Known; // somebody saw them climb in. Whoever's lost them by then has lost them
        public long? Boarded; // the trip it was when they were wheeled onto the truck
    }

    static readonly TimeSpan QuitAfter = TimeSpan.FromSeconds(10), SeenFor = TimeSpan.FromSeconds(3);

    readonly Dictionary<long, Hider> _hiding = [];
    readonly Lock _gate = new();
    readonly Accounts _accounts;
    readonly Walkers _walkers;
    readonly Walls _walls;
    long _trip = LaundryRun.Now(Town.Now).trip;
    int _last, _next = -1; // the cart that went out with this trip, and the one that goes with the one after it, once he's picked

    public Laundry(Accounts accounts, Walkers walkers, Walls walls, Evidence evidence)
    {
        (_accounts, _walkers, _walls) = (accounts, walkers, walls);
        walkers.HidingIn = Where;
        walls.IsNoticed = at =>
        {
            var (_, into, last, next) = Now();
            return LaundryRun.Notices(LaundryRun.At(into, last, next), at);
        };
        evidence.Laundry = () =>
        {
            var (trip, into, last, next) = Now();
            var scene = LaundryRun.At(into, last, next);
            return (trip, last, next, (scene.GateOpen ? Jail.TruckGate : 0) | (scene.DockOpen ? Jail.Dock : 0));
        };
    }

    public void Map(WebApplication app) => app.MapPost("/station/hide", Hide);

    /// <summary>How far along it all is. He picks a cart as soon as anybody asks after it's time to: the one somebody's been in longest, if there is one.</summary>
    (long trip, float into, int last, int next) Now()
    {
        lock (_gate)
        {
            var (trip, into) = LaundryRun.Now(Town.Now);
            if (trip != _trip)
            {
                // Nobody was asking, so he took whichever he usually would.
                for (long missed = Math.Clamp(trip - _trip, 1, 6); missed > 0; missed--) (_last, _next) = (_next >= 0 ? _next : LaundryRun.Usual(_last), -1);
                _trip = trip;
            }
            if (_next < 0 && into >= LaundryRun.Picks(_last))
                _next = _hiding.Where(h => h.Value.Boarded == null && h.Value.Cart != _last && !IsSeen(h.Key, h.Value)).OrderBy(h => h.Value.Since).Select(h => (int?)h.Value.Cart).FirstOrDefault() ?? LaundryRun.Usual(_last);
            foreach (var (account, hider) in _hiding.ToList())
            {
                if (_walkers.QuietFor(account) > QuitAfter)
                {
                    _hiding.Remove(account);
                    continue;
                }
                if (hider.Boarded == null && _next == hider.Cart && into >= LaundryRun.Loaded(_last, _next)) hider.Boarded = trip;
                // Off the truck on the far side of the block.
                if (hider.Boarded is { } boarded && (trip > boarded + 1 || trip == boarded + 1 && into >= LaundryRun.StopsAt + 1)) _hiding.Remove(account);
            }
            return (trip, into, _last, _next);
        }
    }

    bool IsSeen(long account, Hider hider) => hider.Known && (DateTime.UtcNow < hider.SeenUntil || _walls.IsHunted(account));

    /// <summary>Where somebody hiding is, if they are, and whether a cop knows it.</summary>
    Walkers.Hiding? Where(long account)
    {
        lock (_gate)
        {
            if (_hiding.Count == 0 || !_hiding.ContainsKey(account)) return null;
            var (_, into, last, next) = Now();
            if (!_hiding.TryGetValue(account, out var hider)) return null;
            var (at, yaw, truck) = LaundryRun.Hidden(hider.Cart, into, last, next);
            if (hider.Boarded != null) (at, yaw, truck) = LaundryRun.At(into, last, next) is var scene ? (scene.Truck, scene.TruckYaw, true) : default;
            return new Walkers.Hiding(hider.Cart, at, yaw, truck, IsSeen(account, hider));
        }
    }

    /// <summary>Somebody's pulled them out, or their game's gone.</summary>
    public void Drop(long account)
    {
        lock (_gate) _hiding.Remove(account);
    }


    sealed record HideIn(int Cart);

    /// <summary>Into a cart, or out again with -1. Nobody gets in or out of one that's being wheeled along.</summary>
    IResult Hide(HttpRequest request, HideIn given)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (given.Cart < 0)
        {
            var (_, into, last, next) = Now();
            lock (_gate)
            {
                if (!_hiding.TryGetValue(who.Id, out var hider)) return Results.NoContent();
                if (hider.Boarded != null || (LaundryRun.Home(into, last, next) & 1 << hider.Cart) == 0) return Results.BadRequest("Not now. Keep still.");
                _hiding.Remove(who.Id);
            }
            return Results.NoContent();
        }
        if (given.Cart >= LaundryRun.Carts.Length) return Results.BadRequest("There's nothing like that.");
        if (_walkers.HidingIn(who.Id) != null) return Results.NoContent();
        var cart = LaundryRun.Carts[given.Cart].at;
        if (_walkers.FeetOnStreet(who.Id) is not { } feet || !Jail.IsRestricted(feet) || Vector2.Distance(feet, cart) > LaundryRun.Reach + 0.6f) return Results.BadRequest("You're too far away.");
        bool seen = _walls.JailCops.Any(cop => JailRound.Notices(cop, feet)) || _walls.IsNoticed(feet) || _walls.IsWatched(who.Id, feet);
        {
            var (_, into, last, next) = Now();
            lock (_gate)
            {
                if ((LaundryRun.Home(into, last, next) & 1 << given.Cart) == 0) return Results.BadRequest("It's gone.");
                if (_hiding.Values.Any(h => h.Boarded == null && h.Cart == given.Cart)) return Results.BadRequest("Somebody's already in there.");
                _hiding[who.Id] = new Hider { Cart = given.Cart, Known = seen, SeenUntil = DateTime.UtcNow + SeenFor };
            }
        }
        Terminal.Say("HEIST", $"{Terminal.Name(who)} is hiding in the laundry at the jail", Shade.Loud);
        return Results.NoContent();
    }
}
