using System.Globalization;
using System.Net;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// What whoever runs this server has set for it: its name, its house rules, and whether they can watch. All of it
/// comes from the settings file, and players are told all of it before they sign in.
/// </summary>
public sealed class Town
{
    public string Name { get; }
    public int StartingCash { get; }
    public int Paycheck { get; }

    /// <summary>How long the police take here, next to how long they usually take. 1 is the usual.</summary>
    public float Police { get; }

    /// <summary>How many people can be on at once. Anybody after that is told the street's full.</summary>
    public int MostPlayers { get; }

    /// <summary>About how many hours there are between visits from our own burglars, for each house. 0 is never.</summary>
    public int BurglarHours { get; }

    /// <summary>Only the tests set this, so they don't have to wait for one.</summary>
    public bool BurglarsHurry { get; }

    /// <summary>The only one of them who comes, or 0 for any. Only the tests set this too.</summary>
    public int TestBurglar { get; }

    /// <summary>Operators can see into every house, live. Off unless it's asked for, and players are told when it's on.</summary>
    public bool Watch { get; }

    /// <summary>Skins, vans and mohawks are only for people with premium. Off unless it's asked for.</summary>
    public bool LockPremium { get; }

    /// <summary>Signing in with the key each game keeps, which needs nothing set up. On when there's no other way in.</summary>
    public bool Keys { get; }

    const int UsualMostPlayers = 100;

    /// <summary>Only the tests set this. It stops the town's clock at one hour, and keeps the police off the street, so nothing depends on when they're run.</summary>
    public static float? TestHour { get; private set; }

    /// <summary>The hour it is in town.</summary>
    public static float Hour => TestHour ?? TownClock.HourAt(Now);

    static long _shift; // in ticks. It's gone when the server's restarted

    /// <summary>What the town goes by: the real time, moved on or back by however much an operator's moved the clock. Only for what comes from the clock, and never for how long something took.</summary>
    public static DateTime Now => DateTime.UtcNow.AddTicks(Interlocked.Read(ref _shift));
    public static long ShiftMs => Interlocked.Read(ref _shift) / TimeSpan.TicksPerMillisecond;

    /// <summary>Moves the clock for everybody. Null puts it back.</summary>
    public static void SetHour(float? hour)
    {
        if (TestHour != null && hour is { } still) TestHour = (still % 24 + 24) % 24;
        Interlocked.Exchange(ref _shift, hour is { } h ? TownClock.ShiftTo(DateTime.UtcNow, h).Ticks : 0);
    }

    /// <summary>Which day it is in town. With the clock stopped, it's the real one, so it doesn't move on in the middle of a test.</summary>
    public static int Day => TestHour != null ? Database.Today : TownClock.DayAt(Now);

    /// <summary>What the town's clock says in seconds, for who's in and who's out.</summary>
    public static double Clock => TestHour != null ? Lives.Clock(Day, Hour) : Lives.Clock(Now);

    /// <summary>When a job began, for its weather. With the clock stopped it's none, which is always dry: rain hides noise, and it comes and goes with the real time.</summary>
    public static DateTime? Began(DateTime at) => TestHour == null ? at.AddTicks(Interlocked.Read(ref _shift)) : null;

    /// <summary>Only the tests set this, too: one cop on foot who stands still, as how far along, how far to the left, and which way they face.</summary>
    public static Officer? TestCop { get; private set; }

    /// <summary>Whether anybody's ever in when one of the houses we keep gets robbed. Off with the clock stopped, unless a test asks.</summary>
    public static bool Residents { get; private set; } = true;

    /// <summary>Whether a setting's on. A true with no quotes in a settings file gets here as "True".</summary>
    public static bool IsOn(IConfiguration settings, string what) => bool.TryParse(settings[what], out bool on) && on;

    public Town(IConfiguration settings)
    {
        int Whole(string name, int usual, int least, int most) => int.TryParse(settings[name], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? Math.Clamp(n, least, most) : usual;
        Name = Clean(settings["name"], 40) ?? "";
        StartingCash = Whole("rules:startingCash", Shop.StartingCash, 0, 1_000_000);
        Paycheck = Whole("rules:paycheck", Shop.Paycheck, 0, 100_000);
        Police = Whole("rules:policePercent", 100, 25, 400) / 100f;
        MostPlayers = Whole("mostPlayers", UsualMostPlayers, 1, 10_000);
        BurglarHours = Whole("rules:burglarHours", 24, 0, 24 * 30);
        BurglarsHurry = settings["testBurglars"] == "true";
        TestBurglar = Whole("testBurglar", 0, 0, Crook.All.Length);
        if (long.TryParse(settings["testShift"], out long moved)) Interlocked.Exchange(ref _shift, moved * TimeSpan.TicksPerSecond); // seconds, for the tests
        TestHour = float.TryParse(settings["testHour"], NumberStyles.Float, CultureInfo.InvariantCulture, out float hour) ? hour : null;
        if (TestHour != null && settings["testCop"]?.Split(',') is { Length: 3 } cop)
        {
            float Part(int i) => float.Parse(cop[i], CultureInfo.InvariantCulture);
            var at = Road.At(Part(0), Part(1));
            TestCop = new Officer { Id = 7, Kind = PatrolKind.OnFoot, Skin = "male_police_officer_1", X = at.X, Z = at.Y, Yaw = Part(2), Heading = Part(2) };
        }
        Residents = TestHour == null || settings["testResidents"] == "true";
        Watch = settings["watch"] is "true" or "True";
        LockPremium = settings["lockPremium"] is "true" or "True";
        bool others = Ready(settings, "discord") || Ready(settings, "google");
        Keys = settings["keys"] is "true" or "True" || !others && settings["keys"] is not ("false" or "False");
    }

    public static bool Ready(IConfiguration settings, string provider) =>
        Filled(settings[$"{provider}:clientId"]) && Filled(settings[$"{provider}:clientSecret"]);

    static bool Filled(string? value) => !string.IsNullOrWhiteSpace(value) && !value.StartsWith("PASTE");

    /// <summary>A name somebody typed, made fit to show: one line, no odd characters, and not too long. Null if nothing's left.</summary>
    public static string? Clean(string? name, int longest)
    {
        if (name == null) return null;
        var kept = new System.Text.StringBuilder();
        foreach (char c in name.Normalize())
        {
            if (char.IsControl(c) || c is >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069' or '\u2028' or '\u2029' or '\u200B' or '\uFEFF') continue;
            if (char.IsWhiteSpace(c))
            {
                if (kept.Length > 0 && kept[^1] != ' ') kept.Append(' ');
            }
            else kept.Append(c);
            if (kept.Length >= longest) break;
        }
        string clean = kept.ToString().Trim();
        return clean.Length == 0 ? null : clean;
    }

    /// <summary>True for a game running on the same PC as the server, and asking for it by that name. Anything a tunnel or a proxy passed on doesn't count.</summary>
    public static bool IsThisPc(HttpContext context)
    {
        var headers = context.Request.Headers;
        if (headers.ContainsKey("X-Forwarded-For") || headers.ContainsKey("CF-Connecting-IP") || headers.ContainsKey("Forwarded") || headers.ContainsKey("X-Real-IP")) return false;
        if (context.Connection.RemoteIpAddress is not { } from || !IPAddress.IsLoopback(from)) return false;
        return context.Request.Host.Host is "localhost" or "127.0.0.1" or "[::1]";
    }
}
