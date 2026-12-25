using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net.Http;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// How well the game and the server are getting through to each other, from timing whatever the game was asking for anyway. It goes by the
    /// last ten seconds. There's no Unity in it, so the tests can have it too.
    /// </summary>
    public sealed class Connection
    {
        public enum Grade { Unknown, Good, Fair, Poor }

        const string TookHeader = "X-WYWO-Took"; // from Server/Timing.cs
        const double Remembers = 10, Hung = 3; // seconds
        const int Enough = 5;
        const long Small = 20_000; // bytes. Anything bigger is mostly timing the download

        struct Sample
        {
            public double At, Ping, Server; // Server is negative if it didn't say
            public bool Lost, Timed;
        }

        /// <summary>One thing asked of the server. It counts for nothing if it's never answered or lost.</summary>
        public sealed class Asked
        {
            internal double At;
        }

        readonly object _gate = new object();
        readonly Queue<Sample> _samples = new Queue<Sample>();
        readonly HashSet<Asked> _waiting = new HashSet<Asked>();
        readonly Func<double> _clock;
        bool _met;
        double _heardAt; // the last answer
        double? _failingSince; // the first thing that got none since then

        /// <param name="clock">The time in seconds. Only the tests have their own.</param>
        public Connection(Func<double> clock = null) => _clock = clock ?? (() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);

        public Asked Ask()
        {
            var asked = new Asked { At = _clock() };
            lock (_gate) _waiting.Add(asked);
            return asked;
        }

        public void Heard(Asked asked, HttpResponseMessage reply)
        {
            double? server = reply.Headers.TryGetValues(TookHeader, out var said) &&
                double.TryParse(said.FirstOrDefault(), NumberStyles.Float, CultureInfo.InvariantCulture, out double took) && took >= 0 ? took : (double?)null;
            if (ServerError.IsTunnel((int)reply.StatusCode)) Lose(asked);
            else Hear(asked, server, reply.Content?.Headers.ContentLength is not { } size || size <= Small);
        }

        /// <param name="server">How long the server says it took, in thousandths of a second.</param>
        /// <param name="timed">False for something so big that how long it took says nothing about the connection.</param>
        public void Hear(Asked asked, double? server, bool timed = true)
        {
            double now = _clock(), all = (now - asked.At) * 1000;
            // The first one's mostly finding the server and shaking hands with it.
            Add(asked, new Sample { At = now, Ping = Math.Max(0, all - (server ?? 0)), Server = server ?? -1, Timed = timed && _met });
            _met = true;
            lock (_gate) (_heardAt, _failingSince) = (now, null);
        }

        /// <summary>No answer came.</summary>
        public void Lose(Asked asked)
        {
            lock (_gate) _failingSince ??= Math.Max(asked.At, _heardAt);
            Add(asked, new Sample { At = _clock(), Lost = true, Server = -1 });
        }

        /// <summary>
        /// How long the server's been gone, in seconds, or 0 if it isn't. It's counted from the first thing it didn't answer, and one answer to
        /// anything ends it. Something that's only slow doesn't count, as long as other things are getting through.
        /// </summary>
        public double Gone
        {
            get
            {
                lock (_gate)
                {
                    double now = _clock();
                    double? since = _failingSince;
                    foreach (var asked in _waiting)
                        if (now - asked.At > Hung && Math.Max(asked.At, _heardAt) is var from && now - from > Hung && (since == null || from < since)) since = from;
                    return since is { } began ? now - began : 0;
                }
            }
        }

        void Add(Asked asked, Sample sample)
        {
            lock (_gate)
            {
                if (_waiting.Remove(asked)) _samples.Enqueue(sample);
                Forget();
            }
        }

        void Forget()
        {
            double now = _clock();
            while (_samples.Count > 0 && now - _samples.Peek().At > Remembers) _samples.Dequeue();
        }

        /// <summary>How long since anything was asked or answered, in seconds.</summary>
        public double Quiet
        {
            get
            {
                lock (_gate) return _waiting.Count > 0 ? 0 : _samples.Count == 0 ? double.MaxValue : _clock() - _samples.Last().At;
            }
        }

        /// <summary>How it's going. The times are in thousandths of a second, and null if there's nothing to go by.</summary>
        public readonly struct Reading
        {
            public readonly double? Ping, Server;
            public readonly Grade PingGrade, Strength, ServerGrade;

            /// <summary>There's enough to go by to worry somebody with it.</summary>
            public readonly bool Sure;

            internal Reading(double? ping, double? server, Grade pingGrade, Grade strength, Grade serverGrade, bool sure) =>
                (Ping, Server, PingGrade, Strength, ServerGrade, Sure) = (ping, server, pingGrade, strength, serverGrade, sure);
        }

        public Reading Read()
        {
            lock (_gate)
            {
                Forget();
                double now = _clock();
                var pings = _samples.Where(s => s.Timed).Select(s => s.Ping).OrderBy(p => p).ToList();
                var servers = _samples.Where(s => s.Server >= 0).Select(s => s.Server).OrderBy(p => p).ToList();
                int hung = _waiting.Count(w => now - w.At > Hung), lost = _samples.Count(s => s.Lost) + hung, all = _samples.Count + hung;
                double? ping = At(pings, 0.5), server = At(servers, 0.5);
                var pingGrade = Judge(ping, 100, 250);
                // How far it jumps about matters as much as how long it is, and something that never arrived matters more than either.
                var steady = pings.Count < 4 ? Grade.Unknown : Judge(At(pings, 0.9) - At(pings, 0.1), 80, 200);
                var arrives = all == 0 ? Grade.Unknown : Judge(100.0 * lost / all, 1, 10);
                var strength = new[] { pingGrade, steady, arrives }.Max();
                return new Reading(ping, server, pingGrade, strength, Judge(server, 50, 200), hung > 0 || all >= Enough);
            }
        }

        static double? At(List<double> sorted, double share) => sorted.Count == 0 ? (double?)null : sorted[(int)Math.Round((sorted.Count - 1) * share)];

        static Grade Judge(double? value, double good, double fair) => value is not { } v ? Grade.Unknown : v <= good ? Grade.Good : v <= fair ? Grade.Fair : Grade.Poor;
    }
}
