using System.Collections.Concurrent;
using System.Numerics;
using WhileYouWereOut.Rules;
using Line = WhileYouWereOut.Rules.Phones;

namespace WhileYouWereOut.Server;

/// <summary>
/// Phone calls (docs/plan-phones.md). One number rings one place, and whoever's there can answer it, burglars included. Nobody's told
/// who's calling, and there's nothing to type. /street/here tells everybody what's ringing near them and how their own call's going.
/// </summary>
public sealed class Phones(Accounts accounts, Houses houses, Walkers walkers, Money money, Robberies robberies, Crews crews)
{
    const float BoothReach = 3, BoothCord = 6, HeardFor = 45, SeenFor = 90; // meters
    const int MostSaid = 8;
    static readonly TimeSpan BetweenLines = TimeSpan.FromSeconds(1), OverFor = TimeSpan.FromSeconds(3);

    enum State { Ringing, Talking, Over }

    sealed class Call
    {
        public required int Id;
        public required long From;
        public required int Place, To;
        public DateTime Rang = DateTime.UtcNow, Ended;
        public State State = State.Ringing;
        public long? With; // whoever picked up, if they're a player
        public string? Npc; // or who else did: "resident", "clerk", or "911"
        public string? Dog; // the coat of the one that lives where it's ringing, if one does
        public DateTime? PicksUp; // when they will, if they're going to
        public string Why = ""; // how it ended
        public readonly List<(int n, string what, long by, string voice)> Said = [];
        public readonly Dictionary<long, DateTime> SaidAt = [];
        public readonly List<(DateTime at, string what)> Coming = []; // what somebody who isn't a player is about to say
        public int Replies;
        public (long who, DateTime at)? Dropped;

        public bool Has(long account) => From == account || With == account;
    }

    readonly Lock _gate = new();
    readonly Dictionary<int, Call> _calls = [];
    readonly Dictionary<(long from, int to), DateTime> _leaveAlone = [];
    int _next = Random.Shared.Next(1, 1_000_000);
    (DateTime at, List<Listing> book) _book;

    public sealed record Listing(int To, string Number, string Name);
    public sealed record CallIn(int To);
    public sealed record SayIn(string? What);

    public void Map(WebApplication app)
    {
        app.MapGet("/phone/book", Book);
        app.MapPost("/phone/call", Dial);
        app.MapPost("/phone/answer", Answer);
        app.MapPost("/phone/say", Say);
        app.MapPost("/phone/invite", Invite);
        app.MapPost("/phone/hangup", HangUp);
        walkers.PhoneFor = Near;
        money.IsWithTheMan = IsWithTheMan;
        robberies.IsClerkOnPhone = lot =>
        {
            lock (_gate) return _calls.Values.Any(c => c.To == lot && c is { State: State.Talking, Npc: "clerk" or "resident", Dropped: null });
        };
    }

    // The book

    IResult Book(HttpRequest request)
    {
        if (accounts.WhoIs(request) is null) return Results.Unauthorized();
        return Results.Ok(new { listings = Listings() });
    }

    /// <summary>
    /// Every place with a number, whether or not there's still a phone there. No names on the houses, and nothing says which are players'.
    /// </summary>
    List<Listing> Listings()
    {
        lock (_gate)
            if (DateTime.UtcNow - _book.at < TimeSpan.FromSeconds(20)) return _book.book;
        var book = new List<Listing>
        {
            new(Line.Police, Line.NumberOf(Line.Police), "Police"), new(Line.Bank, Line.NumberOf(Line.Bank), "The bank"), new(Line.Work, Line.NumberOf(Line.Work), "Day work"),
            new(Line.TheMan, Line.NumberOf(Line.TheMan), "The man"), new(Line.Booth, Line.NumberOf(Line.Booth), "Payphone, self storage"),
        };
        int lots = houses.PerSide() * 2;
        for (int lot = 0; lot < lots; lot++)
        {
            var row = houses.OnLot(lot);
            if (row is { House: null, Live: null }) continue; // nothing there yet but grass
            var shop = row != null ? row.Shop : Business.On(lot);
            string address = Line.AddressOf(lot, row is { Shop: null } ? row.Number : 0);
            book.Add(new(lot, Line.NumberOf(lot), shop != null ? $"{shop.Name}, {address}" : address));
        }
        lock (_gate) _book = (DateTime.UtcNow, book);
        return book;
    }

    /// <summary>Whether a call to there would ring. A phone that's been sold or carried off doesn't.</summary>
    bool Works(int to)
    {
        if (to == Line.Booth) return true;
        if (robberies.IsPhoneGone(to) || robberies.IsLineCut(to)) return false;
        var row = houses.OnLot(to);
        if (row != null ? row.Shop != null : Business.On(to) != null) return true; // it's behind the counter
        return row != null ? houses.HasPhone(row.Account) : StandIns.For(to).Loot.Any(l => Catalog.IsPhone(l.Id));
    }

    // Who's where

    /// <summary>The phone they could use: the one where they are, or null.</summary>
    int? PlaceOf(long account, float reach = BoothReach)
    {
        if (robberies.LotIn(account) is { } lot) return lot;
        if (walkers.FeetOnStreet(account) is { } feet && Vector2.Distance(feet, Road.At(Line.BoothAt.X, Line.BoothAt.Y)) <= reach) return Line.Booth;
        return walkers.IsAtStorage(account) ? Line.Storage : null;
    }

    Call? CallOf(long account) => _calls.Values.FirstOrDefault(c => c.State != State.Over && c.Has(account));
    static bool IsPayphone(int place) => place is Line.Booth or Line.Storage;

    // Calling

    IResult Dial(HttpRequest request, CallIn given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (PlaceOf(who.Id) is not { } place) return Results.BadRequest("You're not by a phone.");
        if (robberies.IsLineCut(place)) return Results.BadRequest("The line's dead. Somebody cut it outside.");
        if (!IsPayphone(place) && !Works(place)) return Results.BadRequest("You're not by a phone.");
        lock (_gate)
        {
            Tidy();
            if (CallOf(who.Id) != null) return Results.BadRequest("You're already on the phone.");
        }
        if (given.To == Line.Police) return Emergency(who, place);
        if (given.To is Line.TheMan or Line.Bank or Line.Work) // the game does the rest
        {
            if (IsPayphone(place) && !money.PayQuarter(who.Id)) return Broke();
            if (given.To == Line.TheMan) _withTheMan[who.Id] = (place, DateTime.UtcNow);
            return Results.Ok(new { id = 0, state = "talking" });
        }
        if (given.To == place) return Results.Ok(new { id = 0, state = "busy" });
        if (Listings().All(l => l.To != given.To)) return Results.BadRequest("There's no such number.");
        if (IsPayphone(place) && !money.HasQuarter(who.Id)) return Broke();
        if (!Works(given.To)) return Results.Ok(new { id = 0, state = "dead" });
        var picksUp = PicksUp(given.To);
        // They take as long as it takes to walk over, which anybody at the window can see them do.
        float? walk = picksUp switch
        {
            "clerk" => ShopAt(given.To)?.Shift?.Answers(BreakIn.ShiftTime(Town.Hour)),
            "resident" => AtHome.Of(StandIns.For(given.To))?.Answers(Town.Hour),
            _ => null,
        };
        string? dog = DogAt(given.To);
        lock (_gate)
        {
            var now = DateTime.UtcNow;
            if (_leaveAlone.TryGetValue((who.Id, given.To), out var until) && now < until) return Results.BadRequest("Nobody's answering. Give it a minute.");
            if (CallOf(who.Id) != null) return Results.BadRequest("You're already on the phone.");
            // Somebody's on it, at either end, or it's ringing for somebody else.
            if (_calls.Values.Any(c => c.State != State.Over && (c.To == given.To || c.Place == given.To))) return Results.Ok(new { id = 0, state = "busy" });
            var call = new Call { Id = _next++, From = who.Id, Place = place, To = given.To, Dog = dog };
            if (picksUp is { } npc) (call.Npc, call.PicksUp) = (npc, now.AddSeconds(walk ?? 4 + 5 * Random.Shared.NextDouble()));
            _calls[call.Id] = call;
            Terminal.Say("PHONE", $"{Terminal.Name(who)} is calling {(given.To == Line.Booth ? "the payphone" : "lot " + given.To)}");
            return Results.Ok(new { id = call.Id, state = "ringing" });
        }
    }

    // Whoever's called the man, from where, and when he last heard from them. The game never says they've hung up, so he does after a while.
    readonly ConcurrentDictionary<long, (int place, DateTime at)> _withTheMan = new();
    static readonly TimeSpan HeWaits = TimeSpan.FromMinutes(15);

    /// <summary>Whether somebody who wants to buy or sell has called him, and is still by a phone that works.</summary>
    bool IsWithTheMan(long account)
    {
        if (!_withTheMan.TryGetValue(account, out var call) || DateTime.UtcNow - call.at > HeWaits || PlaceOf(account, BoothCord) is not { } now) return false;
        if (IsPayphone(call.place) ? !IsPayphone(now) : now != call.place || robberies.IsLineCut(now) || robberies.IsPhoneGone(now)) return false;
        _withTheMan[account] = (call.place, DateTime.UtcNow);
        return true;
    }

    static IResult Broke() => Results.BadRequest("You haven't got a quarter.");

    /// <summary>Who'd answer there if no player does, or null. Nobody does in a player's house, or where there's a robbery on.</summary>
    string? PicksUp(int to)
    {
        if (to < 0 || robberies.IsJobOn(to)) return null;
        float hour = Town.Hour;
        if (ShopAt(to) is { } shop) return shop.IsOpenAt(hour) ? "clerk" : null;
        return houses.OnLot(to) == null && Residents.IsHome(to, Town.Day, hour) ? "resident" : null;
    }

    Business? ShopAt(int to) => to < 0 ? null : houses.OnLot(to) is { } row ? row.Shop : Business.On(to);

    /// <summary>What kind of dog lives there, or null.</summary>
    string? DogAt(int to)
    {
        if (to < 0) return null;
        var house = houses.OnLot(to) is { } row ? (row.Live ?? row.House) is { } text ? HouseFile.Read(text) : null : StandIns.For(to);
        return house?.DogHome != null ? (house.Dog ?? Dogs.Plain).Coat : null;
    }

    /// <summary>911, for your own house, from in it. They come faster than for the alarm. Wasting their time costs a lot.</summary>
    IResult Emergency(Account who, int place)
    {
        if (place < 0 || houses.OnLot(place) is not { Shop: null } home || home.Account != who.Id) return Results.BadRequest("You can only call 911 from your own home.");
        if (money.PoliceDeafFor(who.Id) is > 0 and var wait) return Results.BadRequest($"They're not taking your calls. Try again in {(wait + 59) / 60} min.");
        bool real = robberies.CallPolice(place);
        if (!real) money.FalseAlarm(who.Id);
        Terminal.Say("PHONE", $"{Terminal.Name(who)} called 911{(real ? "" : ", and there was nobody there")}", Shade.Loud);
        lock (_gate)
        {
            var now = DateTime.UtcNow;
            var call = new Call { Id = _next++, From = who.Id, Place = place, To = Line.Police, Npc = "911", State = State.Talking };
            call.Coming.Add((now.AddSeconds(1), "911_what"));
            call.Coming.Add((now.AddSeconds(5), "911_coming"));
            call.Coming.Add((now.AddSeconds(9), ""));
            _calls[call.Id] = call;
            return Results.Ok(new { id = call.Id, state = "talking" });
        }
    }

    IResult Answer(HttpRequest request, CallIn given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (PlaceOf(who.Id) is not { } place || place != given.To) return Results.BadRequest("You're not by that phone.");
        lock (_gate)
        {
            Tidy();
            if (CallOf(who.Id) != null) return Results.BadRequest("You're already on the phone.");
            if (_calls.Values.FirstOrDefault(c => c.State == State.Ringing && c.To == place) is not { } call) return Results.BadRequest("It's stopped ringing.");
            (call.Npc, call.With) = (null, who.Id);
            if (!Connect(call)) return Results.BadRequest("It's stopped ringing.");
            Terminal.Say("PHONE", $"{Terminal.Name(who)} picked up");
            return Results.Ok(new { id = call.Id, state = "talking" });
        }
    }

    /// <summary>The coin only goes down once somebody's there, like a real one. Otherwise they get it back.</summary>
    bool Connect(Call call)
    {
        if (IsPayphone(call.Place) && !money.PayQuarter(call.From))
        {
            End(call, "gone");
            return false;
        }
        call.State = State.Talking;
        return true;
    }

    IResult Say(HttpRequest request, SayIn given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (!Line.IsLine(given.What)) return Results.BadRequest("That isn't one of the lines.");
        string voice = walkers.VoiceOf(who.Id);
        lock (_gate)
        {
            Tidy();
            if (CallOf(who.Id) is not { State: State.Talking } call) return Results.BadRequest("There's nobody there.");
            var now = DateTime.UtcNow;
            if (call.SaidAt.TryGetValue(who.Id, out var last) && now - last < BetweenLines) return Results.BadRequest("Give it a second.");
            call.SaidAt[who.Id] = now;
            Hear(call, given.What!, who.Id, voice);
            Reply(call, now.AddSeconds(1.8));
        }
        return Results.NoContent();
    }

    void Hear(Call call, string what, long by, string voice = "")
    {
        call.Said.Add((_next++, what, by, voice));
        if (call.Said.Count > MostSaid) call.Said.RemoveAt(0);
    }

    /// <summary>What a resident or a clerk says back. They've had enough after a couple.</summary>
    void Reply(Call call, DateTime at)
    {
        if (call.Npc is not ("resident" or "clerk") || call.Coming.Count > 0) return;
        bool night = Town.Hour is < 6 or >= 23;
        string what = call.Npc == "clerk" ? "clerk_buy" : call.Replies switch { 0 => night ? "resident_night" : "resident_who", 1 => "resident_not_interested", _ => "resident_cops" };
        call.Coming.Add((at, what));
        if (call.Npc == "clerk" ? call.Replies > 0 : call.Replies > 1) call.Coming.Add((at.AddSeconds(2), ""));
        call.Replies++;
    }

    /// <summary>Asks whoever's on the other end to crew up, or to be let into the crew they've got.</summary>
    IResult Invite(HttpRequest request)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        long them;
        lock (_gate)
        {
            Tidy();
            if (CallOf(who.Id) is not { State: State.Talking, With: { } with, Dropped: null } call) return Results.BadRequest("There's nobody there.");
            them = call.From == who.Id ? with : call.From;
        }
        return crews.AskByPhone(who, them) is { } why ? Results.BadRequest(why) : Results.NoContent();
    }

    IResult HangUp(HttpRequest request)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        lock (_gate)
        {
            Tidy();
            if (CallOf(who.Id) is { } call) End(call, "hungup");
        }
        return Results.NoContent();
    }

    void End(Call call, string why)
    {
        // Nobody got to it, so they don't get to keep trying.
        if (call.State == State.Ringing) _leaveAlone[(call.From, call.To)] = DateTime.UtcNow.AddSeconds(Line.LeaveAlone);
        (call.State, call.Why, call.Ended) = (State.Over, why, DateTime.UtcNow);
    }

    /// <summary>Moves every call along to now. Called with the gate held.</summary>
    void Tidy()
    {
        var now = DateTime.UtcNow;
        foreach (var call in _calls.Values.ToList())
        {
            if (call.State == State.Over)
            {
                if (now - call.Ended > OverFor) _calls.Remove(call.Id);
                continue;
            }
            // Somebody's at the box outside with a pair of cutters. There's nothing left to hang up.
            if (robberies.IsLineCut(call.Place) || robberies.IsLineCut(call.To))
            {
                End(call, "dead");
                continue;
            }
            if (call.Dropped is { } dropped)
            {
                if ((now - dropped.at).TotalSeconds > Line.LeftHanging) End(call, "dead");
                continue;
            }
            // Dead, arrested, or gone out the door: the phone's left hanging.
            long? gone = PlaceOf(call.From, BoothCord) != call.Place ? call.From : call.With is { } with && PlaceOf(with, BoothCord) != call.To ? with : null;
            if (gone is { } left)
            {
                if (call.State == State.Ringing || call.With == null) End(call, "hungup");
                else
                {
                    call.Dropped = (left, now);
                    Hear(call, "dropped", left);
                }
                continue;
            }
            // Somebody's robbing the place it's ringing in, so whoever lives or works there has to really get to the phone, and stay on it.
            if (call.With == null && call.To >= 0 && robberies.IsJobOn(call.To))
            {
                bool? there = robberies.ResidentPhone(call.To, call.State == State.Ringing);
                if (call.State == State.Ringing) (call.Npc, call.PicksUp) = (there == true ? ShopAt(call.To) != null ? "clerk" : "resident" : null, there == true ? now : (DateTime?)null);
                else if (there == null && call.Npc is ("resident" or "clerk"))
                {
                    call.Dropped = (0, now); // they've got other things on their mind
                    Hear(call, "dropped", 0);
                    continue;
                }
            }
            if (call.State == State.Ringing)
            {
                if (call.PicksUp <= now)
                {
                    if (Connect(call)) Hear(call, call.Npc == "clerk" ? "clerk_open" : "resident_hello", 0);
                }
                else if ((now - call.Rang).TotalSeconds > Line.RingsFor) End(call, "noanswer");
                continue;
            }
            while (call.Coming.Count > 0 && call.Coming[0].at <= now)
            {
                string what = call.Coming[0].what;
                call.Coming.RemoveAt(0);
                if (what == "")
                {
                    End(call, "hungup");
                    break;
                }
                Hear(call, what, 0);
            }
        }
        foreach (var (key, until) in _leaveAlone.ToList())
            if (now > until) _leaveAlone.Remove(key);
    }

    /// <summary>For /street/here: what's ringing that they can hear, and the call they're on. Null most of the time.</summary>
    object? Near(long account, Vector2 ears)
    {
        lock (_gate)
        {
            if (_calls.Count == 0) return null;
            Tidy();
            var rings = _calls.Values.Where(c => c.State == State.Ringing && Vector2.Distance(ears, WhereIs(c.To)) < HeardFor).Select(c => c.To).ToArray();
            var mine = _calls.Values.Where(c => c.Has(account)).MaxBy(c => c.Id);
            // Where there's a clerk on it, or somebody at home who isn't a player, for anybody who can see in.
            var clerks = _calls.Values.Where(c => c is { State: State.Talking, Npc: "clerk" or "resident", Dropped: null } && Vector2.Distance(ears, WhereIs(c.To)) < SeenFor).Select(c => c.To).ToArray();
            if (rings.Length == 0 && mine == null && clerks.Length == 0) return null;
            return new
            {
                rings, clerks,
                // Anybody near enough to hear the phone hears the dog, but they're not told where in there it is. On a job, whoever's on it is told more.
                dogs = _calls.Values.Where(c => c.Dog != null && rings.Contains(c.To) && !robberies.IsJobOn(c.To)).Select(c => new { place = c.To, coat = c.Dog }).ToArray(),
                call = mine == null ? null : new
                {
                    mine.Id, state = mine.State.ToString().ToLowerInvariant(), why = mine.Why, person = mine.With != null, calling = mine.From == account, to = mine.From == account ? mine.To : Line.Storage - 1, // nobody's told who it's from
                    said = mine.Said.Select(s => new { s.n, s.what, s.voice, mine = s.by == account }).ToArray(),
                },
            };
        }
    }

    static Vector2 WhereIs(int place)
    {
        if (place == Line.Booth) return Road.At(Line.BoothAt.X, Line.BoothAt.Y);
        return Road.OutOfLot(place, HouseLayout.LotSize / 2f, HouseLayout.LotSize / 2f);
    }
}
