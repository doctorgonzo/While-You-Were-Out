using System.Collections.Concurrent;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Pulling the blinds, turning on the sprinklers, and turning the alarm panel to home or away. Only someone who's home can
/// touch any of it. The blinds and the panel stay how they're left.
/// </summary>
public sealed class Fronts(Accounts accounts, Houses houses, Walkers walkers, Scenes scenes)
{
    sealed class State
    {
        public DateTime SprinklersAt; // when they last came on
    }

    public sealed record Change(string? What, bool On, string? Id = null, int Value = 0); // Id is which window or appliance, and Value is how an appliance was left

    readonly ConcurrentDictionary<int, State> _fronts = new();

    public void Map(WebApplication app)
    {
        app.MapPost("/front", Set);
        app.MapGet("/street/{lot:int}/marks", Marks);
        // Every lot that's ever had a scene goes out, so a game hears when its tape comes down as well as when it goes up. (Issue 34)
        walkers.Fronts = () =>
        {
            var shut = scenes.ShutNow();
            return _fronts.Where(f => SprinklersLeft(f.Key) > 0).Select(f => f.Key).Union(houses.Changed.Keys).Union(scenes.Known()).Union(shut).Select(lot =>
            {
                var scene = scenes.Of(lot);
                return (lot, houses.Changed.GetValueOrDefault(lot), SprinklersLeft(lot), scene.Taped, shut.Contains(lot), scene.Marks);
            });
        };
    }

    /// <summary>The doors and windows somebody's left broken or open here, for anybody out on the street.</summary>
    IResult Marks(HttpRequest request, int lot)
    {
        if (accounts.WhoIs(request) is null) return Results.Unauthorized();
        if (!scenes.Known().Contains(lot) || houses.SeenFromStreet(lot) is not { } seen) return Results.Ok(new { marks = 0, left = "" });
        var (marks, left) = scenes.MarksOn(lot, seen);
        return Results.Ok(new { marks, left = Leftovers.Write(left) });
    }

    IResult Set(HttpRequest request, Change given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        var row = houses.Find(who);
        int lot = row.Lot;
        if (given.What == "door" && !houses.IsBeingRobbed(lot))
        {
            if (!houses.WasJustIn(who.Id, lot)) return Results.BadRequest("You have to be home for that.");
            // This one's said on the way out.
            houses.LeaveDoor(who.Id, lot, given.On);
            Terminal.Say("HOUSE", $"lot {lot}  {Terminal.Name(who)} {(given.On ? "left the front door open" : "shut the front door")}");
            return Results.Ok(new { sprinklers = 0, rest = 0 });
        }
        if (!houses.IsIn(who.Id, lot)) return Results.BadRequest("You have to be home for that.");
        var front = _fronts.GetOrAdd(lot, _ => new State());
        lock (front)
        {
            switch (given.What)
            {
                case "blinds":
                    if (!houses.PullBlinds(who.Id, lot, given.Id ?? "", given.On)) return Results.BadRequest("There's nothing hanging there.");
                    break;
                case "appliance":
                    if (!houses.LeaveOn(who.Id, lot, given.Id ?? "", given.Value)) return Results.BadRequest("There's nothing like that there.");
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
            Terminal.Say("HOUSE", $"lot {lot}  {Terminal.Name(who)} {(given.What == "sprinklers" ? "turned on the sprinklers" : given.What == "appliance" ? $"turned {((given.Value & Appliance.On) != 0 ? "on" : "off")} the {(given.Id ?? "").Split(',')[0]}" : given.What == "panel" ? $"set the alarm to {(given.On ? "home" : "away")}" : given.On ? "shut some blinds" : "opened some blinds")}");
            return Results.Ok(new { sprinklers = SprinklersLeft(lot), rest = Rest(front) });
        }
    }

    static float Rest(State front) => Math.Max(0, Front.SprinklersFor + Front.SprinklersRest - (float)(DateTime.UtcNow - front.SprinklersAt).TotalSeconds);

    float SprinklersLeft(int lot) => _fronts.TryGetValue(lot, out var front) ? Math.Max(0, Front.SprinklersFor - (float)(DateTime.UtcNow - front.SprinklersAt).TotalSeconds) : 0;
}
