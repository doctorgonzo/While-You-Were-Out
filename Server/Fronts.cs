using System.Collections.Concurrent;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Pulling the blinds, turning on the sprinklers, and turning the alarm panel to home or away. Only someone who's home can
/// touch any of it. The blinds and the panel stay how they're left.
/// </summary>
public sealed class Fronts(Accounts accounts, Houses houses, Walkers walkers)
{
    sealed class State
    {
        public DateTime SprinklersAt; // when they last came on
    }

    public sealed record Change(string? What, bool On, string? Id = null); // Id is which window, for blinds

    readonly ConcurrentDictionary<int, State> _fronts = new();

    public void Map(WebApplication app)
    {
        app.MapPost("/front", Set);
        walkers.Fronts = () => _fronts.Where(f => SprinklersLeft(f.Key) > 0).Select(f => f.Key).Union(houses.Changed.Keys)
            .Select(lot => (lot, houses.Changed.GetValueOrDefault(lot), SprinklersLeft(lot)));
    }

    IResult Set(HttpRequest request, Change given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (!houses.IsHome(who.Id)) return Results.BadRequest("You have to be home for that.");
        var row = houses.Find(who);
        int lot = row.Lot;
        var front = _fronts.GetOrAdd(lot, _ => new State());
        lock (front)
        {
            switch (given.What)
            {
                case "blinds":
                    if (!houses.PullBlinds(who.Id, lot, given.Id ?? "", given.On)) return Results.BadRequest("There's nothing hanging there.");
                    break;
                case "panel":
                    houses.SetPanel(who.Id, given.On);
                    break;
                case "sprinklers":
                    float rest = Rest(front);
                    if (rest > 0) return Results.BadRequest($"The tank's still filling up. Give it {Math.Ceiling(rest)} seconds.");
                    front.SprinklersAt = DateTime.UtcNow;
                    break;
                default: return Results.BadRequest("The server doesn't know how to do that.");
            }
            Terminal.Say("HOUSE", $"lot {lot}  {Terminal.Name(who)} {(given.What == "sprinklers" ? "turned on the sprinklers" : given.What == "panel" ? $"set the alarm to {(given.On ? "home" : "away")}" : given.On ? "shut some blinds" : "opened some blinds")}");
            return Results.Ok(new { sprinklers = SprinklersLeft(lot), rest = Rest(front) });
        }
    }

    static float Rest(State front) => Math.Max(0, Front.SprinklersFor + Front.SprinklersRest - (float)(DateTime.UtcNow - front.SprinklersAt).TotalSeconds);

    float SprinklersLeft(int lot) => _fronts.TryGetValue(lot, out var front) ? Math.Max(0, Front.SprinklersFor - (float)(DateTime.UtcNow - front.SprinklersAt).TotalSeconds) : 0;
}
