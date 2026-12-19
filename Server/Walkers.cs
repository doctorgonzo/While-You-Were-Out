using System.Collections.Concurrent;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Who's out on the street, and where they've left their vans. Each game says where its player is several times
/// a second, and is told about everyone near them. It's never told who they are.
/// </summary>
public sealed class Walkers(Accounts accounts)
{
    public const string OnFoot = "foot", Driving = "van", Indoors = "in"; // robbing a house: only the van can be seen
    static readonly TimeSpan GoneAfter = TimeSpan.FromSeconds(5);
    const float FarthestSeen = 130, Plot = 22; // meters, and how much of the road one lot takes up

    /// <summary>X is measured from the west end of the street, which stays put when the street grows. Time is the sender's own clock.</summary>
    public sealed record Spot(string? How, double Time, float X, float Y, float Z, float Yaw, float Pitch, int Flags, float VanX, float VanZ, float VanYaw)
    {
        public bool IsSensible => How is OnFoot or Driving or Indoors && double.IsFinite(Time) && Math.Abs(X) < 1e6f && Math.Abs(Y) < 100 && Math.Abs(Z) < 100 &&
            float.IsFinite(Yaw) && float.IsFinite(Pitch) && Math.Abs(VanX) < 1e6f && Math.Abs(VanZ) < 100 && float.IsFinite(VanYaw);
    }

    sealed class Person
    {
        public readonly int Key = Random.Shared.Next(1, int.MaxValue); // tells two people apart without saying who they are
        public required string Name;
        public Spot? At;
        public DateTime Heard, NextLine;
        public bool Out;
        public int Worn; // what they've got on their belt
        public DateTime NextLook;
    }

    readonly ConcurrentDictionary<long, Person> _people = new();

    // Filled in by Robberies, which knows.
    public Func<long, bool> IsBusy = _ => false;
    public Func<long, string> BeltOf = _ => "";

    public int CountOut => _people.Values.Count(p => p.Out);

    public void Map(WebApplication app) => app.MapPost("/street/here", Here);

    IResult Here(HttpRequest request, Spot given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (!given.IsSensible) return Results.BadRequest("That's nowhere.");
        Terminal.NoRequestLine(request.HttpContext); // there are many of these every second

        var now = DateTime.UtcNow;
        var me = _people.GetOrAdd(who.Id, _ => new Person { Name = Terminal.Name(who) });
        if (now > me.NextLook)
        {
            // Asked here, and not of their game, so nobody can hide what they're carrying.
            me.NextLook = now.AddSeconds(1);
            var belt = new Dictionary<string, int>();
            Toolbelt.Read(BeltOf(who.Id), belt);
            me.Worn = Toolbelt.Worn(belt);
        }
        lock (me)
        {
            // Someone robbing a house left their van where it was. Their game hasn't got anything newer to say.
            var spot = given.How == Indoors && me.At is { } last ? last with { How = Indoors, Time = given.Time } : given;
            bool isNew = !me.Out || me.At?.How != spot.How;
            (me.At, me.Heard, me.Out) = (spot, now, true);
            string place = $"by lot {NearestLot(spot)}";
            if (isNew)
                Terminal.Say("WALK", $"{me.Name} {(spot.How == OnFoot ? "is out on foot" : spot.How == Driving ? "is at the wheel" : "has left the van outside")} {place}");
            else if (now > me.NextLine && spot.How != Indoors)
                Terminal.Say("WALK", FormattableString.Invariant($"{me.Name} {spot.How,-4} x {(spot.How == Driving ? spot.VanX : spot.X),6:0.0}  z {(spot.How == Driving ? spot.VanZ : spot.Z),6:0.0}  {place}"), Shade.Chatter);
            if (isNew || now > me.NextLine) me.NextLine = now.AddSeconds(5);
        }

        float x = me.At!.How == OnFoot ? me.At.X : me.At.VanX;
        var others = new List<object>();
        foreach (var (id, person) in _people)
        {
            if (id == who.Id || person.At is not { } at) continue;
            bool quiet = now - person.Heard > GoneAfter;
            if (quiet && !IsBusy(id)) continue;
            if (Math.Min(Math.Abs((at.How == OnFoot ? at.X : at.VanX) - x), Math.Abs(at.VanX - x)) > FarthestSeen) continue;
            others.Add(new
            {
                key = person.Key, how = quiet ? Indoors : at.How, time = at.Time, x = at.X, y = at.Y, z = at.Z, yaw = at.Yaw, pitch = at.Pitch, flags = at.Flags & ~Toolbelt.WornMask | person.Worn,
                vanX = at.VanX, vanZ = at.VanZ, vanYaw = at.VanYaw,
            });
        }
        return Results.Ok(new { others });
    }

    /// <summary>They've gone into their own house. The van stays outside.</summary>
    public void WentIn(long account)
    {
        if (_people.TryGetValue(account, out var person))
            lock (person)
                if (person.At is { } at) person.At = at with { How = Indoors };
    }

    /// <summary>At the storage lot, or inside a unit there.</summary>
    public bool IsAtStorage(long account) => _people.TryGetValue(account, out var p) && p.At is { } at && at.How != Driving && StorageLot.Contains(at.X);

    public bool IsVanAtStorage(long account) => _people.TryGetValue(account, out var p) && p.At is { } at && StorageLot.Contains(at.VanX);

    /// <summary>Forgets people whose games have stopped saying anything.</summary>
    public void Tidy()
    {
        foreach (var (id, person) in _people)
        {
            if (DateTime.UtcNow - person.Heard < GoneAfter) continue;
            if (person.Out) Terminal.Say("WALK", $"{person.Name} isn't on the street any more");
            person.Out = false;
            if (!IsBusy(id)) _people.TryRemove(id, out _);
        }
    }

    static int NearestLot(Spot at)
    {
        var (x, z) = at.How == OnFoot ? (at.X, at.Z) : (at.VanX, at.VanZ);
        return Math.Max(0, (int)(x / Plot)) * 2 + (z > 0 ? 0 : 1);
    }
}
