using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Tells us when the game breaks, so nobody has to write in. It sends what went wrong, where in the code, which version,
    /// and what sort of PC it is. Never who you are: anything that could say so is taken out first. They go to the server the
    /// game came with, and never to anybody else's. Each one's written down before it's sent, so one that can't be sent now goes
    /// next time. A crash takes the game with it, so that's noticed the next time it starts. Settings can turn it off.
    /// </summary>
    [NoAutoStaticsCleanup] // cleared in Start
    public static class CrashReports
    {
        const int MostAtOnce = 10, MostWaiting = 20, LinesKept = 14;

        static readonly object Changing = new object();
        static readonly Queue<string> Said = new Queue<string>();
        static readonly HashSet<string> Seen = new HashSet<string>();
        static string _folder, _running, _version, _machine, _server, _doing = "Starting";
        static bool _on;
        static int _sending;

        /// <summary>Where they are in the game, in a word or two. It goes in the report.</summary>
        public static string Doing
        {
            set
            {
                if (!_on || value == _doing) return;
                _doing = value;
                Mark();
            }
        }

        /// <summary>The same things, for a report somebody's writing themselves. There's no log if they've turned crash reports off.</summary>
        public static (string doing, string machine, string log) Now
        {
            get
            {
                lock (Changing) return (_doing, _machine ??= Machine, Rules.Scrub.Clean(string.Join("\n", Said)));
            }
        }

        static string Machine => $"{SystemInfo.operatingSystem}, {SystemInfo.processorType}, {SystemInfo.systemMemorySize} MB, " +
            $"{SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsMemorySize} MB, {SystemInfo.graphicsDeviceType}";

        public static bool IsOff => Settings.Get("reports") == "no";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Begin()
        {
            // A test run with no window has nothing to draw on, and says so over and over.
            if (Application.isEditor || Application.isBatchMode && Environment.GetEnvironmentVariable("WYWO_SERVER") == null) return;
            Start(Online.Server, Servers.Folder, Application.version);
            if (!_on) return;
            Application.logMessageReceivedThreaded += Hear;
            Application.quitting += Stop;
        }

        static void Start(string server, string place, string version)
        {
            Said.Clear();
            Seen.Clear();
            (_server, _version, _doing, _sending) = (server, version, "Starting", 0);
            (_folder, _running) = (Path.Combine(place, "reports"), Path.Combine(place, "running.txt"));
            _machine = Machine;
            _on = !IsOff;
            if (!_on)
            {
                ThrowAway();
                return;
            }
            try
            {
                LookBack(Path.Combine(place, "Player-prev.log"));
            }
            catch (Exception e) when (IsDiskTrouble(e))
            {
            }
            Mark();
            Send();
        }

        /// <summary>From the settings. Off is from now on, and anything still waiting is thrown away. On is from the next start.</summary>
        public static void Allow(bool on)
        {
            Settings.Set("reports", on ? null : "no");
            if (on || _folder == null) return;
            _on = false;
            ThrowAway();
        }

        static void ThrowAway()
        {
            try
            {
                File.Delete(_running);
                if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
            }
            catch (Exception e) when (IsDiskTrouble(e))
            {
            }
        }

        static bool IsDiskTrouble(Exception e) => e is IOException || e is UnauthorizedAccessException;

        /// <summary>The note that says the game's open. It's thrown away on the way out, so if it's there next time, there was no way out.</summary>
        static void Mark()
        {
            try
            {
                File.WriteAllText(_running, $"{Process.GetCurrentProcess().Id}\n{_version}\n{_doing}");
            }
            catch (Exception e) when (IsDiskTrouble(e))
            {
            }
        }

        static void Stop()
        {
            _on = false;
            try
            {
                File.Delete(_running);
            }
            catch (Exception e) when (IsDiskTrouble(e))
            {
            }
        }

        /// <summary>Whether the game got to finish last time, and if not, what its log says.</summary>
        static void LookBack(string log)
        {
            if (!File.Exists(_running)) return;
            var note = File.ReadAllLines(_running);
            if (note.Length < 3 || !int.TryParse(note[0], out int id) || IsOpen(id)) return;
            var lines = Array.Empty<string>();
            if (File.Exists(log))
                using (var reader = new StreamReader(new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)))
                    lines = reader.ReadToEnd().Replace("\r", "").Split('\n').Where(l => l.Trim().Length > 0).ToArray();
            int crash = Array.FindIndex(lines, l => l.Contains("Crash!!!") || l.Contains("OUTPUTTING STACK TRACE") || l.Contains("Got a SIG") || l.Contains("Native Crash Reporting") || l.Contains("Could not allocate memory"));
            int stack = crash < 0 ? -1 : Array.FindIndex(lines, crash, l => l.TrimStart().StartsWith("0x"));
            string where = crash < 0 ? "" : string.Join("\n", lines.Skip(stack < 0 ? crash : stack).Take(60));
            // A plain stop could be a freeze they gave up on, or a PC that was switched off.
            Write(note[1], crash < 0 ? "The game stopped without closing" : "The game crashed", where, note[2],
                string.Join("\n", lines.Skip(Math.Max(0, crash < 0 ? lines.Length - 25 : crash - 20)).Take(25)));
        }

        static bool IsOpen(int id)
        {
            try
            {
                using var mine = Process.GetCurrentProcess();
                using var other = Process.GetProcessById(id);
                return id != mine.Id && other.ProcessName == mine.ProcessName && !other.HasExited;
            }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException || e is System.ComponentModel.Win32Exception)
            {
                return false;
            }
        }

        /// <summary>Everything the game logs, from whichever thread. Only errors are worth a report. The rest is there to say what led up to one.</summary>
        static void Hear(string text, string stack, LogType type)
        {
            string first = text.Split('\n')[0].Trim(), log;
            lock (Changing)
            {
                if (!_on) return;
                log = string.Join("\n", Said);
                Said.Enqueue($"{type}: {(first.Length > 200 ? first.Substring(0, 200) : first)}");
                if (Said.Count > LinesKept) Said.Dequeue();
                if (type == LogType.Log || type == LogType.Warning || Seen.Count >= MostAtOnce) return;
                // Something that goes wrong every frame is still one thing.
                if (!Seen.Add(string.Concat(first.Where(c => !char.IsDigit(c))) + (stack ?? "").Split('\n')[0])) return;
            }
            Write(_version, first.Length > 0 ? first : "An error with nothing to say", string.IsNullOrEmpty(stack) ? text : stack, _doing, log);
            Send();
        }

        static void Write(string version, string what, string where, string doing, string log)
        {
            try
            {
                Directory.CreateDirectory(_folder);
                if (Directory.GetFiles(_folder, "*.json").Length >= MostWaiting) return;
                string Some(string text, int most) => Rules.Scrub.Clean(text.Length > most ? text.Substring(0, most) : text);
                string file = Path.Combine(_folder, Guid.NewGuid().ToString("N"));
                File.WriteAllText(file + ".new", JsonUtility.ToJson(new Report
                {
                    version = version, what = Some(what, 400), where = Some(where, 10000), doing = doing, machine = _machine, log = Some(log, 10000),
                }));
                File.Move(file + ".new", file + ".json");
            }
            catch (Exception e) when (IsDiskTrouble(e))
            {
            }
        }

        /// <summary>Sends whatever's waiting, in the background. Nobody's told if it can't. It goes next time.</summary>
        static void Send()
        {
            if (Interlocked.Exchange(ref _sending, 1) == 1) return;
            Task.Run(async () =>
            {
                try
                {
                    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                    while (_on && Directory.Exists(_folder) && Directory.GetFiles(_folder, "*.json").FirstOrDefault() is string file)
                    {
                        using var reply = await http.PostAsync(_server + "/report", new StringContent(File.ReadAllText(file), Encoding.UTF8, "application/json"));
                        // One that's been turned down would be again. Anything else might only be for now.
                        if (!reply.IsSuccessStatusCode && reply.StatusCode != HttpStatusCode.BadRequest) return;
                        File.Delete(file);
                    }
                }
                catch (Exception e) when (Online.Unreachable(e) || IsDiskTrouble(e) || e is UriFormatException || e is InvalidOperationException)
                {
                }
                finally
                {
                    _sending = 0;
                }
            });
        }

        [Serializable]
        sealed class Report
        {
            public string from = "game", version, what, where, doing, machine, log;
        }
    }
}
