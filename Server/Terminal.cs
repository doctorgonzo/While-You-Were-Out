using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Channels;

namespace WhileYouWereOut.Server;

/// <summary>How much a line stands out. Chatter is what scrolls by all the time; Loud is what you'd want to see from across the room.</summary>
public enum Shade { Chatter, Normal, Loud, Warn, Fail }

/// <summary>
/// The server's window: everything that happens, as it happens, in green on black, timed to the millisecond.
/// Lines wait in a queue and one thread writes them, so a window that's busy, or paused by a click, never
/// holds up the game. If the queue fills, the oldest lines are dropped.
/// </summary>
public static class Terminal
{
    const string Dark = "\e[38;2;0;59;0m", Dim = "\e[38;2;0;143;17m", Green = "\e[38;2;0;255;65m", Bright = "\e[38;2;200;255;210m",
        Amber = "\e[38;2;255;176;0m", Red = "\e[38;2;255;64;64m", Black = "\e[48;2;13;2;8m", EndOfLine = "\e[K", Reset = "\e[0m";
    static readonly object NoLine = new();

    static readonly Channel<string> Lines = Channel.CreateBounded<string>(new BoundedChannelOptions(20_000) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
    static string _mode = "";
    static readonly bool Color = CanColor();
    static readonly Thread Writer = new(Write) { IsBackground = true, Name = "Terminal" };
    static readonly long Started = Stopwatch.GetTimestamp();

    public static TimeSpan Uptime => Stopwatch.GetElapsedTime(Started);

    /// <summary>Whether the window is in color, and if not, what stopped it.</summary>
    public static string Mode => _mode;

    /// <summary>Shows the title, with a second of rain first if there's a real window to show it in.</summary>
    public static void Open()
    {
        if (Color)
        {
            Console.Title = "While You Were Out // server";
            Console.Out.Write(Black + "\e[2J\e[H");
            Rain();
            string[] title = ["┌" + new string('─', 70) + "┐", "│   W H I L E   Y O U   W E R E   O U T" + new string(' ', 32) + "│",
                "│   s e r v e r   c o n s o l e" + new string(' ', 40) + "│", "└" + new string('─', 70) + "┘"];
            for (int i = 0; i < title.Length; i++) Console.Out.Write($"  {(i is 1 ? Bright : i is 2 ? Dim : Green)}{title[i]}{EndOfLine}\n");
            Console.Out.Write(EndOfLine + "\n");
        }
        Writer.Start();
    }

    /// <summary>Writes what's still waiting and gives the window its own colors back.</summary>
    public static void Close()
    {
        Lines.Writer.TryComplete();
        if (Writer.IsAlive) Writer.Join(2000);
        if (Color) Console.Out.Write(Reset + "\n");
    }

    /// <summary>One line. The text can hold anything a player sent: it can't change the window's colors or move its cursor.</summary>
    public static void Say(string tag, string text, Shade shade = Shade.Normal)
    {
        string time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
        text = Clean(text);
        if (!Color)
        {
            Lines.Writer.TryWrite($"{time} | {tag,-5} | {text}\n");
            return;
        }
        var (label, words) = shade switch
        {
            Shade.Chatter => (Dim, Dim), Shade.Loud => (Bright, Bright), Shade.Warn => (Amber, Amber), Shade.Fail => (Red, Red), _ => (Green, Green),
        };
        Lines.Writer.TryWrite($"{Dim}{time} {Dark}│ {label}{tag,-5} {Dark}│ {words}{text}{EndOfLine}\n");
    }

    public static string Name(Account who) => $"{who.Name}#{who.Id}";

    public static string Size(long bytes) => bytes < 1000 ? $"{bytes} B" : bytes < 1_000_000 ? $"{bytes / 1000.0:0.0} kB" : $"{bytes / 1_000_000.0:0.0} MB";

    public static string Short(string text, int length) => text.Length <= length ? text : text[..(length - 1)] + "…";

    /// <summary>Where a request came from. Everything from outside arrives through the tunnel, which says who sent it.</summary>
    public static string From(HttpContext context)
    {
        string sender = context.Request.Headers["CF-Connecting-IP"].ToString(), country = context.Request.Headers["CF-IPCountry"].ToString();
        if (sender.Length == 0) return context.Connection.RemoteIpAddress is { } near && !IPAddress.IsLoopback(near) ? near.ToString() : "this PC";
        return (IPAddress.TryParse(sender, out var far) ? far.ToString() : "?") + (country.Length == 2 && country.All(char.IsAsciiLetter) ? " " + country.ToUpperInvariant() : "");
    }

    /// <summary>Something else has written a better line for this request, so it gets none of the usual kind.</summary>
    public static void NoRequestLine(HttpContext context) => context.Items[NoLine] = true;

    /// <summary>A line for every request: what was asked, the answer, how long it took, and who asked.</summary>
    public static async Task Requests(HttpContext context, RequestDelegate next)
    {
        long began = Stopwatch.GetTimestamp();
        int status = 500;
        try
        {
            await next(context);
            status = context.Response.StatusCode;
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            status = 499; // they hung up
            throw;
        }
        finally
        {
            if (!context.Items.ContainsKey(NoLine) || status >= 400)
            {
                var request = context.Request;
                string path = request.Path.Value ?? "";
                // A robbery's address is a key to it. The start is enough to tell two apart.
                if (path.StartsWith("/robbery/") && path.Length > 16) path = path[..15] + "…";
                bool chatter = (request.Method, path) is ("POST", "/home") or ("GET", "/street");
                string who = context.Items.TryGetValue(typeof(Account), out var found) && found is Account account ? Name(account) : "-";
                string sent = request.ContentLength is > 0 and var size ? "↑" + Size(size) : "";
                Say("NET", $"{request.Method,-6} {Short(path, 24),-24} {status} {Stopwatch.GetElapsedTime(began).TotalMilliseconds,7:0.0}ms {sent,8}  {who}  {From(context)}",
                    status >= 500 ? Shade.Fail : status >= 400 ? Shade.Warn : chatter ? Shade.Chatter : Shade.Normal);
            }
        }
    }

    /// <summary>What ASP.NET itself has to say, in the same window and the same colors.</summary>
    public sealed class Provider : ILoggerProvider
    {
        public ILogger CreateLogger(string category) => new Voice(category.StartsWith("Microsoft.Hosting") ? "SYS" : category[(category.LastIndexOf('.') + 1)..]);
        public void Dispose() { }

        sealed class Voice(string from) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel level) => level != LogLevel.None;

            public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                var shade = level >= LogLevel.Error ? Shade.Fail : level == LogLevel.Warning ? Shade.Warn : level == LogLevel.Information ? Shade.Normal : Shade.Chatter;
                string tag = level >= LogLevel.Error ? "ERROR" : level == LogLevel.Warning ? "WARN" : "SYS";
                foreach (string line in formatter(state, exception).Split('\n')) Say(tag, (from == "SYS" ? "" : from + ": ") + line.TrimEnd(), shade);
                foreach (string line in (exception?.ToString() ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries).Take(14)) Say(tag, "  " + line.TrimEnd(), shade);
            }
        }
    }

    static void Write()
    {
        var batch = new StringBuilder();
        while (Lines.Reader.WaitToReadAsync().AsTask().GetAwaiter().GetResult())
        {
            batch.Clear();
            while (batch.Length < 32_000 && Lines.Reader.TryRead(out string? line)) batch.Append(line);
            try
            {
                Console.Out.Write(batch.ToString());
            }
            catch (IOException)
            {
                // The window's gone. The server carries on without one.
            }
        }
    }

    /// <summary>Letters fall down the window for a moment, and what's left of them stays above the title.</summary>
    static void Rain()
    {
        int width, height = 7;
        try
        {
            width = Math.Clamp(Console.WindowWidth - 3, 40, 110);
        }
        catch (IOException)
        {
            return;
        }
        // Windows Terminal can draw the katakana. The older console window shows boxes for them.
        string glyphs = (Environment.GetEnvironmentVariable("WT_SESSION") != null ? "ｦｱｳｴｵｶｷｹｺｻｼｽｾｿﾀﾂﾃﾅﾆﾇﾈﾊﾋﾎﾏﾐﾑﾒﾓﾔﾕﾗﾘﾜ" : "ABCDEF") + "0123456789:.=*+-<>|";
        var random = Random.Shared;
        var heads = new float[width];
        var speeds = new float[width];
        var tails = new int[width];
        for (int c = 0; c < width; c++) (heads[c], speeds[c], tails[c]) = (random.Next(-height * 2, 1), 0.5f + random.NextSingle(), random.Next(2, height));

        var frame = new StringBuilder();
        Console.Out.Write("\e[?25l");
        for (int step = 0; step < 18; step++)
        {
            frame.Clear();
            if (step > 0) frame.Append($"\e[{height}A");
            for (int row = 0; row < height; row++)
            {
                frame.Append("  ");
                for (int c = 0; c < width; c++)
                {
                    int behind = (int)heads[c] - row;
                    // Every other column, so it reads as rain and not as a wall.
                    if (c % 2 == 1 || behind < 0 || behind > tails[c]) frame.Append(' ');
                    else frame.Append(behind == 0 ? Bright : behind == 1 ? Green : behind * 2 <= tails[c] ? Dim : Dark).Append(glyphs[random.Next(glyphs.Length)]);
                }
                frame.Append(EndOfLine).Append('\n');
            }
            Console.Out.Write(frame.ToString());
            for (int c = 0; c < width; c++)
            {
                heads[c] += speeds[c];
                if (heads[c] - tails[c] > height) (heads[c], tails[c]) = (random.Next(-4, 0), random.Next(2, height));
            }
            Thread.Sleep(45);
        }
        Console.Out.Write("\e[?25h" + EndOfLine + "\n");
    }

    static string Clean(string text)
    {
        static bool Bad(char c) => char.IsControl(c) || c is >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069' or '\u2028' or '\u2029';
        if (!text.Any(Bad)) return text;
        return string.Create(text.Length, text, (to, from) =>
        {
            for (int i = 0; i < to.Length; i++) to[i] = Bad(from[i]) ? '?' : from[i];
        });
    }

    static bool CanColor()
    {
        try
        {
            // Names can be in any alphabet, and a file made from this should read the same as the window.
            Console.OutputEncoding = new UTF8Encoding(false);
        }
        catch (IOException)
        {
        }
        bool Plain(string why)
        {
            _mode = "plain text, because " + why;
            return false;
        }
        _mode = "in color";
        if (Environment.GetEnvironmentVariable("NO_COLOR") != null) return Plain("NO_COLOR is set where this was started from");
        if (Environment.GetEnvironmentVariable("FORCE_COLOR") != null) return true;
        if (Console.IsOutputRedirected) return Plain("it's going to a file or another program");
        if (!OperatingSystem.IsWindows()) return true;
        // The older console window only reads color codes once it's told to.
        nint window = GetStdHandle(-11);
        return GetConsoleMode(window, out uint mode) && SetConsoleMode(window, mode | 4) || Plain("this window can't show colors");
    }

    [DllImport("kernel32.dll")] static extern nint GetStdHandle(int which);
    [DllImport("kernel32.dll")] static extern bool GetConsoleMode(nint handle, out uint mode);
    [DllImport("kernel32.dll")] static extern bool SetConsoleMode(nint handle, uint mode);
}
