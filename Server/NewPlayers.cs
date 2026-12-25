using System.Collections.Concurrent;

namespace WhileYouWereOut.Server;

/// <summary>
/// How far new players get before they give up. A new player's game says so each time it gets one step further, and all that's kept is that
/// somebody did, and on which day. Who it was is never written down, not even in the window. (docs/privacy.md)
/// </summary>
public sealed class NewPlayers(Accounts accounts, Metrics metrics)
{
    /// <summary>Everything there is to get to, in order. Nobody does all of it: whoever skips the intro has no practice job, tape, or sale.</summary>
    public static readonly string[] Steps = ["start", "job", "skip", "proved", "tape", "sale", "robbed"];

    // So nobody's counted twice for the same thing. Only in memory, and gone when the server stops.
    readonly ConcurrentDictionary<(long who, string step), bool> _counted = new();

    public void Map(WebApplication app) => app.MapPost("/step", (HttpContext context, StepIn given) =>
    {
        if (accounts.WhoIs(context.Request) is not { } who) return Results.Unauthorized();
        Terminal.NoRequestLine(context); // it'd have their name on it
        if (given.Step == null || !Steps.Contains(given.Step)) return Results.BadRequest("There's no such step.");
        if (_counted.TryAdd((who.Id, given.Step), true)) metrics.Note("step", given.Step, onlyTheDay: true);
        return Results.NoContent();
    });

    public sealed record StepIn(string? Step);
}
