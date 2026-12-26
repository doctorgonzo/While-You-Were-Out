using System.Numerics;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Somebody whose game's gone quiet, whether they quit or their internet dropped. If anybody can see them they stand there for a minute, and then they
/// drive off in their van, or walk if it's nowhere near, until nobody can. It's only how it looks: they aren't playing, so they see nothing, they're
/// in nobody's way, and they don't take up a place. Whoever the police are after stays right there and gets arrested. (docs/plan-seamless.md)
/// </summary>
public sealed partial class Walkers
{
    const float SeesInside = 40; // meters, for somebody who's in a building
    const float Ahead = 4.5f, TooClose = 2.2f;
    static readonly TimeSpan MindsQuiet = TimeSpan.FromSeconds(0.1), StuckFor = TimeSpan.FromSeconds(10);
    static readonly TimeSpan GettingIn = TimeSpan.FromSeconds(2.5); // everybody's game shows them climb in, which takes up to 1.7 (Boarding)
    readonly object _minding = new();
    DateTime _minded;

    sealed class Quitting
    {
        public bool Hidden, VanHidden; // nobody can see them, or it. Once that's so, they're gone
        public Departure? Way;
        public (Spot from, bool crew, Task<(Departure? way, bool toVan)> route)? Plan; // being worked out, for as long as they're still where they were
        public float So; // seconds along it
        public bool ToVan;
        public DateTime Ran = DateTime.UtcNow, Moved = DateTime.UtcNow, GetsIn;
    }

    /// <summary>Whether they're still there to be looked at, though their game's gone quiet.</summary>
    static bool IsLingering(Person person) => person.Quit is { Hidden: false } or { VanHidden: false } || IsJustQuiet(person);

    /// <summary>
    /// Their game's only now been quiet for long enough, and MindQuiet hasn't come around to them yet. Nobody's gone till it has: they'd be forgotten in
    /// front of whoever's looking, and out of the back of a police car. The same goes for somebody who quit on a job that's only now over, or at home.
    /// </summary>
    static bool IsJustQuiet(Person person)
    {
        var (now, since) = (DateTime.UtcNow, person.Heard + GoneAfter);
        if (now <= since || person.Quit != null) return false;
        return now - (person.Excused > since ? person.Excused : since) < MindsQuiet + TimeSpan.FromSeconds(1);
    }

    /// <summary>They've quit, and they're still there for anybody who can see them.</summary>
    static bool IsLeft(Person person) => person.Quit is { Hidden: false } || IsJustQuiet(person);

    /// <summary>Where they are, for as long as anybody can see them there.</summary>
    static Vector2? StoodAt(Person person) => IsLeft(person) && person.At is { } at && at.How != Indoors ? at.How == Driving ? at.VanAt : at.At : null;

    /// <summary>Moves everybody who's quit along. Their own locks and everybody else's are asked first, and only then is anything held.</summary>
    void MindQuiet()
    {
        var now = DateTime.UtcNow;
        List<(long id, Person person)> quitters = [];
        List<(long id, Vector2 at)>? eyes = null;
        lock (_minding)
        {
            if (now - _minded < MindsQuiet) return;
            _minded = now;
            foreach (var (id, person) in _people)
                if (person.At != null && now - person.Heard > GoneAfter) quitters.Add((id, person));
        }
        foreach (var (id, person) in quitters)
        {
            if (person.At is not { } last) continue;
            // The job has them, or they're at home with a game that's got nothing to say.
            bool onJob = Inside(id) != null;
            if (onJob || last.How is AtHome or Indoors && HomeLot(id) != null)
            {
                if (onJob || last.How == AtHome) person.Excused = now;
                person.Quit = null;
                continue;
            }
            eyes ??= Eyes();
            bool wanted = Pursuit?.IsWanted(id) == true || Paint?.Heat(id) >= 3, crew = LeaderOf(id) != null;
            // They're in the cell as soon as they're caught, but whoever's looking sees the police car take them.
            bool taken = (IsLockedUp(id) || IsInCell(id)) && Jail.FarFrom(last.At) > 0 && !IsWaiting(id) || HidingIn(id) != null;
            var car = SeenRiding(id); // asked after that, so nobody's missed who's only just been caught
            int seat = SeatOf(id);
            var ride = seat > 0 && LeaderOf(id) is { } driver ? VanOf(driver) : null;
            bool robbed = last.How == AtHome && Road.LotAround(last.At) is var on && _people.Keys.Any(k => Inside(k)?.Lot == on);
            bool Seen(Vector2 at, float within) => eyes.Exists(e => e.id != id && Vector2.Distance(e.at, at) < within);
            lock (_parking)
            lock (person)
            {
                if (DateTime.UtcNow - person.Heard < GoneAfter || person.At is not { } at) continue; // they're back
                var quit = person.Quit;
                if (quit == null)
                {
                    person.Quit = quit = new Quitting();
                    at = at with { Flags = 0, Phone = false, UnitUp = false, Time = at.Time + (now - person.Heard).TotalSeconds };
                }
                float dt = Math.Min(1, (float)(now - quit.Ran).TotalSeconds);
                quit.Ran = now;
                if (car is { } police)
                {
                    var (along, left) = Road.From(police.at.X, police.at.Y);
                    at = at with { How = Riding, X = along, Y = 0, Z = left, Yaw = police.yaw, Drone = false, Time = at.Time + dt };
                    taken = false;
                }
                else if (at.How == Riding)
                    at = ride is { } van ? at with { X = van.x, Y = 0, Z = van.z, Yaw = van.yaw, Time = at.Time + dt }
                        : taken ? at : Beside(at with { How = OnFoot, Time = at.Time + dt }, at.At, at.Yaw); // the crew's gone on without them
                if (!quit.Hidden && !taken && car == null && !wanted && !robbed && now - person.Heard > TimeSpan.FromSeconds(Departure.Stands) && !IsLockedUp(id)) at = Leave(id, person, quit, at, crew, dt, now);
                bool inside = at.How == AtHome || Jail.FarFrom(at.At) <= 0;
                if (taken || robbed || at.How == Indoors || !Seen(at.How == Driving ? at.VanAt : at.At, inside ? SeesInside : SeesVan)) quit.Hidden = true;
                if (!Seen(at.VanAt, SeesVan)) quit.VanHidden = true;
                person.At = at;
            }
        }
    }

    static Spot Beside(Spot spot, Vector2 van, float yaw)
    {
        var door = Departure.Door(van, yaw);
        var (along, left) = Road.From(door.X, door.Y);
        return spot with { X = along, Y = 0, Z = left, Yaw = yaw };
    }

    /// <summary>A bit farther along. Called with the parking lock and theirs held.</summary>
    Spot Leave(long id, Person person, Quitting quit, Spot at, bool crew, float dt, DateTime now)
    {
        if (now - quit.GetsIn < GettingIn) return at with { Time = at.Time + dt };
        if (quit.Way == null)
        {
            // It takes a few milliseconds, and nobody else is kept waiting for it. If they or their van have moved by then, it's worked out again.
            if (quit.Plan is not { } plan || plan.crew != crew || (plan.from.How, plan.from.At, plan.from.Y, plan.from.VanAt, plan.from.VanYaw) != (at.How, at.At, at.Y, at.VanAt, at.VanYaw))
            {
                quit.Plan = (at, crew, Task.Run(() => WayOff(id, at, crew)));
                return at;
            }
            if (!plan.route.IsCompletedSuccessfully) return at;
            (quit.Way, quit.ToVan) = plan.route.Result;
            if (quit.Way == null) return at; // they stay there till nobody's looking
            (quit.Plan, quit.So, quit.Moved) = (null, 0, now);
            at = at with { Drone = false, Radio = at.How == Driving || quit.ToVan ? at.Radio : 0 };
        }
        var (to, yaw) = quit.Way.At(quit.So + dt);
        if (at.How == Driving && now - quit.Moved < StuckFor && IsInTheWay(id, to, yaw)) return at;
        (quit.So, quit.Moved) = (quit.So + dt, now);
        var (along, left) = Road.From(to.X, to.Y);
        at = at.How == Driving ? at with { VanX = along, VanZ = left, VanYaw = yaw, Time = at.Time + dt } : at with { X = along, Y = 0, Z = left, Yaw = yaw, Pitch = 0, Time = at.Time + dt };
        if (quit.So < quit.Way.Takes) return at;
        if (quit.ToVan)
        {
            (quit.ToVan, quit.Way, quit.GetsIn) = (false, null, now);
            return at with { How = Driving };
        }
        (quit.Hidden, quit.VanHidden) = (true, quit.VanHidden || at.How == Driving); // as far as the road goes
        return at;
    }

    /// <summary>How they'd go from here, and whether that's only as far as their van. Null if they can't. Called with nothing held.</summary>
    (Departure? way, bool toVan) WayOff(long id, Spot at, bool crew)
    {
        if (at.How == Driving) return (crew ? null : Departure.Drive(at.VanAt, at.VanYaw), false); // a crew's van stays with the crew
        if (at.How != OnFoot || at.Y >= 0.5f || !IsByRoad(at.At)) return (null, false);
        if (!crew && Vector2.Distance(at.At, at.VanAt) < Departure.WalksToVan && Departure.Drive(at.VanAt, at.VanYaw) != null
            && Departure.ToVan(at.At, at.VanAt, at.VanYaw, spot => IsVanAt(id, spot)) is { } over) return (over, true);
        return (Departure.Walk(at.At), false);
    }

    /// <summary>On the road, the sidewalk, or somebody's front yard, with nothing to walk through on the way out.</summary>
    static bool IsByRoad(Vector2 at)
    {
        if (Math.Abs(Road.From(at.X, at.Y).left) <= Road.Edge + 0.5f) return true;
        int lot = Road.LotAround(at);
        return lot >= 0 && IsOnLot(lot, at) && Road.InLot(lot, at.X, at.Y).Y < 0;
    }

    /// <summary>Whether somebody else's van is standing there, so there's no room to get in.</summary>
    bool IsVanAt(long id, Vector2 at) => _people.Any(p => p.Key != id && p.Value is { At: { } there } && p.Value.Quit is not { VanHidden: true } && Parking.IsAt(there.VanAt, there.VanYaw, at, 0.25f));

    bool IsInTheWay(long id, Vector2 at, float yaw)
    {
        var front = at + new Vector2(MathF.Sin(yaw * MathF.PI / 180), MathF.Cos(yaw * MathF.PI / 180)) * Ahead;
        foreach (var (other, person) in _people)
        {
            if (other == id || person.At is not { } there || person.Quit is { Hidden: true, VanHidden: true }) continue;
            if (there.How == OnFoot && person.Quit is not { Hidden: true } && Vector2.Distance(there.At, front) < TooClose) return true;
            if (Vector2.Distance(there.VanAt, front) < TooClose) return true;
        }
        return false;
    }
}
