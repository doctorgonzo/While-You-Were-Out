using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http.Features;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Bugs that players write in about, and things they'd like, with pictures and the last few seconds of their game. Each one's made into a single page with everything
/// inside it, and waits here until cloud.ps1 -Bugs brings it home and takes it off this machine. Only the server the game comes from takes
/// them. Whoever sent it is only ever who the server says they are. Crash reports, which nobody writes, are in Reports.
/// </summary>
public sealed partial class BugReports(string folder, Accounts accounts)
{
    public const int LongestBody = 14 * 1024 * 1024, LongestText = 2000, MostPictures = 5;
    const int LongestPicture = 3 * 1024 * 1024, LongestClip = 10 * 1024 * 1024, LongestDetails = 64 * 1024, AnHour = 6, AnHourFromEveryone = 60;
    const long MostKept = 1024L * 1024 * 1024; // of the machine's disk, for ones that haven't gone home yet

    /// <summary>What the game says about itself. Everything in it is only somebody's word.</summary>
    public sealed record Details(string? Version, string? Text, string? From, string? Doing, string? Machine, string? Screen, string? Log, string[]? Captions, float ClipAgo, bool Idea = false);

    readonly Lock _changing = new();
    readonly SemaphoreSlim _room = new(2); // each one's a few MB of memory while it's being written
    readonly Dictionary<string, int> _senders = []; // this hour's, and only in memory
    DateTime _hour;
    int _thisHour;

    public void Map(WebApplication app) => app.MapPost("/report/bug", (Delegate)Take);

    async Task<IResult> Take(HttpContext context)
    {
        Terminal.NoRequestLine(context);
        if (context.Request.ContentLength is not (> 0 and <= LongestBody)) return Results.BadRequest("That's too much to send.");
        if (!context.Request.HasFormContentType) return Results.BadRequest("That isn't a report.");
        var who = accounts.WhoIs(context.Request);
        string sender = context.Request.Headers["CF-Connecting-IP"].ToString() is { Length: > 0 } far ? far : context.Connection.RemoteIpAddress?.ToString() ?? "";
        lock (_changing)
        {
            if (DateTime.UtcNow - _hour > TimeSpan.FromHours(1))
            {
                _senders.Clear();
                (_hour, _thisHour) = (DateTime.UtcNow, 0);
            }
            if (_senders.GetValueOrDefault(sender) >= AnHour) return Results.BadRequest("That's a lot of reports. Try again in an hour.");
            if (_thisHour >= AnHourFromEveryone || Kept() > MostKept) return Results.BadRequest("There's no room for more reports right now. Try again later.");
            _senders[sender] = _senders.GetValueOrDefault(sender) + 1;
            _thisHour++;
        }
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = LongestBody;
        await _room.WaitAsync(context.RequestAborted);
        try
        {
            var form = await context.Request.ReadFormAsync(new FormOptions { MultipartBodyLengthLimit = LongestBody, ValueLengthLimit = LongestDetails, ValueCountLimit = MostPictures + 3 }, context.RequestAborted);
            var details = JsonSerializer.Deserialize<Details>(form["details"].ToString(), JsonSerializerOptions.Web);
            if (details is not { Version: { } version, Text: { } text } || !IsVersion().IsMatch(version) || text.Trim().Length is 0 or > LongestText) return Results.BadRequest("That isn't a report.");
            var pictures = form.Files.GetFiles("picture");
            var clips = form.Files.GetFiles("clip");
            if (pictures.Count > MostPictures || clips.Count > 1) return Results.BadRequest("That's too many pictures.");
            var shown = new List<byte[]>();
            foreach (var picture in pictures)
                if (await Read(picture, LongestPicture) is { } bytes && IsJpeg(bytes)) shown.Add(bytes);
                else return Results.BadRequest("That isn't a picture.");
            byte[]? clip = null;
            if (clips.Count == 1 && ((clip = await Read(clips[0], LongestClip)) == null || !IsMp4(clip))) return Results.BadRequest("That isn't a video.");

            var now = DateTime.UtcNow;
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, $"bug-{now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}-{who?.Id ?? 0}-{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4))}.html");
            // Under another name until it's all there, so half of one is never brought home.
            await File.WriteAllTextAsync(file + ".new", Page(details, who, now, shown, clip), new UTF8Encoding(false));
            File.Move(file + ".new", file);
            Terminal.Say("WARN", $"bugs        {(who == null ? "somebody" : Terminal.Name(who))} {(details.Idea ? "suggested something" : "reported a bug")} in version {version}   ({Path.GetFileName(file)}, {Terminal.Size(new FileInfo(file).Length)})", Shade.Warn);
            return Results.NoContent();
        }
        catch (Exception e) when (e is JsonException or InvalidDataException or BadHttpRequestException)
        {
            return Results.BadRequest("That isn't a report.");
        }
        finally
        {
            _room.Release();
        }
    }

    const int Top = 32 * 1024; // as far as what they wrote, and the start of the video

    /// <summary>The ones that haven't gone home yet, for the admin window.</summary>
    public string[] Waiting() => Directory.Exists(folder) ? [.. Directory.GetFiles(folder, "bug-*.html").Select(f => Path.GetFileName(f)).Where(f => IsOurs().IsMatch(f))] : [];

    /// <summary>One of them, or just the top of it. Null if it's gone home, or never was one.</summary>
    public byte[]? Read(string name, bool top)
    {
        if (!IsOurs().IsMatch(name)) return null;
        try
        {
            using var file = new FileStream(Path.Combine(folder, name), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var bytes = new byte[top ? Math.Min(file.Length, Top) : file.Length];
            file.ReadExactly(bytes);
            return bytes;
        }
        catch (IOException)
        {
            return null;
        }
    }

    long Kept() => Directory.Exists(folder) ? new DirectoryInfo(folder).GetFiles("bug-*").Sum(f => f.Length) : 0;

    static async Task<byte[]?> Read(IFormFile file, int most)
    {
        if (file.Length is 0 || file.Length > most) return null;
        using var into = new MemoryStream((int)file.Length);
        await file.CopyToAsync(into);
        return into.ToArray();
    }

    static bool IsJpeg(byte[] file) => file.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]);
    static bool IsMp4(byte[] file) => file.Length > 12 && file.AsSpan(4, 4).SequenceEqual("ftyp"u8);

    /// <summary>Gets rid of whatever an account sent that hasn't gone home yet. (Leaving)</summary>
    public void Forget(long account)
    {
        if (account <= 0 || !Directory.Exists(folder)) return;
        foreach (string file in Directory.GetFiles(folder, $"bug-*-{account.ToString(CultureInfo.InvariantCulture)}-*.html"))
            if (IsOurs().Match(Path.GetFileName(file)) is { Success: true } m && m.Groups[1].Value == account.ToString(CultureInfo.InvariantCulture)) File.Delete(file);
    }

    // The page. Strangers wrote what's in it, so every word goes through Safe, and the page isn't allowed to run or fetch anything.

    static string Safe(string? text) => HtmlEncoder.Default.Encode(text ?? "");

    static string Some(string? text, int most)
    {
        text = Scrub.Clean(text ?? "").Trim();
        return text.Length > most ? text[..most] : text;
    }

    static string Page(Details given, Account? who, DateTime at, List<byte[]> pictures, byte[]? clip)
    {
        var page = new StringBuilder((pictures.Sum(p => p.Length) + (clip?.Length ?? 0)) / 3 * 4 + 16384);
        string text = given.Text!.Trim().Replace("\r", ""), first = text.Split('\n')[0];
        page.Append("""
            <!DOCTYPE html>
            <html lang="en"><head><meta charset="utf-8">
            <meta http-equiv="Content-Security-Policy" content="default-src 'none'; img-src data:; media-src data:; style-src 'unsafe-inline'">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>
            """).Append(Safe(Terminal.Short(first, 70))).Append("""
            </title>
            <style>
              :root { color-scheme: dark; --bg: #0f1420; --panel: #171d2b; --line: #262f45; --ink: #e8e4d4; --dim: #8b90a3; --pink: #f7b3c6; --gold: #f2c46d; }
              * { box-sizing: border-box; }
              body { margin: 0; padding: 32px 20px 64px; background: var(--bg); color: var(--ink); font: 16px/1.55 "Segoe UI", system-ui, sans-serif; }
              main { max-width: 980px; margin: 0 auto; }
              header { display: flex; flex-wrap: wrap; gap: 4px 16px; align-items: baseline; border-bottom: 3px solid var(--pink); padding-bottom: 12px; }
              h1 { margin: 0; font-size: 24px; color: var(--pink); } header span { color: var(--dim); }
              h2 { margin: 32px 0 10px; font-size: 14px; color: var(--gold); }
              .said { margin: 24px 0 0; padding: 18px 20px; background: var(--panel); border: 1px solid var(--line); font-size: 18px; white-space: pre-wrap; overflow-wrap: anywhere; }
              video, img { display: block; width: 100%; height: auto; background: #000; border: 1px solid var(--line); }
              .more { display: grid; grid-template-columns: repeat(auto-fit, minmax(260px, 1fr)); gap: 14px; margin-top: 14px; }
              figure { margin: 0; } figcaption { color: var(--dim); font-size: 14px; padding-top: 5px; }
              dl { display: grid; grid-template-columns: max-content 1fr; gap: 6px 20px; margin: 0; } dt { color: var(--dim); } dd { margin: 0; overflow-wrap: anywhere; }
              pre { margin: 0; padding: 14px 16px; background: var(--panel); border: 1px solid var(--line); font: 13px/1.5 Consolas, monospace; white-space: pre-wrap; overflow-wrap: anywhere; }
              @media (max-width: 560px) { dl { grid-template-columns: 1fr; gap: 0; } dd { margin-bottom: 10px; } }
            </style></head><body><main>
            """);
        page.Append("<header><h1>").Append(given.Idea ? "Suggestion" : "Bug report").Append("</h1><span>").Append(at.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)).Append(" UTC</span><span>Version ").Append(Safe(given.Version))
            .Append("</span><span>").Append(who == null ? "Not signed in" : $"{Safe(who.Name)}, account #{who.Id}").Append("</span></header>");
        page.Append("<p class=\"said\">").Append(Safe(text)).Append("</p>");
        if (clip != null)
            page.Append("<h2>The last few seconds").Append(Ago(given.ClipAgo)).Append("</h2><video controls loop muted preload=\"auto\" src=\"data:video/mp4;base64,").Append(Convert.ToBase64String(clip)).Append("\"></video>");
        if (pictures.Count > 0)
        {
            page.Append("<h2>Pictures</h2>");
            for (int i = 0; i < pictures.Count; i++)
            {
                if (i == 1) page.Append("<div class=\"more\">");
                string caption = Some(given.Captions?.ElementAtOrDefault(i), 60);
                page.Append("<figure><img alt=\"").Append(Safe(caption)).Append("\" src=\"data:image/jpeg;base64,").Append(Convert.ToBase64String(pictures[i])).Append("\"><figcaption>").Append(Safe(caption)).Append("</figcaption></figure>");
            }
            if (pictures.Count > 1) page.Append("</div>");
        }
        page.Append("<h2>Their game</h2><dl>");
        void Row(string name, string? value, int most)
        {
            if (Some(value, most) is { Length: > 0 } shown) page.Append("<dt>").Append(name).Append("</dt><dd>").Append(Safe(shown)).Append("</dd>");
        }
        Row("Sent from", given.From, 60);
        Row("Doing", given.Doing, 100);
        Row("Screen", given.Screen, 100);
        Row("PC", given.Machine, 300);
        page.Append("</dl>");
        if (!given.Idea && Some(given.Log, 12000) is { Length: > 0 } log) page.Append("<h2>The end of the log</h2><pre>").Append(Safe(log)).Append("</pre>");
        return page.Append("</main></body></html>\n").ToString();
    }

    /// <summary>How long before they wrote it that the clip stops, if it was a while.</summary>
    static string Ago(float seconds) => !float.IsFinite(seconds) || seconds < 60 ? "" : seconds < 5400 ? $", {Math.Round(seconds / 60)} minutes before they wrote this" : ", hours before they wrote this";

    [GeneratedRegex(@"\A\d{1,4}(\.\d{1,4}){1,3}\z")]
    private static partial Regex IsVersion();

    [GeneratedRegex(@"\Abug-\d{8}-\d{6}-(\d+)-[0-9a-f]{8}\.html\z")]
    private static partial Regex IsOurs();
}
