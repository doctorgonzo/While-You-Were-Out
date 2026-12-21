using System.Diagnostics;
using System.Globalization;

namespace WhileYouWereOut.Server;

/// <summary>Every reply says how long the server took over it, in thousandths of a second, so a game can tell a slow server from a slow connection.</summary>
public static class Timing
{
    public const string Header = "X-WYWO-Took";

    public static Task Watch(HttpContext context, Func<Task> next)
    {
        long began = Stopwatch.GetTimestamp();
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[Header] = Stopwatch.GetElapsedTime(began).TotalMilliseconds.ToString("0.0", CultureInfo.InvariantCulture);
            return Task.CompletedTask;
        });
        return next();
    }
}
