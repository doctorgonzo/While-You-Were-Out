using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text.Json;

namespace WhileYouWereOut.Server;

/// <summary>
/// Premium for people who bought the game on itch.io. The game asks for a link that works once, for ten minutes, and
/// opens it in the browser. That sends the browser to itch, which asks the player to let this server see whether they
/// own the game, and sends them back here with a code. The code is swapped for an itch token, itch says who they are
/// and whether they own it, and if they do, the account that asked has premium for good. The token isn't kept.
///
/// One itch account unlocks one account here. Unlocking a second moves it, so somebody who signs in another way
/// later isn't stuck, and a purchase can't be shared around.
///
/// Set up with itch:clientId (from the OAuth app on itch, which must have {address}/premium/itch as its
/// redirect URI) and itch:game (the number of the itch page that sells premium; ours is its own $1.99 page, so the game stays free).
/// itch:page is where to send people who haven't bought it.
/// </summary>
public sealed class Premium(Accounts accounts, Database database, IConfiguration settings, HttpClient http)
{
    const string Cookie = "wywo_premium";
    static readonly TimeSpan TimeAllowed = TimeSpan.FromMinutes(10);

    const int MostEach = 3, MostInAll = 10_000;

    sealed record Attempt(long Account, string? Browser, string Verifier, DateTime Ends);
    readonly ConcurrentDictionary<string, Attempt> _attempts = new();

    string? ClientId => Filled(settings["itch:clientId"]);
    string? Game => long.TryParse(settings["itch:game"], out long n) && n > 0 ? n.ToString() : null;
    string Api => (Filled(settings["itch:api"]) ?? "https://api.itch.io").TrimEnd('/');
    string Site => (Filled(settings["itch:site"]) ?? "https://itch.io").TrimEnd('/');
    string? Page => Filled(settings["itch:page"]) is { } p && p.StartsWith("https://") ? p : null;
    string Return => $"{settings["address"]}/premium/itch";
    static string? Filled(string? value) => string.IsNullOrWhiteSpace(value) || value.StartsWith("PASTE") ? null : value.Trim();

    /// <summary>Whether this server can check itch at all.</summary>
    public bool CanBuy => ClientId != null && Game != null;

    public void Map(WebApplication app)
    {
        app.MapPost("/premium/itch", Ask);
        app.MapGet("/premium/itch/start", Start);
        app.MapGet("/premium/itch", Finish);
    }

    /// <summary>The game asks for a link to open. It's only good for the account that asked.</summary>
    IResult Ask(HttpRequest request)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (!CanBuy) return Results.BadRequest("This server can't check itch.io.");
        if (accounts.HasPremium(who.Id)) return Results.BadRequest("You've already got premium.");
        foreach (var old in _attempts.Where(a => a.Value.Ends < DateTime.UtcNow)) _attempts.TryRemove(old.Key, out _);
        if (_attempts.Count > MostInAll) return Results.BadRequest("Too busy. Try again in a few minutes.");

        // A few links each. The oldest of theirs goes, so nobody can fill it up for everybody else.
        foreach (var old in _attempts.Where(a => a.Value.Account == who.Id).OrderByDescending(a => a.Value.Ends).Skip(MostEach - 1).ToList()) _attempts.TryRemove(old.Key, out _);
        string key = Accounts.NewSecret();
        _attempts[key] = new Attempt(who.Id, null, Accounts.NewSecret(), DateTime.UtcNow + TimeAllowed);
        return Results.Ok(new { url = $"{settings["address"]}/premium/itch/start?key={key}" });
    }

    /// <summary>The browser arrives with the link. Whichever browser opens it first is the one that has to come back.</summary>
    IResult Start(HttpContext context, string key = "")
    {
        if (!_attempts.TryGetValue(key, out var attempt) || attempt.Ends < DateTime.UtcNow || attempt.Browser != null || !CanBuy)
            return SignIn.Page("That link isn't right", "Go back to the game and try again.", 400);
        string browser = Accounts.NewSecret();
        if (!_attempts.TryUpdate(key, attempt with { Browser = browser }, attempt))
            return SignIn.Page("That link isn't right", "Go back to the game and try again.", 400);
        context.Response.Cookies.Append(Cookie, browser, new CookieOptions
        {
            HttpOnly = true, SameSite = SameSiteMode.Lax, Secure = settings["address"]!.StartsWith("https://"), Path = "/premium", MaxAge = TimeAllowed,
        });
        return Results.Redirect($"{Site}/user/oauth" + QueryString.Create(new Dictionary<string, string?>
        {
            ["response_type"] = "code", ["client_id"] = ClientId, ["redirect_uri"] = Return, ["scope"] = "profile:me game:view:ownership",
            ["state"] = key, ["code_challenge"] = Accounts.Fingerprint(attempt.Verifier), ["code_challenge_method"] = "S256",
        }));
    }

    async Task<IResult> Finish(HttpContext context, string? code, string? state, string? error)
    {
        // Only the browser that started it can finish it, or use it up.
        if (state == null || !_attempts.TryGetValue(state, out var attempt) || attempt.Browser == null || attempt.Browser != context.Request.Cookies[Cookie] ||
            !_attempts.TryRemove(new KeyValuePair<string, Attempt>(state, attempt)) || attempt.Ends < DateTime.UtcNow)
            return SignIn.Page("That took too long", "Go back to the game and try again.", 400);
        context.Response.Cookies.Delete(Cookie, new CookieOptions { Path = "/premium" });
        if (error != null || code == null) return SignIn.Page("Nothing changed", "You can close this page.");

        string itchUser, itchName;
        bool owns;
        try
        {
            (itchUser, itchName, owns) = await Check(code, attempt.Verifier);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or InvalidOperationException or KeyNotFoundException or FormatException or TaskCanceledException)
        {
            Terminal.Say("AUTH", $"itch didn't answer for account #{attempt.Account}: {e.Message}", Shade.Loud);
            return SignIn.Page("That didn't work", "itch.io didn't answer. Try again in a minute.", 502);
        }

        if (!owns)
        {
            Terminal.Say("AUTH", $"account #{attempt.Account} tried to unlock premium, but itch account #{itchUser} hasn't bought it");
            // Signed in to itch as somebody else is the usual reason, so say who itch says they are.
            return SignIn.Page("Not bought yet", $"You're signed in to itch.io as <b>{System.Net.WebUtility.HtmlEncode(itchName)}</b>, and that account doesn't own " +
                "While You Were Out: Premium. If you bought it on another account, sign out of itch.io and try again." +
                (Page is { } page ? $"<a href=\"{System.Net.WebUtility.HtmlEncode(page)}\">Get it on itch.io</a>" : ""));
        }

        long? movedFrom = Bought(attempt.Account, itchUser);
        Terminal.Say("AUTH", $"account #{attempt.Account} bought premium on itch{(movedFrom is { } from ? $", moved from account #{from}" : "")}", Shade.Loud);
        return SignIn.Page("Premium's yours", "Go back to the game. Everything's unlocked.");
    }

    /// <summary>Swaps the code for a token, then asks itch who it is and whether they own the game.</summary>
    async Task<(string user, string name, bool owns)> Check(string code, string verifier)
    {
        using var reply = await http.PostAsync($"{Api}/oauth/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code", ["code"] = code, ["code_verifier"] = verifier, ["redirect_uri"] = Return, ["client_id"] = ClientId!,
        }));
        using var answer = JsonDocument.Parse(await reply.Content.ReadAsStringAsync());
        if (!reply.IsSuccessStatusCode) throw new HttpRequestException($"token {(int)reply.StatusCode}");
        string token = answer.RootElement.GetProperty("access_token").GetString() ?? throw new FormatException("no token");

        using var profile = await Get(token, "/profile");
        var who = profile.RootElement.GetProperty("user");
        string user = who.GetProperty("id").GetInt64().ToString();
        string name = who.TryGetProperty("username", out var n) && n.GetString() is { Length: > 0 } u ? u : "someone else";
        using var ownership = await Get(token, $"/games/{Game}/ownership");
        bool owns = ownership.RootElement.GetProperty("owns").GetBoolean();
        return (user, name, owns);
    }

    async Task<JsonDocument> Get(string token, string path)
    {
        using var ask = new HttpRequestMessage(HttpMethod.Get, Api + path);
        ask.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var reply = await http.SendAsync(ask);
        var body = JsonDocument.Parse(await reply.Content.ReadAsStringAsync());
        if (!reply.IsSuccessStatusCode)
        {
            body.Dispose();
            throw new HttpRequestException($"{path.Split('/')[1]} {(int)reply.StatusCode}");
        }
        return body;
    }

    /// <summary>Marks the account as bought, taking it off any other account the same itch account unlocked. Says which, if one.</summary>
    long? Bought(long account, string itchUser)
    {
        // One at a time, and all of it in the one go, or two at once could both end up with it, or neither.
        lock (database.Changing)
        {
            long? other = database.Run("SELECT id FROM accounts WHERE itch = $itch AND id != $id", c => c.ExecuteScalar() is long o ? o : (long?)null, ("$itch", itchUser), ("$id", account));
            database.Run("UPDATE accounts SET itch = CASE WHEN id = $id THEN $itch ELSE '' END WHERE id = $id OR itch = $itch", c => c.ExecuteNonQuery(), ("$itch", itchUser), ("$id", account));
            return other;
        }
    }
}
