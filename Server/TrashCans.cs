using System.Numerics;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// The trash cans somebody's kicked over, moved, or emptied onto somebody else. Nobody gains anything by it, so all that's checked is that
/// they were there. (Issue 59)
/// </summary>
public sealed partial class Walkers
{
    public sealed record CanIn(int Can, string? What, float X = 0, float Z = 0, float Way = 0, int Person = 0, int Key = 0);

    sealed class Bin
    {
        public readonly TrashCan Can = new();
        public long? Holder;
        public int By; // the key of whoever touched it last
        public string Did = "";
        public DateTime Touched;
    }

    /// <summary>Hears who's just emptied one on somebody, for any police who saw it.</summary>
    public Action<long> Trashed = _ => { };

    const float CanSeen = 100, DumpedAgain = 30; // meters, and the seconds before anybody can be dumped on again
    int _touches = (int)(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 1_700_000_000); // counted over all of them, so one that's been put back never looks like it did before
    readonly Dictionary<int, Bin> _bins = []; // and its own lock. Only where somebody's standing is asked for while it's held

    void MapCans(WebApplication app) => app.MapPost("/street/can", UseCan);

    /// <summary>Puts down any whose holder's gone off without it, and forgets the ones that have been left alone.</summary>
    void MindTheBins()
    {
        var now = DateTime.UtcNow;
        List<int>? gone = null;
        foreach (var (id, bin) in _bins)
        {
            if (bin.Holder is { } holder)
            {
                bin.Touched = now;
                if (FeetOnStreet(holder) is { } feet) bin.Can.At = feet;
                else (bin.Holder, bin.Did, bin.Can.N) = (null, TrashCan.Put, ++_touches);
            }
            else if ((now - bin.Touched).TotalSeconds > TrashCan.LeftAlone) (gone ??= []).Add(id);
        }
        foreach (int id in gone ?? []) _bins.Remove(id);
    }

    IResult UseCan(HttpRequest request, CanIn given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (FeetOnStreet(who.Id) is not { } feet) return Results.BadRequest("You're not out there.");
        var at = new Vector2(given.X, given.Z);
        // Written so that a number that isn't one fails too.
        if (!(Vector2.Distance(at, feet) <= TrashCan.Reach && Math.Abs(given.Way) <= 720)) return Results.BadRequest("It's too far away.");
        if (given.What == TrashCan.Dumped) return Dump(who.Id, given, feet);
        lock (_bins)
        {
            MindTheBins();
            bool isNew = !_bins.TryGetValue(given.Can, out var bin);
            if (isNew)
            {
                if (!TrashCan.IsAbout(given.Can, at)) return Results.BadRequest("There's no trash can there.");
                bin = new Bin { Can = { At = at } };
            }
            var can = bin!.Can;
            if (given.What == TrashCan.Put)
            {
                if (bin.Holder != who.Id) return Results.BadRequest("You haven't got it.");
                can.PutAt(at, given.Way);
                bin.Holder = null;
            }
            else
            {
                if (bin.Holder == who.Id && given.What == TrashCan.Taken) return Results.Ok(new { n = can.N });
                if (bin.Holder != null) return Results.BadRequest("Somebody else has it.");
                if (Vector2.Distance(can.At, feet) > TrashCan.Reach) return Results.BadRequest("It's too far away.");
                if (given.What == TrashCan.Kicked) can.Kick(given.Way);
                else if (given.What == TrashCan.Stood) can.Stand();
                else if (given.What != TrashCan.Taken) return Results.BadRequest("You can't do that to a trash can.");
                else if (_bins.Values.Any(b => b.Holder == who.Id)) return Results.BadRequest("You've got one already.");
                else
                {
                    can.Take();
                    bin.Holder = who.Id;
                }
            }
            _bins[given.Can] = bin;
            Touch(bin, who.Id, given.What);
            return Results.Ok(new { n = can.N });
        }
    }

    void Touch(Bin bin, long who, string what) => (bin.Can.N, bin.By, bin.Did, bin.Touched) = (++_touches, KeyOf(who), what, DateTime.UtcNow);

    /// <summary>Over the head of somebody out for a walk, or of another player. The can's still in their hands after.</summary>
    IResult Dump(long who, CanIn given, Vector2 feet)
    {
        Bin? Mine() => _bins.TryGetValue(given.Can, out var bin) && bin.Holder == who && bin.Can.Full ? bin : null;
        lock (_bins)
            if (Mine() == null) return Results.BadRequest("You haven't got one with anything in it.");

        // Not with the cans held: the traffic has a lock of its own.
        Vector2 on;
        string whom = "somebody";
        if (given.Key != 0)
        {
            if (WhoHasKey(given.Key) is not { } them || them == who || !_people.TryGetValue(them, out var person) || FeetOnStreet(them) is not { } theirs)
                return Results.BadRequest("They aren't there.");
            if (Vector2.Distance(theirs, feet) > TrashCan.Throws) return Results.BadRequest("They're too far away.");
            lock (person)
            {
                if ((DateTime.UtcNow - person.DumpedAt).TotalSeconds < DumpedAgain) return Results.BadRequest("They've had enough.");
                (person.Dumped, person.DumpedAt) = (person.Dumped + 1, DateTime.UtcNow);
            }
            (on, whom) = (theirs, person.Name);
        }
        else if (Traffic?.Dump(given.Person, feet) is { } there) on = there;
        else return Results.BadRequest("They aren't there.");

        lock (_bins)
        {
            if (Mine() is not { } bin) return Results.BadRequest("You haven't got one with anything in it.");
            bin.Can.DumpOn(on, given.Way);
            Touch(bin, who, TrashCan.Dumped);
            Terminal.Say("WALK", $"{LoggedName(who)} dumped a trash can on {whom}", Shade.Loud);
            Trashed(who);
            return Results.Ok(new { n = bin.Can.N });
        }
    }

    static bool IsDirty(Person person) => (DateTime.UtcNow - person.DumpedAt).TotalSeconds < TrashCan.StaysDirty;

    /// <summary>The ones near enough to see that anybody's touched, or null if there aren't any.</summary>
    object[]? CansNear(Vector2 here)
    {
        lock (_bins)
        {
            if (_bins.Count == 0) return null;
            MindTheBins();
            var near = _bins.Where(b => Vector2.Distance(b.Value.Can.At, here) < CanSeen).Select(b =>
            {
                var can = b.Value.Can;
                return (object)new
                {
                    can = b.Key, n = can.N, holder = b.Value.Holder is { } has ? KeyOf(has) : 0, by = b.Value.By, did = b.Value.Did, x = Cm(can.At.X), z = Cm(can.At.Y), way = Turn(can.Way),
                    down = can.Down, full = can.Full, kicks = can.Kicks, spillX = Cm(can.Spill.X), spillZ = Cm(can.Spill.Y), spillWay = Turn(can.SpillWay),
                };
            }).ToArray();
            return near.Length == 0 ? null : near;
        }
    }
}
