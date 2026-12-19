using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace WhileYouWereOut.Server;

/// <summary>
/// Signing in with Discord or Google. The game opens /signin in the browser and listens on a port of its
/// own. When Discord or Google says who it is, the browser is sent back to that port with a code that
/// works once, and only for the game that started it. So a sign-in link sent to someone else is useless:
/// it would come back to their computer, not the sender's.
/// </summary>
public sealed partial class SignIn(Accounts accounts, IConfiguration settings, HttpClient http, ILogger<SignIn> log)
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
        app.MapGet("/me", (HttpRequest r) => accounts.WhoIs(r) is { } who ? Results.Ok(who) : Results.Unauthorized());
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
            account = accounts.FindOrCreate(provider, subject, name);
            Terminal.Say("AUTH", $"{Providers[provider].Name} vouches for {Terminal.Name(account)}", Shade.Loud);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or InvalidOperationException or KeyNotFoundException or FormatException or TaskCanceledException)
        {
            log.LogWarning("{Provider} sign-in failed: {Reason}", provider, e.Message);
            return Page("That didn't work", $"{Providers[provider].Name} didn't confirm who you are. Try again in a minute.", 502);
        }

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

    static bool Sensible(int port, string challenge, string state) =>
        port == 0 ? challenge == "" && state == "" : port is > 1023 and < 65536 && Code().IsMatch(challenge) && Code().IsMatch(state);

    [GeneratedRegex(@"\A[A-Za-z0-9_-]{43}\z")] private static partial Regex Code();

    static IResult Page(string title, string body, int status = 200) => Results.Content($$"""
        <!doctype html><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>{{title}} - While You Were Out</title>
        <style>body{background:#14161c;color:#e9e2d0;font:18px system-ui;display:grid;place-items:center;min-height:100vh;margin:0}
        main{text-align:center;max-width:24em;padding:1em}small{color:#f0a93a}a{display:block;margin:.6em 0;padding:.7em;background:#8c5c14;color:#fff;border-radius:4px;text-decoration:none}
        .off{background:#333;color:#999}</style><main><small>WHILE YOU WERE OUT</small><h1>{{title}}</h1>{{body}}</main>
        """, "text/html", statusCode: status);
}
