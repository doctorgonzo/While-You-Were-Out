using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Signing in. A server with nothing set up takes the key each game keeps for it: the game makes one secret, on the
/// player's PC, and from it a different key for every server, so whoever runs one server can't use it on another. Only
/// a fingerprint of the key is kept here.
///
/// With Discord or Google set up, the game opens /signin in the browser and listens on a port of its
/// own. When Discord or Google says who it is, the browser is sent back to that port with a code that
/// works once, and only for the game that started it. So a sign-in link sent to someone else is useless:
/// it would come back to their computer, not the sender's.
/// </summary>
public sealed partial class SignIn(Accounts accounts, Money money, Operators operators, Town town, Doors doors, Premium premium, IConfiguration settings, HttpClient http, ILogger<SignIn> log)
{
    const string Cookie = "wywo_signin";
    static readonly TimeSpan TimeAllowed = TimeSpan.FromMinutes(10);

    sealed record Provider(string Name, string Authorize, string Token, string Scope);
    static readonly Dictionary<string, Provider> Providers = new()
    {
        ["discord"] = new("Discord", "https://discord.com/oauth2/authorize", "https://discord.com/api/oauth2/token", "identify"),
        ["google"] = new("Google", "https://accounts.google.com/o/oauth2/v2/auth", "https://oauth2.googleapis.com/token", "openid"),
    };

    sealed record Attempt(string Provider, string Browser, string Verifier, int Port, string Challenge, string GameState, DateTime Ends);
    sealed record Ticket(long Account, string Challenge, DateTime Ends);
    readonly ConcurrentDictionary<string, Attempt> _attempts = new();
    readonly ConcurrentDictionary<string, Ticket> _tickets = new();

    public void Map(WebApplication app)
    {
        app.MapGet("/signin", Choose);
        app.MapGet("/signin/{provider}/start", Start);
        app.MapGet("/signin/{provider}", Finish);
        app.MapPost("/session", Trade);
        app.MapPost("/session/key", WithKey);
        app.MapGet("/hello", Hello);
        app.MapGet("/me", Me);
        app.MapPost("/me/name", PickName);
        app.MapPost("/me/outfits", PickOutfits);
        app.MapDelete("/session", (HttpRequest r) =>
        {
            if (Accounts.Token(r) is { } t) accounts.SignOut(t);
            return Results.NoContent();
        });
    }

    string? Id(string provider) => Filled(settings[$"{provider}:clientId"]);
    string? Secret(string provider) => Filled(settings[$"{provider}:clientSecret"]);
    static string? Filled(string? value) => string.IsNullOrWhiteSpace(value) || value.StartsWith("PASTE") ? null : value.Trim();
    string Return(string provider) => $"{settings["address"]}/signin/{provider}";

    /// <summary>The page with the two buttons. Without a port, it's only a test that sign-in works.</summary>
    IResult Choose(int port = 0, string challenge = "", string state = "")
    {
        if (!Sensible(port, challenge, state)) return Page("That link isn't right", "Go back to the game and try again.", 400);
        var buttons = Providers.Select(p => Id(p.Key) != null && Secret(p.Key) != null
            ? $"<a href=\"/signin/{p.Key}/start?port={port}&challenge={challenge}&state={state}\">{p.Value.Name}</a>"
            : $"<a class=\"off\">{p.Value.Name} isn't set up yet</a>");
        return Page("Sign in", string.Concat(buttons));
    }

    IResult Start(string provider, HttpContext context, int port = 0, string challenge = "", string state = "")
    {
        if (!Providers.TryGetValue(provider, out var p) || !Sensible(port, challenge, state)) return Page("That link isn't right", "Go back to the game and try again.", 400);
        if (Id(provider) is not { } id || Secret(provider) == null) return Page($"{p.Name} isn't set up yet", "Try the other one.", 503);

        foreach (var old in _attempts.Where(a => a.Value.Ends < DateTime.UtcNow)) _attempts.TryRemove(old.Key, out _);
        foreach (var old in _tickets.Where(t => t.Value.Ends < DateTime.UtcNow)) _tickets.TryRemove(old.Key, out _);
        if (_attempts.Count > 10_000) return Page("Too busy", "Try again in a few minutes.", 503);

        string key = Accounts.NewSecret(), browser = Accounts.NewSecret(), verifier = Accounts.NewSecret();
        _attempts[key] = new Attempt(provider, browser, verifier, port, challenge, state, DateTime.UtcNow + TimeAllowed);
        Terminal.Say("AUTH", $"someone at {Terminal.From(context)} is signing in with {p.Name}");
        context.Response.Cookies.Append(Cookie, browser, new CookieOptions
        {
            HttpOnly = true, SameSite = SameSiteMode.Lax, Secure = settings["address"]!.StartsWith("https://"), Path = "/signin", MaxAge = TimeAllowed,
        });
        return Results.Redirect(p.Authorize + QueryString.Create(new Dictionary<string, string?>
        {
            ["response_type"] = "code", ["client_id"] = id, ["redirect_uri"] = Return(provider), ["scope"] = p.Scope,
            ["state"] = key, ["code_challenge"] = Accounts.Fingerprint(verifier), ["code_challenge_method"] = "S256",
        }));
    }

    async Task<IResult> Finish(string provider, HttpContext context, string? code, string? state, string? error)
    {
        context.Response.Cookies.Delete(Cookie, new CookieOptions { Path = "/signin" });
        if (state == null || !_attempts.TryRemove(state, out var attempt) || attempt.Ends < DateTime.UtcNow ||
            attempt.Provider != provider || attempt.Browser != context.Request.Cookies[Cookie])
            return Page("That took too long", "Go back to the game and try again.", 400);
        if (error != null || code == null) return Page("Not signed in", "Nothing was changed. You can close this page.");

        Account account;
        try
        {
            var (subject, name) = await Ask(provider, code, attempt.Verifier);
            account = accounts.FindOrCreate(provider, subject, name != null && BadWords.In(name) ? null : name); // then they get asked for another
            Terminal.Say("AUTH", $"{Providers[provider].Name} vouches for {Terminal.Name(account)}", Shade.Loud);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or InvalidOperationException or KeyNotFoundException or FormatException or TaskCanceledException)
        {
            log.LogWarning("{Provider} sign-in failed: {Reason}", provider, e.Message);
            return Page("That didn't work", $"{Providers[provider].Name} didn't confirm who you are. Try again in a minute.", 502);
        }

        if (accounts.IsBanned(account.Id)) return Page("You're banned", "Whoever runs this street has banned you from it.", 403);
        if (attempt.Port == 0) return Page("It works", $"Signed in as <b>{WebUtility.HtmlEncode(account.Name)}</b>. You can close this page.");
        string ticket = Accounts.NewSecret();
        _tickets[ticket] = new Ticket(account.Id, attempt.Challenge, DateTime.UtcNow.AddMinutes(1));
        return Results.Redirect($"http://127.0.0.1:{attempt.Port}/?code={ticket}&state={attempt.GameState}");
    }

    /// <summary>Asks Discord or Google who the code belongs to.</summary>
    async Task<(string subject, string? name)> Ask(string provider, string code, string verifier)
    {
        using var reply = await http.PostAsync(Providers[provider].Token, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code", ["code"] = code, ["redirect_uri"] = Return(provider), ["code_verifier"] = verifier,
            ["client_id"] = Id(provider)!, ["client_secret"] = Secret(provider)!,
        }));
        using var answer = JsonDocument.Parse(await reply.Content.ReadAsStringAsync());
        if (!reply.IsSuccessStatusCode)
            throw new HttpRequestException(answer.RootElement.TryGetProperty("error", out var why) ? $"{(int)reply.StatusCode} {why}" : reply.StatusCode.ToString());

        if (provider == "google")
        {
            // Came straight from Google over HTTPS, so it can be read without checking its signature.
            string body = answer.RootElement.GetProperty("id_token").GetString()!.Split('.')[1].Replace('-', '+').Replace('_', '/');
            using var claims = JsonDocument.Parse(Convert.FromBase64String(body.PadRight((body.Length + 3) / 4 * 4, '=')));
            var c = claims.RootElement;
            if (c.GetProperty("aud").GetString() != Id("google") || c.GetProperty("iss").GetString() is not ("https://accounts.google.com" or "accounts.google.com"))
                throw new InvalidOperationException("Token was meant for someone else");
            return (c.GetProperty("sub").GetString()!, null);
        }

        using var ask = new HttpRequestMessage(HttpMethod.Get, "https://discord.com/api/v10/users/@me");
        ask.Headers.Authorization = new AuthenticationHeaderValue("Bearer", answer.RootElement.GetProperty("access_token").GetString());
        using var user = await http.SendAsync(ask);
        user.EnsureSuccessStatusCode();
        using var person = JsonDocument.Parse(await user.Content.ReadAsStringAsync());
        string? shown = person.RootElement.TryGetProperty("global_name", out var g) ? g.GetString() : null;
        return (person.RootElement.GetProperty("id").GetString()!, shown ?? person.RootElement.GetProperty("username").GetString());
    }

    public sealed record TradeIn(string? Code, string? Verifier);

    /// <summary>The game hands in its code, proves it's the one that asked, and gets a sign-in token.</summary>
    IResult Trade(TradeIn given)
    {
        if (given.Code == null || given.Verifier == null || !_tickets.TryRemove(given.Code, out var ticket) ||
            ticket.Ends < DateTime.UtcNow || ticket.Challenge != Accounts.Fingerprint(given.Verifier)) return Results.Unauthorized();
        Terminal.Say("AUTH", $"account #{ticket.Account}'s game has its sign-in");
        return Results.Ok(new { token = accounts.SignIn(ticket.Account) });
    }

    /// <summary>What a game is told before anybody signs in: how to, and what whoever runs this place has set.</summary>
    IResult Hello()
    {
        var ways = Providers.Keys.Where(p => Id(p) != null && Secret(p) != null).ToList();
        if (town.Keys) ways.Add("key");
        return Results.Ok(new { game = "While You Were Out", town.Name, signin = ways, watched = town.Watch, town.StartingCash, town.Paycheck, policePercent = (int)MathF.Round(town.Police * 100) });
    }

    IResult Me(HttpRequest request, bool playing = false)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        var (home, job, van) = accounts.OutfitsOf(who.Id);
        return Results.Ok(new { who.Id, who.Name, @operator = who.Operator, watch = who.Operator && town.Watch, who.Unnamed, home, job, van, voice = accounts.VoiceOf(who.Id), premium = accounts.HasPremium(who.Id), buy = premium.CanBuy, locked = town.LockPremium && !accounts.HasPremium(who.Id), full = doors.IsFullFor(who, playing) });
    }

    public sealed record OutfitsIn(string? Home, string? Job, string? Van = null, string? Voice = null); // games from before 0.7.7 don't send a van, and nobody has to have picked a voice

    IResult PickOutfits(OutfitsIn given, HttpRequest request)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (given is not { Home: { } home, Job: { } job } || !Outfits.CanWear(home, job)) return Results.BadRequest("Nobody has those clothes.");
        if (given.Van != null && !Outfits.CanDrive(given.Van)) return Results.BadRequest("Nobody has that van.");
        if (given.Van == Outfits.PearlVan && !money.HasPearl(who.Id)) return Results.BadRequest("You haven't bought that paint.");
        if (town.LockPremium && !accounts.HasPremium(who.Id) && !Outfits.IsFree(home, job, given.Van)) return Results.BadRequest("That takes premium.");
        string? voice = string.IsNullOrEmpty(given.Voice) ? null : given.Voice;
        if (voice != null && !Outfits.Voices.Contains(voice)) return Results.BadRequest("Nobody has that voice.");
        accounts.Wear(who.Id, home, job, given.Van, voice);
        return Results.NoContent();
    }

    public sealed record NameIn(string? Name);

    IResult PickName(NameIn given, HttpRequest request)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (Town.Clean(given.Name, 24) is not { } name || BadWords.In(name)) return Results.BadRequest("That name won't work. Try another.");
        return accounts.SetName(who.Id, name) ? Results.NoContent() : Results.BadRequest("You've already got a name here.");
    }

    public sealed record KeyIn(string? Key, string? Name);
    const int MostNewAMinute = 30;
    readonly Lock _counting = new();
    DateTime _minute;
    int _made;

    /// <summary>
    /// Signs in with the game's key for this server. Somebody new has to say what to call them, so without a name
    /// they get a 404, and the game asks and tries again.
    /// </summary>
    IResult WithKey(KeyIn given, HttpContext context)
    {
        // The test bots (Bots/) sign in this way on any server, but only from the PC it runs on.
        if (!town.Keys && !Town.IsThisPc(context)) return Results.BadRequest("This server doesn't take that kind of sign-in.");
        if (given.Key == null || !Code().IsMatch(given.Key)) return Results.BadRequest("That key isn't right.");
        string subject = Accounts.Fingerprint(given.Key);
        string? name = null;
        if (!accounts.Exists("key", subject))
        {
            name = Town.Clean(given.Name, 24);
            if (name == null) return Results.NotFound();
            if (BadWords.In(name)) return Results.BadRequest("That name won't work. Try another.");
            lock (_counting)
            {
                if (DateTime.UtcNow - _minute > TimeSpan.FromMinutes(1)) (_minute, _made) = (DateTime.UtcNow, 0);
                if (++_made > MostNewAMinute) return Results.BadRequest("Too many people are moving in at once. Try again in a minute.");
            }
        }
        var account = accounts.FindOrCreate("key", subject, name);
        if (accounts.IsBanned(account.Id)) return Results.BadRequest("You're banned from this street.");
        if (operators.Count == 0 && Town.IsThisPc(context) && operators.Claim("key", subject))
            Terminal.Say("SYS", "operators   whoever just signed in on this PC runs this server now. Their admin options are on the pause screen", Shade.Loud);
        Terminal.Say("AUTH", $"{Terminal.Name(account)} signed in with their game's key{(name != null ? ", for the first time" : "")}", Shade.Loud);
        return Results.Ok(new { token = accounts.SignIn(account.Id) });
    }

    static bool Sensible(int port, string challenge, string state) =>
        port == 0 ? challenge == "" && state == "" : port is > 1023 and < 65536 && Code().IsMatch(challenge) && Code().IsMatch(state);

    [GeneratedRegex(@"\A[A-Za-z0-9_-]{43}\z")] private static partial Regex Code();

    internal static IResult Page(string title, string body, int status = 200) => Results.Content($$"""
        <!doctype html><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>{{title}} - While You Were Out</title>
        <style>body{background:#14161c;color:#e9e2d0;font:18px system-ui;display:grid;place-items:center;min-height:100vh;margin:0}
        main{text-align:center;max-width:24em;padding:1em}small{color:#f0a93a}a{display:block;margin:.6em 0;padding:.7em;background:#8c5c14;color:#fff;border-radius:4px;text-decoration:none}
        .off{background:#333;color:#999}</style><main><small>WHILE YOU WERE OUT</small><h1>{{title}}</h1>{{body}}</main>
        """, "text/html", statusCode: status);
}
