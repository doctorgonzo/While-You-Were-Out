namespace WhileYouWereOut.Server;

/// <summary>
/// Stopping or restarting the server with a warning. Once it's asked to, every reply carries how many seconds are left,
/// the game shows that in huge letters, and when the time's up the server stops. run.ps1 asks for it before -Stop,
/// -Restart and -Restore. How long it waits is closeDelay in the settings, 15 seconds unless it says otherwise.
/// </summary>
public sealed class Closing(Action stop, TimeProvider clock, int delay)
{
    public const string Header = "X-WYWO-Closing";
    public const int Longest = 600;

    readonly object _gate = new();
    CancellationTokenSource? _counting;
    DateTimeOffset _at;
    bool _restart;

    /// <summary>How long it waits when it isn't told.</summary>
    public int Delay { get; } = Math.Clamp(delay, 0, Longest);

    public static int DelayFrom(IConfiguration settings) => int.TryParse(settings["closeDelay"], out int seconds) ? seconds : 15;

    /// <summary>Starts counting down, or starts again from the top if it already was.</summary>
    public void Begin(int? seconds, bool restart)
    {
        int wait = Math.Clamp(seconds ?? Delay, 0, Longest);
        CancellationToken token;
        lock (_gate)
        {
            _counting?.Cancel();
            _counting = new CancellationTokenSource();
            token = _counting.Token;
            _at = clock.GetUtcNow().AddSeconds(wait);
            _restart = restart;
        }
        Terminal.Say("SYS", $"{(restart ? "restarting" : "stopping")}  in {wait} seconds. Players see a countdown", Shade.Loud);
        _ = Task.Delay(TimeSpan.FromSeconds(wait), clock, token).ContinueWith(done =>
        {
            if (done.IsCanceled) return;
            Terminal.Say("SYS", restart ? "restarting  now" : "stopping    now", Shade.Loud);
            stop();
        }, TaskScheduler.Default);
    }

    /// <summary>Calls it off. False if there was nothing to call off.</summary>
    public bool Cancel()
    {
        lock (_gate)
        {
            if (_counting == null) return false;
            _counting.Cancel();
            _counting = null;
        }
        Terminal.Say("SYS", "closing     called off", Shade.Loud);
        return true;
    }

    /// <summary>What every reply carries while it's counting: the seconds left, and whether it's coming back.</summary>
    public string? Said()
    {
        lock (_gate)
        {
            if (_counting == null) return null;
            int left = Math.Max(0, (int)Math.Ceiling((_at - clock.GetUtcNow()).TotalSeconds));
            return $"{left};{(_restart ? "restart" : "stop")}";
        }
    }

    public Task Watch(HttpContext context, Func<Task> next)
    {
        if (Said() is { } said) context.Response.Headers[Header] = said;
        return next();
    }
}
