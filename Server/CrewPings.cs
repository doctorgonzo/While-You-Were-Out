namespace WhileYouWereOut.Server;

/// <summary>A house somebody's pointed out to their crew. Each of them can have one up at a time, and it goes by itself after a minute. It's only a suggestion.</summary>
public sealed partial class Crews
{
    const int MostLots = 2048; // as many as the road has room for. A game that hasn't got one that far out leaves it off
    static readonly TimeSpan PingFor = TimeSpan.FromSeconds(60);
    readonly Dictionary<long, (long Crew, int Lot, DateTime Until)> _pings = [];

    void MapPings(WebApplication app) => app.MapPost("/crew/ping", PointOut);

    IResult PointOut(HttpRequest request, PingIn given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (given.Lot is < 0 or >= MostLots) return Results.BadRequest("There's no house there.");
        lock (_gate)
        {
            if (!_crewOf.TryGetValue(who.Id, out long crew)) return Results.BadRequest("You're not in a crew.");
            // Pointing at the same one again takes it down.
            if (_pings.TryGetValue(who.Id, out var up) && up.Lot == given.Lot && up.Crew == crew && up.Until > DateTime.UtcNow) _pings.Remove(who.Id);
            else _pings[who.Id] = (crew, given.Lot, DateTime.UtcNow + PingFor);
        }
        return Results.NoContent();
    }

    /// <summary>What's been pointed out in somebody's crew, their own included.</summary>
    public IReadOnlyList<(string name, int lot, bool mine)> PingsFor(long account)
    {
        lock (_gate)
        {
            if (_pings.Count == 0 || !_crewOf.TryGetValue(account, out long crew)) return [];
            foreach (long id in _pings.Where(p => p.Value.Until < DateTime.UtcNow || !_crewOf.TryGetValue(p.Key, out long now) || now != p.Value.Crew).Select(p => p.Key).ToList()) _pings.Remove(id);
            return [.. _pings.Where(p => p.Value.Crew == crew).OrderBy(p => p.Value.Until).Select(p => (accounts.NameOf(p.Key) ?? "Somebody", p.Value.Lot, p.Key == account))];
        }
    }

    sealed record PingIn(int Lot);
}
