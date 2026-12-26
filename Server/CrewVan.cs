using System.Numerics;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// The crew van, which is the leader's. Only the leader drives it, one rides up front, and two in the back. Everybody else's own van
/// goes home once nobody's looking, and waits there. It goes to whoever leads next, with what's in it, and a leader who drives off from a job ends it for everybody.
/// (docs/plan-crews.md, stage 6)
/// </summary>
public sealed partial class Crews
{
    const int Seats = 3; // besides the driver's: 1 is up front, and 2 and 3 are in the back
    const float DoorReach = 6, LeashMeters = 60;
    const int LeashSeconds = 20;
    static readonly TimeSpan CalledOffFor = TimeSpan.FromSeconds(5);
    readonly Dictionary<long, int> _seats = [];
    readonly Dictionary<long, DateTime> _ranOff = [], _calledOff = []; // by crew

    void MapVan(WebApplication app)
    {
        app.MapPost("/crew/ride", Ride);
        walkers.LeaderOf = LeaderOf;
        walkers.SeatOf = SeatOf;
        walkers.LeashOf = LeashOf;
    }

    sealed record RideIn(int Seat);

    /// <summary>Gets in at the door they're by: 1 for up front, or 2 for the back. If it's taken they get another. 0 gets out.</summary>
    IResult Ride(HttpRequest request, RideIn given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (given.Seat <= 0)
        {
            lock (_gate) _seats.Remove(who.Id);
            return Results.Ok(new { seat = 0 });
        }
        if (Of(who.Id) is not { } crew) return Results.BadRequest("You're not in a crew.");
        if (crew.Leader == who.Id) return Results.BadRequest("You're the one who drives.");
        if (money.IsOnJob(who.Id)) return Results.BadRequest("Not in the middle of a job.");
        if (walkers.VanOf(crew.Leader) is not { } van || walkers.FeetOf(who.Id) is not { } feet || Vector2.Distance(Road.At(van.x, van.z), feet) > DoorReach) return Results.BadRequest("The van's not here.");
        return TakeSeat(who.Id, given.Seat) is > 0 and var seat ? Results.Ok(new { seat }) : Results.BadRequest("There's no room.");
    }

    /// <summary>Puts them in this seat, or another one if it's taken. 0 if there's no room, or it's not theirs to ride in.</summary>
    public int TakeSeat(long account, int wanted)
    {
        if (Of(account) is not { } crew || crew.Leader == account) return 0;
        lock (_gate)
        {
            var taken = crew.Members.Where(m => m != account).Select(m => _seats.GetValueOrDefault(m)).ToHashSet();
            int[] order = wanted == 1 ? [1, 2, 3] : wanted == 3 ? [3, 2, 1] : [2, 3, 1];
            int seat = order.FirstOrDefault(s => !taken.Contains(s));
            if (seat is 0 or > Seats) return 0;
            return _seats[account] = seat;
        }
    }

    /// <summary>Which seat of the crew van they're in, or 0.</summary>
    int SeatOf(long account)
    {
        lock (_gate) return _seats.TryGetValue(account, out int seat) && _crewOf.TryGetValue(account, out long id) && _crews[id].Leader != account ? seat : 0;
    }

    /// <summary>They aren't in the van any more, whatever their game says.</summary>
    public void GetOut(long account)
    {
        lock (_gate) _seats.Remove(account);
    }

    /// <summary>
    /// They ride with somebody now, or they've given up the lead, so their own van waits at home. It stays where it is until nobody would see it go.
    /// </summary>
    void SendVanHome(long account, Func<bool> still)
    {
        int lot = database.Run("SELECT lot FROM houses WHERE account = $account", c => c.ExecuteScalar() is long at ? (int)at : -1, ("$account", account));
        if (lot < 0) return;
        var spot = new HouseLayout().Van; // where every house has it
        var map = Road.OutOfLot(lot, spot.X, spot.Z);
        var (along, left) = Road.From(map.X, map.Y);
        walkers.MoveVanUnseen(account, along, left, (Road.Lot(lot).yaw + 270) % 360, still);
    }

    /// <summary>Somebody else leads now, so the van's theirs, right where it is, with everything in it. Called with the gate held.</summary>
    void HandOver(long from, long to)
    {
        _seats.Remove(to);
        _seats.Remove(from);
        money.HandHaul(from, to);
        if (walkers.VanOf(from) == null) return;
        walkers.SwapVans(from, to);
        SendVanHome(from, () => LeaderOf(from) != from);
        Terminal.Say("CREW", $"{accounts.Logged(to)} has the crew van now");
    }

    /// <summary>They're driving the van away from a job their leader was arrested on. It's theirs now, and so's the lead.</summary>
    public void TakeWheel(long account)
    {
        lock (_gate)
        {
            if (Of(account) is not { } crew || crew.Leader == account) return;
            long was = crew.Leader;
            crew.Members.Remove(account);
            crew.Members.Insert(0, account);
            _posted.Remove(was);
            HandOver(was, account);
            Save(crew);
            Terminal.Say("CREW", $"{accounts.Logged(account)} took the wheel, and leads {Named(crew)} now");
        }
    }

    /// <summary>
    /// A leader whose game went quiet at the wheel. The van stops where it is and the next one leads, and they're still in the crew if
    /// they come back. Called with the gate held.
    /// </summary>
    void MindTheWheel()
    {
        foreach (var crew in _crews.Values)
        {
            long gone = crew.Leader;
            if (crew.Members.Count < 2 || !walkers.LeftTheWheel(gone) || money.IsOnJob(gone)) continue; // a job gives them longer to come back
            // To somebody who's there, if anybody is.
            int next = crew.Members.FindIndex(1, m => walkers.IsHeard(m));
            if (next < 0) continue;
            long now = crew.Members[next];
            crew.Members.RemoveAt(next);
            crew.Members.Remove(gone);
            crew.Members.Insert(0, now);
            crew.Members.Add(gone);
            _posted.Remove(gone);
            HandOver(gone, now);
            Save(crew);
            Terminal.Say("CREW", $"{accounts.Logged(gone)} dropped out at the wheel, so {accounts.Logged(now)} leads {Named(crew)}");
        }
    }

    /// <summary>
    /// How many seconds a leader who's driven off from the crew's job has to come back, 0 if they haven't, or -1 for a moment after
    /// it's been called off. Everybody in the crew is told the same.
    /// </summary>
    int LeashOf(long account)
    {
        if (Of(account) is not { } crew) return 0;
        long[] members;
        lock (_gate) members = [.. crew.Members];
        if (members.Length < 2) return 0;
        var now = DateTime.UtcNow;
        var lots = members.Where(m => !walkers.IsShopping(m)).Select(m => walkers.Inside(m)?.Lot).OfType<int>().Distinct().ToList();
        bool far = lots.Count > 0 && walkers.VanOf(members[0]) is { } van && lots.All(l => Vector2.Distance(Road.At(van.x, van.z), Road.Lot(l).at) > LeashMeters);
        lock (_gate)
        {
            if (_calledOff.TryGetValue(crew.Id, out var off))
            {
                if (now - off < CalledOffFor) return -1;
                _calledOff.Remove(crew.Id);
            }
            if (!far)
            {
                _ranOff.Remove(crew.Id);
                return 0;
            }
            if (!_ranOff.TryGetValue(crew.Id, out var since))
            {
                // It has to be driven off to start. Getting out once it's far away doesn't stop it, though.
                if (!walkers.IsAtTheWheel(members[0])) return 0;
                _ranOff[crew.Id] = since = now;
            }
            int left = LeashSeconds - (int)(now - since).TotalSeconds;
            if (left > 0) return left;
            _ranOff.Remove(crew.Id);
            _calledOff[crew.Id] = now;
        }
        Terminal.Say("CREW", $"{accounts.Logged(members[0])} drove off without the crew, so the job's off and nobody gets anything", Shade.Loud);
        Metrics?.Note("leash");
        walkers.CallOff(members);
        return -1;
    }
}
