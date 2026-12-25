using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Hands out newer versions of the game. Where the game is built, release.ps1 puts each one in the updates folder,
/// with latest.json to say which is newest, what it should look like once downloaded, and our signature on that.
/// Anybody else's server fetches them from there by itself. It can't hand out anything else: the game checks the
/// signature, and so does this.
/// </summary>
public sealed partial class Updates(IConfiguration settings, IHostEnvironment here, HttpClient http)
{
    public sealed record Latest(string Version, string Sha256, long Size, string? Signature = null);
    sealed record ServerLatest(string Version);
    readonly string _folder = Path.GetFullPath(settings["updates"] ?? Path.Combine(here.ContentRootPath, "data", "updates"));
    string? _toldAbout;

    /// <summary>Which version of the server this is, or null for one run straight from its source.</summary>
    public static string? Mine => typeof(Updates).Assembly.GetName().Version is { Major: < 1 } v ? $"{v.Major}.{v.Minor}.{v.Build}" : null;

    public void Map(WebApplication app)
    {
        app.MapGet("/update", () => Newest() is { } latest ? Results.Ok(latest) : Results.NotFound());
        app.MapGet("/update/{version}", async (string version, HttpContext context) =>
        {
            if (!IsVersion().IsMatch(version) || !File.Exists(Zip(version))) return Results.NotFound();
            // A game that has most of it already only asks for the parts it doesn't.
            var parts = context.Request.GetTypedHeaders().Range?.Ranges;
            string what = parts is { Count: 1 } && parts.First() is { From: { } first, To: { } last } && last >= first ? $"{Terminal.Size(last - first + 1)} of version {version}" : $"version {version} ({Terminal.Size(new FileInfo(Zip(version)).Length)})";
            string? elsewhere = await Elsewhere(version);
            Terminal.Say("PATCH", $"sending {what} to {Terminal.From(context)}{(elsewhere == null ? "" : ", from the downloads address")}", Shade.Loud);
            // Every version of the game follows this, and still asks for only its parts. It isn't to be remembered: it might come from here next time.
            if (elsewhere != null) { context.Response.Headers.CacheControl = "no-store"; return Results.Redirect(elsewhere); }
            return Results.File(Zip(version), "application/zip", $"While You Were Out {version}.zip", enableRangeProcessing: true);
        });
        // What's in it, so they know which parts those are. It's signed too, so it goes out just as it is.
        app.MapGet("/update/{version}/files", (string version) => IsVersion().IsMatch(version) && File.Exists(Files(version)) ? Results.File(Files(version), "text/plain; charset=utf-8") : Results.NotFound());
        // The server program itself, for anyone who'd like a street of their own.
        app.MapGet("/server", () => NewestServer() is { } version ? Results.Ok(new { version }) : Results.NotFound());
        app.MapGet("/download/server", () => NewestServer() is { } version
            ? Results.File(ServerZip, "application/zip", $"While You Were Out Server {version}.zip", enableRangeProcessing: true) : Results.NotFound());
    }

    public string? NewestVersion => Newest()?.Version;
    public bool NewestIsSigned => Newest() is { } latest && Signed.IsOurs(latest.Version, latest.Sha256, latest.Size, latest.Signature ?? "");

    readonly string? _downloads = settings["downloads"] is { Length: > 0 } from ? from.Trim().TrimEnd('/') : null;
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, (bool there, DateTime looked)> _there = new();

    /// <summary>Where else a version can be downloaded from, or null if it has to come from here: there's nowhere else, or it isn't there, or not all of it is.</summary>
    async Task<string?> Elsewhere(string version)
    {
        if (_downloads == null) return null;
        string at = $"{_downloads}/{version}.zip";
        // It's looked at again now and then, and sooner if it wasn't there.
        if (!_there.TryGetValue(version, out var known) || DateTime.UtcNow - known.looked > TimeSpan.FromMinutes(known.there ? 10 : 1))
        {
            bool there = false;
            try
            {
                using var slow = new CancellationTokenSource(TimeSpan.FromSeconds(4));
                using var ask = new HttpRequestMessage(HttpMethod.Head, at);
                using var reply = await http.SendAsync(ask, slow.Token);
                there = reply.IsSuccessStatusCode && reply.Content.Headers.ContentLength == new FileInfo(Zip(version)).Length;
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException)
            {
            }
            if (!there && (known.there || known.looked == default)) Terminal.Say("WARN", $"updates     version {version} isn't at the downloads address, so it's coming from here", Shade.Warn);
            _there[version] = known = (there, DateTime.UtcNow);
        }
        return known.there ? at : null;
    }

    string Zip(string version) => Path.Combine(_folder, version + ".zip");
    string Files(string version) => Path.Combine(_folder, version + ".files");
    string ServerZip => Path.Combine(_folder, "server.zip");

    Latest? Newest()
    {
        try
        {
            var latest = JsonSerializer.Deserialize<Latest>(File.ReadAllText(Path.Combine(_folder, "latest.json")), JsonSerializerOptions.Web);
            return latest != null && IsVersion().IsMatch(latest.Version) && File.Exists(Zip(latest.Version)) ? latest : null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return null; // nothing released yet
        }
    }

    string? NewestServer()
    {
        try
        {
            var latest = JsonSerializer.Deserialize<ServerLatest>(File.ReadAllText(Path.Combine(_folder, "server.json")), JsonSerializerOptions.Web);
            return latest != null && IsVersion().IsMatch(latest.Version) && File.Exists(ServerZip) ? latest.Version : null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Looks for newer versions where the game comes from, now and every half hour, for as long as the server's up.</summary>
    public async Task KeepUp(string from, CancellationToken stopping)
    {
        from = from.Trim().TrimEnd('/');
        while (!stopping.IsCancellationRequested)
        {
            try
            {
                await Fetch(from, stopping);
            }
            catch (Exception e) // whatever it was, or it'd never look again
            {
                if (stopping.IsCancellationRequested) return;
                if (e is not (HttpRequestException or TaskCanceledException or IOException or JsonException or UnauthorizedAccessException or NotSupportedException)) Reports.Own("Looking for an update went wrong", e);
                Terminal.Say("SYS", "updates     couldn't look for a newer version just now. It'll try again in half an hour", Shade.Chatter);
            }
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(30), stopping);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    async Task Fetch(string from, CancellationToken stopping)
    {
        var latest = await http.GetFromJsonAsync<Latest>(from + "/update", JsonSerializerOptions.Web, stopping);
        if (latest?.Version == null || latest.Sha256 == null || !IsVersion().IsMatch(latest.Version) || !IsHash().IsMatch(latest.Sha256) || latest.Size is <= 0 or > 1L << 31) return;
        if (!Signed.IsOurs(latest.Version, latest.Sha256, latest.Size, latest.Signature ?? ""))
        {
            Terminal.Say("WARN", $"updates     version {latest.Version} isn't signed, so it wasn't fetched", Shade.Warn);
            return;
        }
        if (Newest() is not { } have || Version.Parse(latest.Version) > Version.Parse(have.Version))
        {
            Terminal.Say("SYS", $"updates     fetching version {latest.Version} ({Terminal.Size(latest.Size)})");
            Directory.CreateDirectory(_folder);
            string part = Zip(latest.Version) + ".part";
            using (var reply = await http.GetAsync($"{from}/update/{latest.Version}", HttpCompletionOption.ResponseHeadersRead, stopping))
            {
                reply.EnsureSuccessStatusCode();
                await using var to = File.Create(part);
                await using var body = await reply.Content.ReadAsStreamAsync(stopping);
                var buffer = new byte[1 << 17];
                long got = 0;
                for (int n; (n = await body.ReadAsync(buffer, stopping)) > 0;)
                {
                    if ((got += n) > latest.Size) throw new IOException("It's bigger than it said.");
                    await to.WriteAsync(buffer.AsMemory(0, n), stopping);
                }
            }
            string hash;
            await using (var file = File.OpenRead(part)) hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(file, stopping));
            if (hash != latest.Sha256)
            {
                File.Delete(part);
                Terminal.Say("WARN", $"updates     version {latest.Version} arrived damaged. It'll try again later", Shade.Warn);
                return;
            }
            await FetchFiles(from, latest.Version, stopping);
            // The zip goes first, so the server never names a version it can't hand over.
            File.Move(part, Zip(latest.Version), true);
            string named = Path.Combine(_folder, "latest.json");
            File.WriteAllText(named + ".new", JsonSerializer.Serialize(latest, JsonSerializerOptions.Web));
            File.Move(named + ".new", named, true);
            Terminal.Say("SYS", $"updates     players get version {latest.Version} from now on", Shade.Loud);
        }

        // The server doesn't replace itself. It only says when there's a newer one to get.
        if (Mine is not { } mine) return;
        ServerLatest? server;
        try
        {
            server = await http.GetFromJsonAsync<ServerLatest>(from + "/server", JsonSerializerOptions.Web, stopping);
        }
        catch (HttpRequestException)
        {
            return;
        }
        if (server?.Version == null || !IsVersion().IsMatch(server.Version) || Version.Parse(server.Version) <= Version.Parse(mine) || _toldAbout == server.Version) return;
        _toldAbout = server.Version;
        Terminal.Say("SYS", $"updates     THIS SERVER IS VERSION {mine}, AND {server.Version} IS OUT. Get it from {from}/download/server, and put your data folder beside the new one", Shade.Warn);
    }

    /// <summary>The list of what's in it. Players can do without: they'd only have to download all of it.</summary>
    async Task FetchFiles(string from, string version, CancellationToken stopping)
    {
        try
        {
            string list = await http.GetStringAsync($"{from}/update/{version}/files", stopping);
            if (FileList.Read(list, version) != null) await File.WriteAllTextAsync(Files(version), list, stopping);
        }
        catch (HttpRequestException)
        {
        }
    }

    [GeneratedRegex(@"\A\d{1,4}(\.\d{1,4}){1,3}\z")] private static partial Regex IsVersion();
    [GeneratedRegex(@"\A[0-9a-f]{64}\z")] private static partial Regex IsHash();
}
