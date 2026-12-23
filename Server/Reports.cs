using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Crash reports, from players' games and from servers. They all go to the server the game comes from, which keeps one file
/// for each kind of trouble and counts how often it happens. Nothing in them says who sent it, and nothing about that is kept.
/// </summary>
public sealed partial class Reports
{
    const int MostKinds = 400, MostVersions = 30, AnHour = 30, AnHourFromEveryone = 600, LongestBody = 64 * 1024;

    /// <summary>What's sent. From is "game" or "server".</summary>
    public sealed record Given(string? From, string? Version, string? What, string? Where, string? Doing, string? Machine, string? Log);

    public sealed class Kind
    {
        public string What { get; set; } = "";
        public string From { get; set; } = "";
        public int Times { get; set; }
        public DateTime First { get; set; }
        public DateTime Last { get; set; }
        public Dictionary<string, int> Versions { get; set; } = [];
        public string Doing { get; set; } = "";
        public string Machine { get; set; } = "";
        public string[] Where { get; set; } = [];
        public string[] Log { get; set; } = [];
    }

    static readonly JsonSerializerOptions Neat = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    static Reports? _mine;

    readonly string _folder;
    readonly string? _sendTo;
    readonly HttpClient _http;
    readonly Lock _changing = new();
    readonly Dictionary<string, int> _senders = []; // this hour's, and only in memory
    readonly HashSet<string> _sent = [];
    DateTime _hour;
    int _thisHour;

    /// <param name="sendTo">Where the game comes from, for anybody else's server, or null to keep its own here.</param>
    public Reports(string folder, string? sendTo, HttpClient http)
    {
        (_folder, _sendTo, _http) = (folder, sendTo?.Trim().TrimEnd('/'), http);
        _mine = this;
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Own("The server crashed", e.ExceptionObject as Exception, true);
        TaskScheduler.UnobservedTaskException += (_, e) => Own("Something failed with nobody waiting for it", e.Exception);
    }

    public void Map(WebApplication app) => app.MapPost("/report", async (HttpContext context) =>
    {
        Terminal.NoRequestLine(context);
        if (context.Request.ContentLength is not (> 0 and <= LongestBody)) return Results.BadRequest("That's too much.");
        string sender = context.Request.Headers["CF-Connecting-IP"].ToString() is { Length: > 0 } far ? far : context.Connection.RemoteIpAddress?.ToString() ?? "";
        lock (_changing)
        {
            if (DateTime.UtcNow - _hour > TimeSpan.FromHours(1))
            {
                _senders.Clear();
                (_hour, _thisHour) = (DateTime.UtcNow, 0);
            }
            if (++_thisHour > AnHourFromEveryone || (_senders[sender] = _senders.GetValueOrDefault(sender) + 1) > AnHour) return Results.StatusCode(429);
        }
        try
        {
            var given = await context.Request.ReadFromJsonAsync<Given>(JsonSerializerOptions.Web, context.RequestAborted);
            if (given is not { What.Length: > 0, Version.Length: > 0 } || !IsVersion().IsMatch(given.Version)) return Results.BadRequest("That isn't a report.");
            Keep(given with { From = given.From == "server" ? "server" : "game" });
            return Results.NoContent();
        }
        catch (Exception e) when (e is JsonException or BadHttpRequestException or InvalidOperationException)
        {
            return Results.BadRequest("That isn't a report.");
        }
    });

    /// <summary>The server's own trouble. It mustn't make more of it, so this never throws.</summary>
    public static void Own(string what, Exception? error, bool dying = false)
    {
        if (_mine is not { } mine) return;
        try
        {
            var inner = error is AggregateException { InnerException: { } first } ? first : error;
            var given = new Given("server", Updates.Mine ?? "0.0.0", inner == null ? what : $"{what}. {inner.GetType().Name}: {inner.Message}", inner?.ToString(), "", Environment.OSVersion.ToString(), "");
            if (mine._sendTo == null)
            {
                mine.Keep(given);
                return;
            }
            var sending = Task.Run(() => mine.Send(given));
            if (dying) sending.Wait(TimeSpan.FromSeconds(5));
        }
        catch (Exception)
        {
        }
    }

    async Task Send(Given given)
    {
        given = Scrubbed(given);
        lock (_changing)
            if (_sent.Count > 20 || !_sent.Add(Key(given))) return; // each kind once, for as long as the server's up
        try
        {
            using var reply = await _http.PostAsync(_sendTo + "/report", new StringContent(JsonSerializer.Serialize(given, JsonSerializerOptions.Web), Encoding.UTF8, "application/json"));
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or UriFormatException or InvalidOperationException)
        {
        }
    }

    static Given Scrubbed(Given g)
    {
        static string Some(string? text, int most)
        {
            text = Scrub.Clean(text ?? "");
            return text.Length > most ? text[..most] : text;
        }
        return g with
        {
            What = Some(g.What, 400).Replace('\n', ' ').Replace('\r', ' '), Where = Some(g.Where, 12000), Doing = Some(g.Doing, 100), Machine = Some(g.Machine, 300), Log = Some(g.Log, 12000),
        };
    }

    /// <summary>Two reports are the same kind if they say the same thing from the same place, whatever the numbers in them.</summary>
    static string Key(Given given)
    {
        var top = (given.Where ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Take(4);
        string words = Numbers().Replace($"{given.From}\n{given.What}\n{string.Join("\n", top)}", "#");
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(words)))[..12];
    }

    static string[] Lines(string? text) => (text ?? "").Replace("\r", "").Split('\n').Where(l => l.Trim().Length > 0).ToArray();

    void Keep(Given given)
    {
        given = Scrubbed(given);
        string key = Key(given), file = Path.Combine(_folder, key + ".json");
        lock (_changing)
        {
            Directory.CreateDirectory(_folder);
            Kind? kind = null;
            if (File.Exists(file))
            {
                try
                {
                    kind = JsonSerializer.Deserialize<Kind>(File.ReadAllText(file));
                }
                catch (JsonException)
                {
                }
            }
            bool isNew = kind == null;
            if (isNew && Directory.GetFiles(_folder, "*.json").Length >= MostKinds && !MakeRoom()) return;
            kind ??= new Kind { First = DateTime.Now };
            (kind.What, kind.From, kind.Times, kind.Last) = (given.What!, given.From!, kind.Times + 1, DateTime.Now);
            if (kind.Versions.ContainsKey(given.Version!) || kind.Versions.Count < MostVersions) kind.Versions[given.Version!] = kind.Versions.GetValueOrDefault(given.Version!) + 1;
            (kind.Doing, kind.Machine, kind.Where, kind.Log) = (given.Doing!, given.Machine!, Lines(given.Where), Lines(given.Log));
            File.WriteAllText(file + ".new", JsonSerializer.Serialize(kind, Neat));
            File.Move(file + ".new", file, true);
            if (isNew) Terminal.Say("WARN", $"reports     something new went wrong in {(given.From == "game" ? "somebody's game" : "a server")}, version {given.Version}: {Terminal.Short(given.What!, 140)}   ({key}.json)", Shade.Warn);
        }
    }

    /// <summary>Lets go of the oldest thing that only ever happened once, or somebody's flood would keep out everything after it. False if there isn't one.</summary>
    bool MakeRoom()
    {
        foreach (var old in new DirectoryInfo(_folder).GetFiles("*.json").OrderBy(f => f.LastWriteTimeUtc))
        {
            try
            {
                if (JsonSerializer.Deserialize<Kind>(File.ReadAllText(old.FullName)) is { Times: > 1 }) continue;
            }
            catch (JsonException)
            {
                // Nobody can read it, so nobody'll miss it.
            }
            old.Delete();
            return true;
        }
        return false;
    }

    /// <summary>One line for when the server starts.</summary>
    public string Waiting
    {
        get
        {
            if (_sendTo != null) return "if this server breaks, what broke is sent to whoever makes the game, and never who was on it. \"reports\": false stops that";
            var files = Directory.Exists(_folder) ? new DirectoryInfo(_folder).GetFiles("*.json") : [];
            return files.Length == 0 ? "nobody's had any trouble" : $"{files.Length} kinds of trouble in {_folder}, the last at {files.Max(f => f.LastWriteTime):yyyy-MM-dd HH:mm}";
        }
    }

    [GeneratedRegex(@"\A\d{1,4}(\.\d{1,4}){1,3}\z")]
    private static partial Regex IsVersion();

    [GeneratedRegex(@"0x[0-9A-Fa-f]+|\b[0-9A-F]{8,16}\b|\d+")]
    private static partial Regex Numbers();
}
