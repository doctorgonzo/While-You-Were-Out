using System.Reflection;
using Crews = WhileYouWereOut.Server.Crews;

namespace WhileYouWereOut.Server;

/// <summary>
/// The admin window: every account there's ever been, and premium, kicking, banning and renaming for any of them.
/// Admin.cmd opens /admin in a window of its own. It only answers this PC: nothing through the tunnel and nothing from
/// another machine. The page asks with a header of its own, which a website open in the same browser can't add without
/// asking first, so one can't press the buttons for you either.
/// </summary>
public sealed class Admin(Accounts accounts, Doors doors, Database database, Town town, Updates updates, Money money, Closing closing, Shout shout, Metrics metrics, Countries countries, Crews crews, Walkers walkers, Leaving leaving, Complaints complaints, BugReports bugs)
{
    const string Header = "X-WYWO-Admin";
    public const int Handout = 10_000;

    public void Map(WebApplication app)
    {
        app.MapGet("/admin", Page);
        app.MapGet("/admin/accounts", List);
        // The test bots (Bots/): only from this PC, and only for accounts that signed in with a key and are named "[bot] ...", never a real player's.
        bool IsBot(HttpContext context, out Account bot)
        {
            bot = accounts.WhoIs(context.Request)!;
            if (!Allowed(context) || bot == null) return false;
            long id = bot.Id;
            return accounts.Ledger().Any(p => p.Id == id && p.Provider == "key" && p.Name.StartsWith("[bot] "));
        }
        app.MapPost("/admin/bot/crew", (HttpContext context, BotCrewIn given) =>
        {
            if (!IsBot(context, out var bot)) return Results.NotFound();
            if (given.Leader is not { } leader || !accounts.Ledger().Any(p => p.Id == leader)) return Results.BadRequest("There's nobody like that here.");
            if (crews.Of(bot.Id) != null && !crews.Together(bot.Id, leader)) crews.LeaveForTesting(bot.Id);
            return crews.PairForTesting(leader, bot.Id) is { } why ? Results.BadRequest(why) : Results.NoContent();
        });
        app.MapPost("/admin/bot/leave", (HttpContext context) =>
        {
            if (!IsBot(context, out var bot)) return Results.NotFound();
            crews.LeaveForTesting(bot.Id);
            return Results.NoContent();
        });
        // Whatever they're told to wear, whether or not they'd have to pay for it.
        app.MapPost("/admin/bot/dress", (HttpContext context, SignIn.OutfitsIn given) =>
        {
            if (!IsBot(context, out var bot)) return Results.NotFound();
            if (given is not { Home: { } home, Job: { } job } || !Rules.Outfits.CanWear(home, job) || given.Van != null && !Rules.Outfits.CanDrive(given.Van)) return Results.BadRequest("Nobody has those clothes.");
            lock (database.Changing) accounts.Gift(bot.Id, true);
            accounts.Wear(bot.Id, home, job, given.Van);
            return Results.NoContent();
        });
        app.MapPost("/admin/bot/arm", (HttpContext context, BotArmIn given) =>
        {
            if (!IsBot(context, out var bot)) return Results.NotFound();
            money.SetBelt(bot.Id, given.Tools ?? []);
            return Results.Ok(new { belt = money.BeltOf(bot.Id) });
        });
        // Testing crews before they have a screen: the game on this PC pairs whoever's playing it with the nearest player.
        app.MapPost("/admin/crew/nearest", (HttpContext context) =>
        {
            if (!Allowed(context, asking: false) || accounts.WhoIs(context.Request) is not { } who) return Results.NotFound();
            if (walkers.NearestTo(who.Id) is not { } other) return Results.BadRequest("Nobody else is out on the street.");
            return crews.PairForTesting(who.Id, other) is { } why ? Results.BadRequest(why) : Results.Ok(new { with = accounts.NameOf(other) });
        });
        app.MapGet("/admin/metrics", (HttpContext context, int? days) => Allowed(context) ? Results.Ok(metrics.Summary(Math.Clamp(days ?? 7, 1, 365))) : Results.NotFound());
        app.MapGet("/admin/countries", (HttpContext context) => Allowed(context) ? Results.Ok(countries.Summary(months: 12, days: 31)) : Results.NotFound());
        // Everything the server's window says, for the admin window's log.
        app.MapGet("/admin/log", (HttpContext context, long? after) =>
        {
            if (!Allowed(context)) return Results.NotFound();
            Terminal.NoRequestLine(context); // or watching the log would fill it
            context.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new { run = Terminal.Run, full = Terminal.Full, lines = Terminal.Since(after ?? 0).Select(l => new { l.N, l.Time, l.Tag, l.Text, shade = (int)l.Shade }) });
        });
        app.MapPost("/admin/premium", Premium);
        app.MapPost("/admin/itch", TakeBackItch);
        app.MapPost("/admin/ban", Ban);
        app.MapPost("/admin/kick", Kick);
        app.MapPost("/admin/name", Rename);
        app.MapPost("/admin/money", GiveMoney);
        app.MapPost("/admin/close", Close);
        app.MapPost("/admin/close/cancel", CallOff);
        app.MapPost("/admin/say", Say);
        app.MapPost("/admin/delete", Delete);
        app.MapGet("/admin/reports", (HttpContext context) =>
        {
            if (!Allowed(context)) return Results.NotFound();
            Terminal.NoRequestLine(context);
            return Results.Ok(new { reports = complaints.Waiting() });
        });
        app.MapPost("/admin/reports/done", (HttpContext context, IdIn given) => !Allowed(context) ? Results.NotFound() : complaints.Finish(given.Id) ? Results.NoContent() : Results.BadRequest("There's no report like that."));
        // Bugs players have written in about that are still here. The ones that have gone home come from bugs-at-home.ps1, which answers the same way.
        app.MapGet("/admin/bugs", (HttpContext context) =>
        {
            if (!Allowed(context)) return Results.NotFound();
            Terminal.NoRequestLine(context);
            context.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new { names = bugs.Waiting() });
        });
        app.MapGet("/admin/bugs/{name}", (HttpContext context, string name, int? top) =>
        {
            if (!Allowed(context) || bugs.Read(name, top == 1) is not { } page) return Results.NotFound();
            Terminal.NoRequestLine(context);
            context.Response.Headers.CacheControl = "no-store";
            return Results.Bytes(page, "text/html; charset=utf-8");
        });
    }

    static bool Allowed(HttpContext context, bool asking = true) => Town.IsThisPc(context) && (!asking || context.Request.Headers[Header] == "1");

    IResult Page(HttpContext context)
    {
        if (!Allowed(context, asking: false)) return Results.NotFound();
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("WhileYouWereOut.Server.admin.html")!;
        using var reader = new StreamReader(stream);
        context.Response.Headers["Cache-Control"] = "no-store";
        context.Response.Headers["X-Frame-Options"] = "DENY";
        return Results.Content(reader.ReadToEnd(), "text/html; charset=utf-8");
    }

    IResult List(HttpContext context)
    {
        if (!Allowed(context)) return Results.NotFound();
        Terminal.NoRequestLine(context); // the window asks every few seconds
        var people = accounts.Ledger().Select(p => new
        {
            p.Id, p.Name, p.Provider, p.Joined, p.Banned, p.Gifted, p.Bought, p.Operator, p.HasHouse, p.Lot, on = doors.IsOn(p.Id),
        }).ToList();
        return Results.Ok(new
        {
            people, on = doors.CountIn, most = town.MostPlayers, name = town.Name, version = updates.NewestVersion, uptime = (long)Terminal.Uptime.TotalSeconds, locked = town.LockPremium,
            saying = shout.Up() is { } up ? new { up.text, up.left } : null,
        });
    }

    public sealed record CloseIn(int? Seconds, bool Restart);

    /// <summary>Stops the server after a countdown every player sees. Seconds left out means the usual wait.</summary>
    IResult Close(HttpContext context, CloseIn given)
    {
        if (!Allowed(context)) return Results.NotFound();
        if (given.Seconds is < 0 or > Closing.Longest) return Results.BadRequest();
        closing.Begin(given.Seconds, given.Restart);
        return Results.Ok(new { seconds = given.Seconds ?? closing.Delay });
    }

    IResult CallOff(HttpContext context) => !Allowed(context) ? Results.NotFound() : closing.Cancel() ? Results.NoContent() : Results.Conflict();

    public sealed record SayIn(string? Text, int? Seconds);

    /// <summary>Huge letters on everybody's screen. Empty takes them down.</summary>
    IResult Say(HttpContext context, SayIn given)
    {
        if (!Allowed(context)) return Results.NotFound();
        shout.Say(given.Text ?? "", given.Seconds ?? Shout.UsualSeconds);
        return Results.NoContent();
    }

    public sealed record IdIn(long Id);
    public sealed record SwitchIn(long Id, bool On);
    public sealed record NameIn(long Id, string? Name);

    IResult Premium(HttpContext context, SwitchIn given)
    {
        if (!Allowed(context)) return Results.NotFound();
        lock (database.Changing)
            if (!accounts.Gift(given.Id, given.On)) return Results.BadRequest("There's nobody like that here.");
        Terminal.Say("AUTH", $"account #{given.Id} {(given.On ? "was given premium" : "had premium taken back")} from the admin window", Shade.Loud);
        return Results.NoContent();
    }

    /// <summary>For a refund: the itch purchase stops counting for this account.</summary>
    IResult TakeBackItch(HttpContext context, IdIn given)
    {
        if (!Allowed(context)) return Results.NotFound();
        if (!accounts.ForgetItch(given.Id)) return Results.BadRequest("They didn't buy it on itch.");
        Terminal.Say("AUTH", $"account #{given.Id} had its itch purchase taken back from the admin window", Shade.Loud);
        return Results.NoContent();
    }

    IResult Ban(HttpContext context, SwitchIn given)
    {
        if (!Allowed(context)) return Results.NotFound();
        if (accounts.IsOperator(given.Id)) return Results.BadRequest("They run this server.");
        lock (database.Changing) accounts.Ban(given.Id, given.On);
        if (given.On) doors.GetUp(given.Id);
        Terminal.Say("AUTH", $"account #{given.Id} was {(given.On ? "banned" : "let back in")} from the admin window", Shade.Loud);
        return Results.NoContent();
    }

    /// <summary>For somebody who's asked to be deleted and can't do it from the game, because they're banned or can't sign in.</summary>
    IResult Delete(HttpContext context, IdIn given) =>
        !Allowed(context) ? Results.NotFound() : leaving.Erase(given.Id) is { } why ? Results.BadRequest(why) : Results.NoContent();

    /// <summary>Off the street and signed out, and their game closes. They can sign straight back in: banning is for keeping them out.</summary>
    IResult Kick(HttpContext context, IdIn given)
    {
        if (!Allowed(context)) return Results.NotFound();
        if (accounts.IsOperator(given.Id)) return Results.BadRequest("They run this server.");
        accounts.Kick(given.Id);
        doors.GetUp(given.Id);
        Terminal.Say("AUTH", $"account #{given.Id} was kicked from the admin window", Shade.Loud);
        return Results.NoContent();
    }

    public sealed record BotCrewIn(long? Leader);
    public sealed record BotArmIn(string[]? Tools);

    /// <summary>Ten thousand into their bank, each press. For trying things out.</summary>
    IResult GiveMoney(HttpContext context, IdIn given)
    {
        if (!Allowed(context)) return Results.NotFound();
        if (!accounts.Ledger().Any(p => p.Id == given.Id)) return Results.BadRequest("There's nobody like that here.");
        string now = money.GiveToBank(given.Id, Handout);
        Terminal.Say("CASH", $"account #{given.Id} was given ${Handout:n0} in the bank from the admin window. {now}", Shade.Loud);
        return Results.NoContent();
    }

    IResult Rename(HttpContext context, NameIn given)
    {
        if (!Allowed(context)) return Results.NotFound();
        if (Town.Clean(given.Name, 24) is not { } name) return Results.BadRequest("That name won't work.");
        if (!accounts.Rename(given.Id, name)) return Results.BadRequest("There's nobody like that here.");
        Terminal.Say("AUTH", $"account #{given.Id} was renamed from the admin window", Shade.Loud);
        return Results.NoContent();
    }
}
