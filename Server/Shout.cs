using System.Text;

namespace WhileYouWereOut.Server;

/// <summary>
/// A message from whoever runs the server to everybody playing, in huge letters across their screens. Like the countdown in
/// Closing, it goes out with every reply for as long as it's up. Type it into the server's window and press Enter (the
/// window's title shows what's typed so far), use the megaphone on the admin page, or run.ps1 -Say "...".
/// </summary>
public sealed class Shout(TimeProvider clock)
{
    public const string Header = "X-WYWO-Say";
    public const int Longest = 140, MostSeconds = 120, UsualSeconds = 10;

    readonly object _gate = new();
    string? _text;
    DateTimeOffset _until;
    int _number;

    /// <summary>Puts it up for everybody. Empty takes down what's up.</summary>
    public void Say(string text, int seconds = UsualSeconds)
    {
        text = new string(text.Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (text.Length > Longest) text = text[..Longest];
        lock (_gate)
        {
            _text = text.Length == 0 ? null : text;
            _until = clock.GetUtcNow().AddSeconds(Math.Clamp(seconds, 1, MostSeconds));
            _number++;
        }
        Terminal.Say("SYS", _text == null ? "said        taken down" : $"said        \"{text}\" to everybody, for {Math.Clamp(seconds, 1, MostSeconds)} seconds", Shade.Loud);
    }

    /// <summary>What every reply carries while it's up: which message it is, the seconds left, and the words. Headers can only
    /// hold plain letters, so the words are in base64.</summary>
    public string? Said()
    {
        lock (_gate)
        {
            if (_text == null) return null;
            double left = (_until - clock.GetUtcNow()).TotalSeconds;
            if (left <= 0) return null;
            return $"{_number};{(int)Math.Ceiling(left)};{Convert.ToBase64String(Encoding.UTF8.GetBytes(_text))}";
        }
    }

    /// <summary>What's up right now and the seconds it has left, for the admin page. Null if nothing is.</summary>
    public (string text, int left)? Up()
    {
        lock (_gate)
        {
            double left = (_until - clock.GetUtcNow()).TotalSeconds;
            return _text == null || left <= 0 ? null : (_text, (int)Math.Ceiling(left));
        }
    }

    public Task Watch(HttpContext context, Func<Task> next)
    {
        if (Said() is { } said) context.Response.Headers[Header] = said;
        return next();
    }

    /// <summary>Listens to the server's own window: what's typed there goes to everybody on Enter. Esc starts over.</summary>
    public void Listen(CancellationToken stopping)
    {
        try
        {
            if (Console.IsInputRedirected) return;
            _ = Console.KeyAvailable; // throws when there's no window to type in
        }
        catch (InvalidOperationException)
        {
            return;
        }
        catch (IOException)
        {
            return;
        }
        string title = OperatingSystem.IsWindows() ? Console.Title : "";
        _ = Task.Run(async () =>
        {
            var typed = new StringBuilder();
            void Show() => Console.Title = typed.Length == 0 ? title : $"SAY TO EVERYBODY: {typed}_   (Enter sends, Esc clears)";
            while (!stopping.IsCancellationRequested)
            {
                try
                {
                    if (!Console.KeyAvailable)
                    {
                        await Task.Delay(50, stopping);
                        continue;
                    }
                    var key = Console.ReadKey(intercept: true);
                    if (key.Key == ConsoleKey.Enter)
                    {
                        if (typed.Length > 0) Say(typed.ToString());
                        typed.Clear();
                    }
                    else if (key.Key == ConsoleKey.Escape) typed.Clear();
                    else if (key.Key == ConsoleKey.Backspace) { if (typed.Length > 0) typed.Length--; }
                    else if (!char.IsControl(key.KeyChar) && typed.Length < Longest) typed.Append(key.KeyChar);
                    Show();
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception e) when (e is InvalidOperationException or IOException)
                {
                    return; // the window went away
                }
            }
        }, stopping);
    }
}
