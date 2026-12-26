using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Crewmates in each other's houses. Being in the crew is all it takes, whether or not the owner's in. It isn't a job: nothing's taken,
/// and nothing goes on tape. A visitor's put out on the porch once they aren't crewmates any more, or somebody breaks in, and whoever's
/// been in there has to wait before they can rob it. (docs/plan-crews.md)
/// </summary>
public sealed partial class Robberies
{
    /// <summary>How long after they stop being crewmates until somebody who's been in there can rob it.</summary>
    public const int GuestsWait = 60 * 60;

    const float ByTheDoor = 6; // meters. Their feet are a moment behind
    static readonly TimeSpan GuestLasts = TimeSpan.FromSeconds(30), ToldFor = TimeSpan.FromSeconds(30);

    sealed class Guest
    {
        public required int Lot;
        public required long Owner;
        public DateTime Heard = DateTime.UtcNow;
    }

    /// <summary>What anybody in there has changed since the first visitor came in: doors, lamps, TVs, and radios. Locked to use.</summary>
    sealed class Room
    {
        public required HouseLayout House;
        public required HashSet<string> Doors;
        public readonly Dictionary<string, (int state, int n)> Things = [];
        public readonly Dictionary<long, Insider> People = [];
        public int CameIn;
    }

    /// <summary>Somebody in there, with the dog as their game has it. One of their games runs it for everybody, so it's in one place.</summary>
    sealed class Insider
    {
        public required int Id;
        public required bool Owner;
        public DateTime Since = DateTime.UtcNow, Heard, DogHeard;
        public string? Dog;
        public int Pets;
        public float X, Y, Z;
    }

    static readonly TimeSpan InsideLasts = TimeSpan.FromSeconds(3), SettledIn = TimeSpan.FromSeconds(1);

    readonly ConcurrentDictionary<long, Guest> _guests = new();
    readonly ConcurrentDictionary<int, Room> _rooms = new();
    readonly ConcurrentDictionary<long, (string why, DateTime at)> _shownOut = new();
    /// <summary>Whose house they stayed in through a break-in, so they can go back to visiting once it's over, from where they're standing.</summary>
    readonly ConcurrentDictionary<long, (int lot, DateTime at)> _stayed = new();
    static readonly TimeSpan StayedFor = TimeSpan.FromSeconds(30);
    int _changes;

    void MapGuests(WebApplication app)
    {
        _database.Run("CREATE TABLE IF NOT EXISTS guests (account INTEGER NOT NULL REFERENCES accounts (id) ON DELETE CASCADE, owner INTEGER NOT NULL REFERENCES accounts (id) ON DELETE CASCADE, parted INTEGER NOT NULL DEFAULT 0, PRIMARY KEY (account, owner))", c => c.ExecuteNonQuery());
        _walkers.GuestLot = (account, inside) => GuestLot(account, inside);
        _walkers.VisitFor = VisitFor;
        app.MapPost("/visit", GoVisiting);
        app.MapDelete("/visit", StopVisiting);
        app.MapPost("/visit/thing", ChangeThing);
    }

    public sealed record VisitText(int Lot);

    IResult GoVisiting(HttpRequest request, VisitText given)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (IsFollowed(who.Id)) return Results.BadRequest("Not with a cop behind you.");
        lock (_starting)
        {
            if (_houses.OnLot(given.Lot) is not { Shop: null } row || row.Account == who.Id || !AreCrewmates(who.Id, row.Account)) return Results.BadRequest("Only their crew can go in.");
            if (_jobs.Values.Any(j => j.Robber == who.Id && !j.Ended)) return Results.BadRequest("You're already in somewhere.");
            if (row.Live == null) return Results.BadRequest("There's nothing there yet.");
            if (IsBeingRobbed(row.Lot) || StillGoingOn(row.Lot) != null) return Results.BadRequest("Not right now. Somebody broke in.");
            // The one they're living in, which can be newer than the one that's been proved.
            var house = HouseFile.Read(row.House ?? row.Live);
            if (!house.TryGetFrontDoor(out var door, out _))
            {
                house = HouseFile.Read(row.Live);
                if (!house.TryGetFrontDoor(out door, out _)) return Results.BadRequest("There's no way in.");
            }
            bool stayed = _stayed.TryRemove(who.Id, out var stay) && stay.lot == row.Lot && DateTime.UtcNow - stay.at < StayedFor;
            if (!stayed && (_walkers.FeetOnStreet(who.Id) is not { } feet || Vector2.Distance(Road.OutOfLot(row.Lot, door.Center.X, door.Center.Z), feet) > ByTheDoor)) return Results.BadRequest("You have to be at the door.");
            _home.TryRemove(who.Id, out _); // nobody's in two places at once
            _shownOut.TryRemove(who.Id, out _);
            _guests[who.Id] = new Guest { Lot = row.Lot, Owner = row.Account };
            // It counts from now on, however they stop being crewmates.
            _database.Run("INSERT OR REPLACE INTO guests (account, owner, parted) VALUES ($account, $owner, 0)", c => c.ExecuteNonQuery(), ("$account", who.Id), ("$owner", row.Account));
            _walkers.WentIn(who.Id);
            // Where things are hidden is the owner's business, and so is what's in the safe.
            house.Loot.RemoveAll(l => l.Inside != null);
            var room = _rooms.GetOrAdd(row.Lot, _ => new Room { House = house, Doors = DoorsOf(house) });
            // An owner who's in already has the dog doing something, so it's theirs from the start.
            lock (room)
                if (room.People.Count == 0 && IsHome(row.Account)) room.People[row.Account] = new Insider { Id = ++room.CameIn, Owner = true, Since = DateTime.MinValue };
            Terminal.Say("HOUSE", $"lot {row.Lot}  {Terminal.Name(who)} came round to see a crewmate");
            string text = string.Join("\n", HouseFile.Write(house).Split('\n').Where(l => !l.StartsWith("stored ")));
            return Results.Ok(new { house = text, damage = Leftovers.Write(DamageTo(row.Lot)), things = ThingsIn(room) });
        }
    }

    /// <summary>Every door but the front one, by where it is. That one's the owner's to leave open.</summary>
    static HashSet<string> DoorsOf(HouseLayout house)
    {
        var job = new BreakIn(house, living: true);
        return [.. Enumerable.Range(0, job.Doors.Count).Where(i => job.Doors[i].Kind is not (EdgeKind.FrontDoor or EdgeKind.SlamDoor)).Select(i => Leftovers.KeyOf(EntityKind.Door, job.States[job.Id(EntityKind.Door, i)]))];
    }

    IResult StopVisiting(HttpRequest request)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        _shownOut.TryRemove(who.Id, out _);
        EndVisit(who.Id);
        return Results.NoContent();
    }

    void EndVisit(long account)
    {
        if (!_guests.TryRemove(account, out var guest)) return;
        if (_rooms.TryGetValue(guest.Lot, out var room)) lock (room) room.People.Remove(account);
        if (!HasGuests(guest.Lot)) _rooms.TryRemove(guest.Lot, out _);
    }

    bool HasGuests(int lot) => _guests.Any(g => g.Value.Lot == lot && DateTime.UtcNow - g.Value.Heard < GuestLasts);

    /// <summary>The lot of the crewmate's house they're in, or null. Asking is what puts them out, if they can't stay.</summary>
    int? GuestLot(long account, bool inside = false)
    {
        if (!_guests.TryGetValue(account, out var guest)) return null;
        if (inside) guest.Heard = DateTime.UtcNow;
        string? why = !AreCrewmates(account, guest.Owner) ? "You're not in a crew with them any more." : null;
        if (why == null && DateTime.UtcNow - guest.Heard < GuestLasts) return guest.Lot;
        if (why != null) _shownOut[account] = (why, DateTime.UtcNow);
        EndVisit(account);
        return null;
    }

    static object[] ThingsIn(Room room)
    {
        lock (room) return [.. room.Things.Select(t => new { key = t.Key, t.Value.state, t.Value.n })];
    }

    /// <summary>For /street/here: what's changed in the house they're visiting, or in their own while they have visitors, and why they were put out.</summary>
    object? VisitFor(long account, string? dog, string? near)
    {
        int? visiting = GuestLot(account);
        // Somebody broke in, and they're still in there: their game goes in on it from where they are. (docs/plan-seamless.md, step 1)
        if (visiting is { } robbed && Going(robbed) is { AtOnce: false }) return new { on = true, robbed = true, things = Array.Empty<object>(), others = Array.Empty<object>() };
        if (visiting == null && _shownOut.TryGetValue(account, out var told))
        {
            if (DateTime.UtcNow - told.at < ToldFor) return new { on = false, why = told.why };
            _shownOut.TryRemove(account, out _);
        }
        if ((visiting ?? (IsHome(account) && _lots.TryGetValue(account, out int own) ? own : null)) is not { } lot || !_rooms.TryGetValue(lot, out var room)) return null;
        if (HasGuests(lot))
        {
            var (lead, theirs, others) = ShareDog(room, account, visiting == null, dog, near);
            return new { on = true, things = ThingsIn(room), lead, dog = theirs, others };
        }
        _rooms.TryRemove(lot, out _);
        return null;
    }

    /// <summary>
    /// The dog's run by the owner's game if they're in, or by whoever's been in there longest. Somebody who's just come in hears what it's doing
    /// for a moment before it's theirs to run, so it carries on from where it was.
    /// </summary>
    static (bool lead, string? dog, object[] others) ShareDog(Room room, long account, bool owner, string? dog, string? near)
    {
        var now = DateTime.UtcNow;
        lock (room)
        {
            foreach (long gone in room.People.Where(p => p.Key != account && p.Value.Heard != default && now - p.Value.Heard > InsideLasts).Select(p => p.Key).ToList()) room.People.Remove(gone);
            var words = near is { Length: <= 60 } ? near.Split(' ') : [];
            var at = new float[3];
            if (words.Length == 4 && int.TryParse(words[0], NumberStyles.None, CultureInfo.InvariantCulture, out int pets)
                && Enumerable.Range(0, 3).All(i => float.TryParse(words[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out at[i]) && Math.Abs(at[i]) < 200))
            {
                if (!room.People.TryGetValue(account, out var me)) room.People[account] = me = new Insider { Id = ++room.CameIn, Owner = owner };
                (me.Heard, me.Pets, me.X, me.Y, me.Z) = (now, pets, at[0], at[1], at[2]);
                if (BreakIn.TryReadDog(dog, out _, out _, out _)) (me.Dog, me.DogHeard) = (dog, now);
            }
            long lead = room.People.Where(p => p.Value.Dog != null && now - p.Value.DogHeard < InsideLasts)
                .OrderByDescending(p => now - p.Value.Since > SettledIn).ThenByDescending(p => p.Value.Owner).ThenBy(p => p.Value.Id).Select(p => p.Key).FirstOrDefault();
            return (lead == account, lead == 0 || lead == account ? null : room.People[lead].Dog,
                [.. room.People.Where(p => p.Key != account && p.Value.Heard != default).Select(p => new { id = p.Value.Id, pets = p.Value.Pets, x = p.Value.X, y = p.Value.Y, z = p.Value.Z })]);
        }
    }

    public sealed record ThingText(string? Key, int State);

    /// <summary>Somebody in there opened a door, or turned something on or off. What a visitor leaves on stays on, the same as if the owner had.</summary>
    IResult ChangeThing(HttpRequest request, ThingText given)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        int? visiting = GuestLot(who.Id);
        if ((visiting ?? (IsHome(who.Id) && _lots.TryGetValue(who.Id, out int own) ? own : null)) is not { } lot || !_rooms.TryGetValue(lot, out var room)) return Results.BadRequest("You're not in there.");
        string key = given.Key ?? "";
        lock (room)
        {
            bool door = room.Doors.Contains(key);
            if (door ? given.State is not (DoorState.Shut or DoorState.Open) : !Appliance.Leave(room.House, key, given.State)) return Results.BadRequest("There's nothing like that there.");
            if (!door && visiting != null && _guests.TryGetValue(who.Id, out var guest)) _houses.LeaveOn(guest.Owner, lot, key, given.State);
            int n = Interlocked.Increment(ref _changes);
            room.Things[key] = (given.State, n);
            return Results.Ok(new { n });
        }
    }

    /// <summary>Told by Crews: these two aren't crewmates any more. If one's been in the other's house, their wait starts now.</summary>
    public void Parted(long one, long other) =>
        _database.Run("UPDATE guests SET parted = $now WHERE parted = 0 AND (account = $one AND owner = $other OR account = $other AND owner = $one)", c => c.ExecuteNonQuery(), ("$now", Database.Now), ("$one", one), ("$other", other));

    /// <summary>Why somebody who's been in there as a crewmate can't rob it yet, or null. Going back for the tools they died with is always fine.</summary>
    string? TooSoon(long account, Houses.Row row)
    {
        if (row.Shop != null || HasTripBack(account, row.Lot)) return null;
        long parted = _database.Run("SELECT parted FROM guests WHERE account = $account AND owner = $owner", c => c.ExecuteScalar() is long at ? at : 0, ("$account", account), ("$owner", row.Account));
        long left = parted == 0 ? 0 : parted + GuestsWait - Database.Now;
        return left > 0 ? $"You were just in there as a friend. Give it {(left + 59) / 60} min." : null;
    }
}
