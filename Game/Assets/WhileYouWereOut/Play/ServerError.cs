using System;
using System.Net;
using System.Net.Http;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The server answered, and something was wrong at its end or it's being asked too much. It's still an HttpRequestException, so
    /// whatever copes with no answer at all copes with this too. What to say and how long to leave it are different.
    /// </summary>
    public sealed class ServerError : HttpRequestException
    {
        const int FirstWait = 4, LongestWait = 60; // seconds

        public int Status { get; }

        /// <summary>How long it asked to be left alone, or null if it didn't say.</summary>
        public TimeSpan? RetryAfter { get; }

        public ServerError(int status, TimeSpan? retryAfter = null) : base("The server answered " + status) => (Status, RetryAfter) = (status, retryAfter);

        /// <summary>That isn't the server talking. It's the tunnel in front of it, saying there's nobody behind it.</summary>
        public static bool IsTunnel(int status) => status == 502 || status == 504 || status >= 520 && status <= 530;

        /// <summary>It's down, or too busy, and might be fine in a minute. It says nothing about what's at that address.</summary>
        public static bool IsPassing(int status) => status == 429 || status >= 500;

        /// <summary>Throws unless the server did what it was asked.</summary>
        public static void Check(HttpResponseMessage reply)
        {
            if (reply.IsSuccessStatusCode) return;
            int status = (int)reply.StatusCode;
            if (IsTunnel(status)) throw new HttpRequestException("Nothing behind the tunnel: " + status);
            var after = reply.Headers.RetryAfter;
            throw new ServerError(status, after?.Delta ?? (after?.Date is { } date ? date - DateTimeOffset.UtcNow : (TimeSpan?)null));
        }

        /// <summary>What went wrong, for the player.</summary>
        public string Explanation => Status == 429 ? "The server's asking you to slow down. Try again in a moment."
            : Status == (int)HttpStatusCode.ServiceUnavailable ? "The server's full right now. Try again in a minute."
            : Status >= 500 ? "The server's having trouble. Try again in a minute."
            : "The server couldn't do that.";

        /// <summary>
        /// How long to wait before sending something again, after this many failures in a row. As long as it asked for, and otherwise longer each
        /// time, so a server that's struggling isn't made worse. With no answer at all it's always the same, so it's quick once it's back.
        /// </summary>
        public static TimeSpan Wait(Exception e, int failures)
        {
            double seconds = FirstWait;
            if (e is ServerError error) seconds = error.RetryAfter?.TotalSeconds ?? FirstWait * Math.Pow(2, Math.Max(0, Math.Min(failures, 10) - 1));
            return TimeSpan.FromSeconds(Math.Max(1, Math.Min(LongestWait, seconds)));
        }
    }
}
