namespace WhileYouWereOut.Server;

/// <summary>
/// The looking-for-crew board at the storage lot. Somebody alone posts themselves, and a crew's leader posts the crew. A card stays
/// up until they crew up, the crew's full, they take it down, or they stop playing. A restart clears the board.
/// </summary>
public sealed partial class Crews
{
    readonly Dictionary<long, int> _posted = []; // whose card it is, and the number games know it by
    int _lastCard;

    void MapBoard(WebApplication app)
    {
        app.MapGet("/crew/board", Board);
        app.MapPost("/crew/board", Post);
        app.MapPost("/crew/ask", AskFromBoard);
    }

    /// <summary>Filled in at the start: what somebody's wearing around the neighborhood.</summary>
    public Func<long, string> LooksOf = _ => "";
    public Records? Records;

    const int EnoughAlone = 3;

    /// <summary>They've done a few jobs alone, and aren't in a crew or on the board, so it's time they heard about it. The game says it once.</summary>
    public bool IsLoner(long account)
    {
        lock (_gate)
            if (_crewOf.ContainsKey(account) || _posted.ContainsKey(account)) return false;
        return Records?.Solo(account) >= EnoughAlone;
    }

    /// <summary>Whose card that is on the board, if it's still up.</summary>
    public long? WhoseCard(int card)
    {
        lock (_gate) return _posted.FirstOrDefault(p => p.Value == card).Key is not 0 and var whose ? whose : null;
    }

    IResult Board(HttpRequest request)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        List<(long account, int card, string? crew, int color, int members, bool asked)> up;
        bool inCrew, leading, posted;
        lock (_gate)
        {
            Tidy();
            var mine = _crewOf.TryGetValue(who.Id, out long id) ? _crews[id] : null;
            (inCrew, leading, posted) = (mine != null, mine?.Leader == who.Id, _posted.ContainsKey(who.Id));
            up = _posted.Where(p => doors.IsOn(p.Key) && (p.Key == who.Id || mine?.Leader != p.Key)).OrderByDescending(p => p.Value).Take(60).Select(p =>
            {
                var crew = _crewOf.TryGetValue(p.Key, out long theirs) ? _crews[theirs] : null;
                return (p.Key, p.Value, crew?.Name, crew?.Color ?? 0, crew?.Members.Count ?? 1, _invites.TryGetValue(p.Key, out var asked) && asked.From == who.Id);
            }).ToList();
        }
        // The rest comes from elsewhere, so it's not asked for with the gate held.
        var cards = up.Select(c =>
        {
            var (jobs, _, busted) = Records?.Of(c.account) ?? default;
            return new { c.card, mine = c.account == who.Id, name = accounts.NameOf(c.account) ?? "Somebody", outfit = LooksOf(c.account), jobs, busted, c.crew, c.color, c.members, most = Most, c.asked };
        }).ToList();
        return Results.Ok(new { cards, posted, inCrew, leading });
    }

    public sealed record PostIn(bool Up);

    IResult Post(HttpRequest request, PostIn given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        lock (_gate)
        {
            Tidy();
            if (!given.Up)
            {
                _posted.Remove(who.Id);
                return Results.NoContent();
            }
            if (_crewOf.TryGetValue(who.Id, out long id))
            {
                if (_crews[id].Leader != who.Id) return Results.BadRequest("Only the leader can post the crew.");
                if (_crews[id].Members.Count >= Most) return Results.BadRequest("Your crew's full.");
            }
            _lastOn[who.Id] = DateTime.UtcNow;
            if (!_posted.TryAdd(who.Id, _lastCard + 1)) return Results.NoContent();
            _lastCard++;
        }
        Terminal.Say("CREW", $"{Terminal.Name(who)} put a card on the crew board");
        return Results.NoContent();
    }

    public sealed record CardIn(int Card);

    /// <summary>Picking a card. Somebody alone gets an invite. A crew's leader gets asked whether this one can join.</summary>
    IResult AskFromBoard(HttpRequest request, CardIn given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (Busy(who.Id) is { } busy) return Results.BadRequest(busy);
        long them;
        lock (_gate)
        {
            Tidy();
            them = _posted.FirstOrDefault(p => p.Value == given.Card).Key; // nobody's 0
            if (them == 0 || !doors.IsOn(them)) return Results.BadRequest("That card's gone.");
            if (them == who.Id) return Results.BadRequest("That's your own card.");
            bool joining = _crewOf.ContainsKey(them);
            if (joining && _crewOf.ContainsKey(who.Id)) return Results.BadRequest("Leave your crew first.");
            if (Ask(who.Id, them, "board", joining) is { } why) return Results.BadRequest(why);
        }
        Terminal.Say("CREW", $"{Terminal.Name(who)} answered {accounts.Logged(them)}'s card on the crew board");
        return Results.NoContent();
    }
}
