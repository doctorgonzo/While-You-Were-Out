using System.Collections.Concurrent;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Whose blinds are shut and whose sprinklers are on. Only someone who's home can touch either, and the blinds
/// open again when they leave, so an empty house can always be looked into.
/// </summary>
public sealed class Fronts(Accounts accounts, Houses houses, Walkers walkers)
{
    sealed class State
    {
        public bool Blinds;
        public DateTime SprinklersAt; // when they last came on
    }

    public sealed record Change(string? What, bool On);

    readonly ConcurrentDictionary<int, State> _fronts = new();

    public void Map(WebApplication app)
    {
        app.MapPost("/front", Set);
        walkers.Fronts = () => _fronts.Where(f => BlindsShut(f.Key) || SprinklersLeft(f.Key) > 0).Select(f => (f.Key, BlindsShut(f.Key), SprinklersLeft(f.Key)));
    }

    IResult Set(HttpRequest request, Change given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (!houses.IsHome(who.Id)) return Results.BadRequest("You have to be home for that.");
        int lot = houses.Find(who).Lot;
        var front = _fronts.GetOrAdd(lot, _ => new State());
        lock (front)
        {
            switch (given.What)
            {
                case "blinds":
                    front.Blinds = given.On;
                    break;
                case "sprinklers":
                    float rest = Rest(front);
                    if (rest > 0) return Results.BadRequest($"The tank's still filling up. Give it {Math.Ceiling(rest)} seconds.");
                    front.SprinklersAt = DateTime.UtcNow;
                    break;
                default: return Results.BadRequest("The server doesn't know how to do that.");
            }
            Terminal.Say("HOUSE", $"lot {lot}  {Terminal.Name(who)} {(given.What == "sprinklers" ? "turned on the sprinklers" : given.On ? "shut the blinds" : "opened the blinds")}");
            return Results.Ok(new { front.Blinds, sprinklers = SprinklersLeft(lot), rest = Rest(front) });
        }
    }

    static float Rest(State front) => Math.Max(0, Front.SprinklersFor + Front.SprinklersRest - (float)(DateTime.UtcNow - front.SprinklersAt).TotalSeconds);

    float SprinklersLeft(int lot) => _fronts.TryGetValue(lot, out var front) ? Math.Max(0, Front.SprinklersFor - (float)(DateTime.UtcNow - front.SprinklersAt).TotalSeconds) : 0;

    public bool BlindsShut(int lot) => _fronts.TryGetValue(lot, out var front) && front.Blinds && houses.OnLot(lot) is { } row && houses.IsHome(row.Account);

    /// <summary>Called when somebody goes out.</summary>
    public void Leave(int lot)
    {
        if (_fronts.TryGetValue(lot, out var front)) front.Blinds = false;
    }
}
