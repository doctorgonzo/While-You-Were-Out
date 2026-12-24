using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.RateLimiting;

namespace WhileYouWereOut.Server;

/// <summary>
/// Who gets in, and how fast they can talk. Everybody has an allowance of requests that fills back up by itself, the street
/// only holds so many people at once, and whoever runs the server can ban somebody.
/// </summary>
public sealed class Doors(Accounts accounts, Database database, Town town)
{
    // A game in the middle of everything sends about 25 requests a second. One address can be a whole household.
    const int FromAPlayer = 60, FromAnAddress = 240, HeavyFromAnAddress = 10;

    // Signing in and fetching the game aren't done often, and one's 150 MB. A game fetches one in up to five parts.
    const int SignInsAMinute = 20, DownloadsAnHour = 100;

    static readonly TimeSpan SeatLasts = TimeSpan.FromSeconds(60);

    static long _turnedAway;

    /// <summary>How many requests have been refused for coming too fast since this was last asked.</summary>
    public static long TakeTurnedAway() => Interlocked.Exchange(ref _turnedAway, 0);

    // How fast

    public static void AddLimits(IServiceCollection services) => services.AddRateLimiter(o =>
    {
        o.GlobalLimiter = PartitionedRateLimiter.CreateChained(
            Limit(c => AddressOf(c), FromAnAddress, FromAnAddress * 2, TimeSpan.FromSeconds(1)),
            Limit(c => Accounts.Token(c.Request) is { Length: < 200 } token ? token : null, FromAPlayer, FromAPlayer * 2, TimeSpan.FromSeconds(1)),
            Limit(c => IsHeavy(c.Request) ? AddressOf(c) : null, HeavyFromAnAddress, HeavyFromAnAddress * 6, TimeSpan.FromSeconds(1)),
            Limit(c => IsSignIn(c.Request.Path) ? AddressOf(c) : null, SignInsAMinute, SignInsAMinute, TimeSpan.FromMinutes(1)),
            Limit(c => IsDownload(c.Request.Path) ? AddressOf(c) : null, DownloadsAnHour, DownloadsAnHour, TimeSpan.FromHours(1)));
        o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        o.OnRejected = (refused, _) =>
        {
            Interlocked.Increment(ref _turnedAway);
            refused.HttpContext.Response.Headers.RetryAfter = "5";
            return ValueTask.CompletedTask;
        };
    });

    /// <summary>An allowance for each of whatever this picks out. Nothing picked out is no limit.</summary>
    static PartitionedRateLimiter<HttpContext> Limit(Func<HttpContext, string?> whose, int refill, int most, TimeSpan every) =>
        PartitionedRateLimiter.Create<HttpContext, string>(context => whose(context) is not { } key ? RateLimitPartition.GetNoLimiter("") : RateLimitPartition.GetTokenBucketLimiter(key,
            _ => new TokenBucketRateLimiterOptions { TokenLimit = most, TokensPerPeriod = refill, ReplenishmentPeriod = every, QueueLimit = 0 }));

    /// <summary>
    /// Where a request came from, or null for this PC itself. Only something on this PC, which is the tunnel, is believed when it
    /// says it's passing on somebody else's. A home's IPv6 addresses all start the same, so the start is what counts.
    /// </summary>
    static string? AddressOf(HttpContext context)
    {
        var from = context.Connection.RemoteIpAddress;
        if (from == null || IPAddress.IsLoopback(from))
        {
            string passedOn = context.Request.Headers["CF-Connecting-IP"].ToString();
            if (passedOn.Length == 0) return null;
            if (!IPAddress.TryParse(passedOn, out from)) return "?";
        }
        if (from.IsIPv4MappedToIPv6) from = from.MapToIPv4();
        return from.AddressFamily == AddressFamily.InterNetworkV6 ? Convert.ToHexString(from.GetAddressBytes(), 0, 8) : from.ToString();
    }

    /// <summary>The ones that make the server read every house, or a whole one.</summary>
    static bool IsHeavy(HttpRequest request) => request.Path.Value is "/street" or "/house" or "/visit" or "/tapes" or "/grudges" or "/prove" or "/shops" or "/news" or "/operator/people" || request.Path.StartsWithSegments("/tapes") || request.Path.StartsWithSegments("/news");

    static bool IsSignIn(PathString path) => path.StartsWithSegments("/signin") || path.StartsWithSegments("/session");
    static bool IsDownload(PathString path) => path.StartsWithSegments("/update", out var rest) && rest.HasValue && !rest.Value.EndsWith("/files") || path.StartsWithSegments("/download");

    // How old

    public const string VersionHeader = "X-WYWO-Version";

    /// <summary>The oldest game that can play here, or null for any. Program sets it as the server starts, so a release turns nobody away before the countdown.</summary>
    public Version? Wants { get; set; }

    readonly HashSet<long> _told = [];

    /// <summary>
    /// Every game says which version it is, and every reply says which one's wanted. A game that's behind closes itself, and gets the new one as it
    /// opens. The ones up to 0.8.12 say nothing and never close, so they're told in huge letters. None of them get past the front door.
    /// </summary>
    async Task<bool> TurnsAwayOld(HttpContext context, bool frontDoor)
    {
        if (Wants is not { } wants) return false;
        context.Response.Headers[VersionHeader] = wants.ToString();
        string says = context.Request.Headers[VersionHeader].ToString();
        if (frontDoor || Version.TryParse(says, out var theirs) && theirs >= wants) return false;
        string why = $"Version {wants} is out. Restart the game to get it.";
        if (says.Length == 0) context.Response.Headers[Shout.Header] = $"{int.MaxValue};{Shout.MostSeconds};{Convert.ToBase64String(Encoding.UTF8.GetBytes("RESTART THE GAME TO UPDATE"))}";
        if (accounts.WhoIs(context.Request) is { } who)
        {
            GetUp(who.Id);
            bool isNew;
            lock (_told) isNew = _told.Add(who.Id); // once each, whatever their game says it is
            if (isNew) Terminal.Say("PATCH", $"{Terminal.Name(who)} is on an old version{(says.Length == 0 ? "" : $", {Terminal.Short(says, 20)}")}, and was told to restart", Shade.Warn);
        }
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(why);
        return true;
    }

    // How many

    readonly Dictionary<long, DateTime> _seats = [];
    readonly Lock _seating = new();

    /// <summary>Takes a seat, or keeps the one they've got. False if the street's full. Whoever runs the place always fits.</summary>
    bool Sit(Account who)
    {
        var now = DateTime.UtcNow;
        lock (_seating)
        {
            if (!HasRoom(who, now)) return false;
            _seats[who.Id] = now;
            return true;
        }
    }

    bool HasRoom(Account who, DateTime now)
    {
        if (who.Operator || _seats.TryGetValue(who.Id, out var last) && now - last < SeatLasts) return true;
        foreach (var (id, at) in _seats)
            if (now - at >= SeatLasts) _seats.Remove(id);
        return _seats.Count < town.MostPlayers;
    }

    /// <summary>Whether there's no room for them. Asked as they press Play, it takes the seat too.</summary>
    public bool IsFullFor(Account who, bool playing)
    {
        if (playing) return !Sit(who);
        lock (_seating) return !HasRoom(who, DateTime.UtcNow);
    }

    public int CountIn
    {
        get
        {
            lock (_seating) return _seats.Count(s => DateTime.UtcNow - s.Value < SeatLasts);
        }
    }

    public bool IsOn(long account)
    {
        lock (_seating) return _seats.TryGetValue(account, out var last) && DateTime.UtcNow - last < SeatLasts;
    }

    public void GetUp(long account)
    {
        lock (_seating) _seats.Remove(account);
    }

    /// <summary>Everything but the front door needs a seat.</summary>
    public async Task Watch(HttpContext context, RequestDelegate next)
    {
        var path = context.Request.Path;
        bool frontDoor = path == "/" || IsSignIn(path) || path.StartsWithSegments("/me") || path.StartsWithSegments("/hello") || path.StartsWithSegments("/update") || path.StartsWithSegments("/server") ||
            path.StartsWithSegments("/download") || path.StartsWithSegments("/report") || path.StartsWithSegments("/operator") || path.StartsWithSegments("/admin") || path == "/street/passing"; // the last is the menu's, and nobody at the menu's playing yet
        if (await TurnsAwayOld(context, frontDoor)) return;
        if (!frontDoor && accounts.WhoIs(context.Request) is { } who && !Sit(who))
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return;
        }
        if (path == "/session" && HttpMethods.IsDelete(context.Request.Method) && accounts.WhoIs(context.Request) is { } leaving) GetUp(leaving.Id);
        await next(context);
    }

    // Who's who, for whoever runs it

    public void Map(WebApplication app)
    {
        app.MapGet("/operator/people", People);
        app.MapPost("/operator/ban", Ban);
        app.MapPost("/operator/gift", Gift);
    }

    IResult People(HttpRequest request)
    {
        if (accounts.WhoIs(request) is not { Operator: true } who) return Results.NotFound();
        var people = accounts.Everybody().Select(p => new { p.Id, p.Name, p.Joined, p.Banned, p.Gifted, on = IsOn(p.Id) });
        return Results.Ok(new { people, count = CountIn, most = town.MostPlayers });
    }

    public sealed record GiftIn(long Id, bool Given);

    /// <summary>Premium for nothing, for anybody they like.</summary>
    IResult Gift(GiftIn given, HttpRequest request)
    {
        if (accounts.WhoIs(request) is not { Operator: true }) return Results.NotFound();
        lock (database.Changing)
            if (!accounts.Gift(given.Id, given.Given)) return Results.BadRequest("There's nobody like that here.");
        Terminal.Say("AUTH", $"account #{given.Id} {(given.Given ? "was given premium" : "had premium taken back")}", Shade.Loud);
        return Results.NoContent();
    }

    public sealed record BanIn(long Id, bool Banned);

    /// <summary>It signs them out, and they can't sign in again until it's lifted. Their house stays on the street, where it can still be robbed.</summary>
    IResult Ban(BanIn given, HttpRequest request)
    {
        if (accounts.WhoIs(request) is not { Operator: true } who) return Results.NotFound();
        if (given.Id == who.Id || accounts.IsOperator(given.Id)) return Results.BadRequest("They run this server.");
        lock (database.Changing) accounts.Ban(given.Id, given.Banned);
        if (given.Banned) GetUp(given.Id);
        Terminal.Say("AUTH", $"account #{given.Id} was {(given.Banned ? "banned" : "let back in")}", Shade.Loud);
        return Results.NoContent();
    }
}
