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

    /// <summary>
    /// Whether the window says who's who. It doesn't, unless the settings ask for it: whoever runs a server is a player
    /// on it too, and gets told no more than any other. Then only the server's own lines and its troubles are shown.
    /// </summary>
    public static bool Full;
    static long _asked;

    /// <summary>Where the server's own lines are kept, for after the window's gone. (ServerLog)</summary>
    public static ServerLog? Log;

    /// <summary>One line, for the admin window's log. (admin.html)</summary>
    public sealed record Line(long N, string Time, string Tag, string Text, Shade Shade);

    // The last hour, for the admin window. Only in memory: these have people's internet addresses in them, and the privacy policy says those don't stay.
    const int MostRemembered = 3000;
    static readonly TimeSpan Remembered = TimeSpan.FromHours(1);
    static readonly Queue<(DateTime at, Line line)> Recent = new();
    static readonly Timer Forgetting = new(_ => { lock (Recent) Forget(); }, null, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5));
    static long _said;

    /// <summary>Which run of the server this is, since the lines are counted from the start of each.</summary>
    public static long Run { get; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    /// <summary>What's been said since a line, oldest first, and no more than the newest few hundred.</summary>
    public static Line[] Since(long after)
    {
        lock (Recent)
        {
            Forget();
            return Recent.Select(r => r.line).Where(l => l.N > after).TakeLast(600).ToArray();
        }
    }

    static void Remember(string time, string tag, string text, Shade shade)
    {
        lock (Recent)
        {
            Recent.Enqueue((DateTime.UtcNow, new Line(++_said, time, tag, text, shade)));
            Forget();
        }
    }

    static void Forget()
    {
        while (Recent.Count > MostRemembered || Recent.TryPeek(out var oldest) && DateTime.UtcNow - oldest.at > Remembered) Recent.Dequeue();
    }

    /// <summary>How many requests there have been since this was last asked.</summary>
    public static long TakeAsked() => Interlocked.Exchange(ref _asked, 0);

    public static TimeSpan Uptime => Stopwatch.GetElapsedTime(Started);

    /// <summary>Whether the window is in color, and if not, what stopped it.</summary>
    public static string Mode => _mode;

    /// <summary>Shows the title. If there's a real window to show it in, it rains along the top from here on.</summary>
    public static void Open()
    {
        if (Color)
        {
            Console.Title = "While You Were Out // server";
            Console.Out.Write(Black + "\e[2J\e[H");
            string[] title = ["┌" + new string('─', 70) + "┐", "│   W H I L E   Y O U   W E R E   O U T" + new string(' ', 32) + "│",
                "│   s e r v e r   c o n s o l e" + new string(' ', 40) + "│", "└" + new string('─', 70) + "┘"];
            for (int i = 0; i < title.Length; i++) Lines.Writer.TryWrite($"  {(i is 1 ? Bright : i is 2 ? Dim : Green)}{title[i]}{EndOfLine}\n");
            Lines.Writer.TryWrite(EndOfLine + "\n");
        }
        Writer.Start();
    }

    /// <summary>Writes what's still waiting and gives the window its own colors back.</summary>
    public static void Close()
    {
        Lines.Writer.TryComplete();
        if (Writer.IsAlive) Writer.Join(2000);
        if (Color) Console.Out.Write(Screen.Stop() + Reset + "\n");
        Log?.Dispose();
    }

    /// <summary>One line. The text can hold anything a player sent: it can't change the window's colors or move its cursor.</summary>
    public static void Say(string tag, string text, Shade shade = Shade.Normal)
    {
        if (!Full && tag is not ("SYS" or "WARN" or "ERROR")) return;
        string time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
        text = Clean(text);
        Remember(time, tag, text, shade);
        if (tag is "SYS" or "WARN" or "ERROR") Log?.Write($"{time} | {tag,-5} | {text}");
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

    public static string Name(Account who) => Full ? $"{who.Name}#{who.Id}" : "somebody";

    public static string Size(long bytes) => bytes < 1000 ? $"{bytes} B" : bytes < 1_000_000 ? $"{bytes / 1000.0:0.0} kB" : $"{bytes / 1_000_000.0:0.0} MB";

    public static string Short(string text, int length) => text.Length <= length ? text : text[..(length - 1)] + "…";

    /// <summary>Where a request came from. Everything from outside arrives through the tunnel, which says who sent it.</summary>
    public static string From(HttpContext context)
    {
        if (!Full) return "somewhere";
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
            Interlocked.Increment(ref _asked);
            // Without names, a request that broke the server still gets a line, with nothing in it about who sent it.
            if (!Full && status >= 500) Say("ERROR", $"{context.Request.Method} {Short((context.Request.Path.Value ?? "").Split('/').ElementAtOrDefault(1) ?? "", 20)} failed with {status}", Shade.Fail);
            else if (Full && (!context.Items.ContainsKey(NoLine) || status >= 400))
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
                if (level >= LogLevel.Error) Reports.Own(formatter(state, null), exception);
                foreach (string line in (exception?.ToString() ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries).Take(14)) Say(tag, "  " + line.TrimEnd(), shade);
            }
        }
    }

    static void Write()
    {
        var batch = new StringBuilder();
        var more = Lines.Reader.WaitToReadAsync().AsTask();
        while (true)
        {
            batch.Clear();
            try
            {
                if (Color && !more.Wait(Screen.Pause))
                {
                    Screen.Draw(batch);
                    if (batch.Length > 0) Console.Out.Write(batch.ToString());
                    continue;
                }
                if (!more.GetAwaiter().GetResult()) return;
                while (batch.Length < 32_000 && Lines.Reader.TryRead(out string? line))
                    if (Color) Screen.Add(batch, line);
                    else batch.Append(line);
                more = Lines.Reader.WaitToReadAsync().AsTask();
                if (Color) Screen.Draw(batch);
                Console.Out.Write(batch.ToString());
            }
            catch (IOException)
            {
                // The window's gone. The server carries on without one.
            }
        }
    }

    /// <summary>
    /// The window, with letters falling along the top of it for as long as the server's up, and the log under them.
    /// Pinning the top in place would be simpler, but then Windows Terminal forgets every line that scrolls up to
    /// it. So the whole window scrolls, and just before it does, the log's oldest line is written over the top row.
    /// That's the one that goes off the top, where it can be scrolled back to, and the rain is drawn again.
    /// </summary>
    static class Screen
    {
        public const int Pause = 70; // milliseconds between frames
        const int RainRows = 8, LeastLog = 10, Kept = 120;

        // Windows Terminal can draw the katakana. The older console window shows boxes for them.
        static readonly string Glyphs = (Environment.GetEnvironmentVariable("WT_SESSION") != null ? "ｦｱｳｴｵｶｷｹｺｻｼｽｾｿﾀﾂﾃﾅﾆﾇﾈﾊﾋﾎﾏﾐﾑﾒﾓﾔﾕﾗﾘﾜ" : "ABCDEF") + "0123456789:.=*+-<>|";
        static readonly Random Dice = new();
        static int _width = -1, _height;
        static long _last;
        static bool _wet; // the rain has to be drawn again, whatever the time
        static float[] _heads = [], _speeds = [];
        static int[] _tails = [];
        static char[,] _letters = new char[0, 0];
        static readonly Queue<string> _shown = new(), _recent = new(); // rows of the log on screen, and whole lines in case it changes size

        static bool Raining => _height >= RainRows + LeastLog && _width >= 40;
        static int LogRows => _height - RainRows;

        /// <summary>Puts one line of the log at the bottom.</summary>
        public static void Add(StringBuilder into, string line)
        {
            _recent.Enqueue(line);
            if (_recent.Count > Kept) _recent.Dequeue();
            if (Fit(into)) return; // which wrote all the recent ones, this one too
            if (Raining) Place(into, line);
            else into.Append(line);
        }

        static void Place(StringBuilder into, string line)
        {
            foreach (string row in Wrap(line))
            {
                if (_shown.Count == LogRows)
                {
                    into.Append("\e[1;1H").Append(_shown.Dequeue()).Append(EndOfLine).Append($"\e[{_height};1H\n");
                    _wet = true;
                }
                _shown.Enqueue(row);
                into.Append($"\e[{RainRows + _shown.Count};1H").Append(row).Append(EndOfLine);
            }
        }

        /// <summary>Cuts a line into rows as wide as the window, each starting in the color the last one ended in.</summary>
        static List<string> Wrap(string line)
        {
            var rows = new List<string>();
            var row = new StringBuilder();
            string ink = "";
            int at = 0;
            for (int i = 0; i < line.Length; i++)
            {
                if (line[i] == '\n') break;
                if (line[i] == '\e')
                {
                    int end = i + 2;
                    while (end < line.Length && !char.IsAsciiLetter(line[end])) end++;
                    string code = line[i..Math.Min(end + 1, line.Length)];
                    if (code.EndsWith('m')) row.Append(ink = code);
                    i = end;
                    continue;
                }
                int wide = char.IsLowSurrogate(line[i]) ? 0 : line[i] is >= '\u1100' and < '\u1160' or >= '\u2E80' and < '\uFF61' ? 2 : 1;
                if (at + wide > _width)
                {
                    rows.Add(row.ToString());
                    row.Clear().Append(ink);
                    at = 0;
                }
                row.Append(line[i]);
                at += wide;
            }
            rows.Add(row.ToString());
            return rows;
        }

        /// <summary>Starts the window over if it has changed size. False if it hasn't.</summary>
        static bool Fit(StringBuilder into)
        {
            int width = 0, height = 0; // with no window, there's only something that can take the colors
            try
            {
                (width, height) = (Console.WindowWidth, Console.WindowHeight);
            }
            catch (IOException)
            {
            }
            if ((width, height) == (_width, _height)) return false;
            (_width, _height) = (width, height);
            _shown.Clear();
            if (!Raining)
            {
                into.Append("\e[?7h\e[?25h").Append(Black);
                if (height > 0) into.Append("\e[H\e[J");
                foreach (string line in _recent) into.Append(line);
                return true;
            }
            (_heads, _speeds, _tails, _letters) = (new float[width], new float[width], new int[width], new char[width, RainRows]);
            for (int c = 0; c < width; c++)
            {
                (_heads[c], _speeds[c], _tails[c]) = (Dice.Next(-RainRows * 2, RainRows), 0.25f + Dice.NextSingle() * 0.6f, Dice.Next(2, RainRows));
                for (int row = 0; row < RainRows; row++) _letters[c, row] = Glyphs[Dice.Next(Glyphs.Length)];
            }
            into.Append("\e[?25l\e[?7l").Append(Black).Append("\e[H\e[J"); // no cursor, and nothing wraps but what's wrapped here
            // Only as much as fits, because the rest has already gone by.
            foreach (string row in _recent.SelectMany(Wrap).TakeLast(LogRows))
            {
                _shown.Enqueue(row);
                into.Append($"\e[{RainRows + _shown.Count};1H").Append(row).Append(EndOfLine);
            }
            _wet = true;
            return true;
        }

        /// <summary>The next moment of rain, if it's time for one.</summary>
        public static void Draw(StringBuilder into)
        {
            bool due = _last == 0 || Stopwatch.GetElapsedTime(_last).TotalMilliseconds >= Pause * 0.8;
            if (!due && !_wet || !_wet && ScrolledBack()) return; // drawing would pull someone who's reading old lines back down
            Fit(into);
            _wet = false;
            if (!Raining) return;
            for (int row = 0; row < RainRows; row++)
            {
                into.Append($"\e[{row + 1};1H");
                string ink = "";
                // Every other column, so it reads as rain and not as a wall.
                for (int c = 0; c < _width; c++)
                {
                    int behind = (int)MathF.Floor(_heads[c]) - row;
                    if (c % 2 == 1 || behind < 0 || behind > _tails[c])
                    {
                        into.Append(' ');
                        continue;
                    }
                    if (behind == 0 || Dice.Next(40) == 0) _letters[c, row] = Glyphs[Dice.Next(Glyphs.Length)];
                    string color = behind == 0 ? Bright : behind == 1 ? Green : behind * 2 <= _tails[c] ? Dim : Dark;
                    if (color != ink) into.Append(ink = color);
                    into.Append(_letters[c, row]);
                }
            }
            into.Append($"\e[{_height};1H");
            // All at once, for windows that can, so the scrolling underneath never shows.
            into.Insert(0, "\e[?2026h").Append("\e[?2026l");
            if (!due) return;
            _last = Stopwatch.GetTimestamp();
            for (int c = 0; c < _width; c++)
            {
                _heads[c] += _speeds[c];
                if (_heads[c] - _tails[c] > RainRows) (_heads[c], _tails[c]) = (Dice.Next(-RainRows, 0), Dice.Next(2, RainRows));
            }
        }

        /// <summary>Puts the cursor back, under everything.</summary>
        public static string Stop() => Raining ? $"\e[?7h\e[?25h\e[{_height};1H\n" : "";

        static bool ScrolledBack() => OperatingSystem.IsWindows() && GetConsoleScreenBufferInfo(GetStdHandle(-11), out var now) && now.CursorY > now.Bottom;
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

    [StructLayout(LayoutKind.Sequential)]
    struct BufferInfo
    {
        public short Width, Height, CursorX, CursorY, Colors, Left, Top, Right, Bottom, MostWidth, MostHeight;
    }

    [DllImport("kernel32.dll")] static extern bool GetConsoleScreenBufferInfo(nint handle, out BufferInfo info);
    [DllImport("kernel32.dll")] static extern nint GetStdHandle(int which);
    [DllImport("kernel32.dll")] static extern bool GetConsoleMode(nint handle, out uint mode);
    [DllImport("kernel32.dll")] static extern bool SetConsoleMode(nint handle, uint mode);
}
