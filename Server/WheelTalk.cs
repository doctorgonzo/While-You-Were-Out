using System.Numerics;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// The wheel: eight lines and ten emotes for people without a mic (docs/plan-crews.md, stage 7). There's nothing to type, so nothing
/// to abuse, and it works with strangers. /street/here passes them on to whoever's near enough, and to a crew wherever they are.
/// </summary>
public sealed partial class Walkers
{
    static readonly HashSet<string> OnTheWheel =
    [
        "chat_cops", "chat_here", "chat_get_out", "chat_grab", "chat_wait", "chat_go", "chat_shh", "chat_nice",
        "emote_wave", "emote_thumbs_up", "emote_point", "emote_shrug", "emote_shh", "emote_countdown", "emote_cheer", "emote_slow_clap", "emote_air_walk", "emote_heel_tap",
    ];
    const float Earshot = 25; // meters
    static readonly TimeSpan SaidFor = TimeSpan.FromSeconds(3), BetweenLines = TimeSpan.FromSeconds(1);

    sealed record SayIn(string? What);
    int _lines = Random.Shared.Next(1, 1_000_000); // so a game that was here before a restart doesn't take a new one for an old one

    void MapWheel(WebApplication app) => app.MapPost("/street/say", Say);

    IResult Say(HttpRequest request, SayIn given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (given.What is not { } what || !OnTheWheel.Contains(what)) return Results.BadRequest("That isn't on the wheel.");
        var now = DateTime.UtcNow;
        if (!_people.TryGetValue(who.Id, out var me) || now - me.Heard > GoneAfter) return Results.BadRequest("You're not out there.");
        lock (me)
        {
            if (now - me.SaidAt < BetweenLines) return Results.BadRequest("Give it a second.");
            (me.Said, me.SaidAt, me.SaidIs) = (what, now, Interlocked.Increment(ref _lines));
        }
        return Results.NoContent();
    }

    /// <summary>What everybody else has just said or done that this one would notice, and where they are.</summary>
    List<object> SaidNear(long account, Spot at, Vector2 here, IReadOnlyList<long> mates)
    {
        var now = DateTime.UtcNow;
        var ears = InThere(account, at)?.at.At ?? here;
        var said = new List<object>();
        foreach (var (id, person) in _people)
        {
            if (id == account || now - person.SaidAt > SaidFor || person.At is not { } last) continue;
            var there = InThere(id, last)?.at ?? last;
            var (x, z) = there.How == Driving ? (there.VanX, there.VanZ) : (there.X, there.Z);
            bool mate = mates.Contains(id);
            if (!mate && Vector2.Distance(Road.At(x, z), ears) > Earshot) continue;
            said.Add(new { key = person.Key, n = person.SaidIs, what = person.Said, voice = person.Voice, mate, x = MathF.Round(x, 2), y = MathF.Round(there.Y, 2), z = MathF.Round(z, 2) });
        }
        return said;
    }
}
