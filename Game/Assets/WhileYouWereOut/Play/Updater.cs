using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Gets newer versions of the game from the server it plays on. It downloads what's new in it, checks it, and
    /// leaves a small script to swap it in once this one has closed. Only a Windows build can do it.
    /// Whoever runs the server can't slip in a program of their own: a version has to carry our signature, for
    /// exactly the file that arrives, or the game won't touch it.
    /// </summary>
    public sealed class Updater : IDisposable
    {
        const string Exe = "While You Were Out.exe", Data = "While You Were Out_Data";

        readonly HttpClient _http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        readonly CancellationTokenSource _closing = new CancellationTokenSource();
        readonly string _server;
        Latest _latest;

        public Updater(string server) => _server = server;

        public string NewVersion => _latest?.version;

        /// <summary>0 to 1 while downloading.</summary>
        public float Progress { get; private set; }

        /// <summary>Something that stopped an update, in words for the player.</summary>
        public sealed class Failed : Exception
        {
            public Failed(string why) : base(why) { }
        }

        public static bool Possible => Application.platform == RuntimePlatform.WindowsPlayer;

        public void Dispose()
        {
            _closing.Cancel();
            _http.Dispose();
        }

        /// <summary>True if the server has a newer game than this one. Any trouble finding out counts as no.</summary>
        public async Task<bool> Check()
        {
            try
            {
                using var slow = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
                slow.CancelAfter(8000);
                using var reply = await _http.GetAsync(_server + "/update", slow.Token);
                if (!reply.IsSuccessStatusCode) return false;
                var latest = JsonUtility.FromJson<Latest>(await reply.Content.ReadAsStringAsync());
                if (latest?.version == null || latest.sha256 == null || !Regex.IsMatch(latest.sha256, @"\A[0-9a-f]{64}\z") || latest.size <= 0 || latest.size > 1L << 31) return false;
                if (!Regex.IsMatch(latest.version, @"\A\d{1,4}(\.\d{1,4}){1,3}\z") || !Version.TryParse(Application.version, out var mine)) return false;
                if (!Rules.Signed.IsOurs(latest.version, latest.sha256, latest.size, latest.signature)) return false;
                _latest = latest;
                return Version.Parse(latest.version) > mine;
            }
            catch (Exception e) when (Online.Unreachable(e) || e is ArgumentException)
            {
                return false;
            }
        }

        /// <summary>Downloads the new game and gets it ready. Once this is done, quit, and the new one starts by itself.</summary>
        public async Task Install()
        {
            string game = Path.GetDirectoryName(Application.dataPath), work = Path.Combine(Path.GetTempPath(), "WhileYouWereOutUpdate");
            // Only ever touch a folder that's really the game's.
            if (!File.Exists(Path.Combine(game, Exe)) || Path.GetFileName(Application.dataPath) != Data) throw new Failed("The game's files have been renamed, so it can't update itself.");
            int me = Process.GetCurrentProcess().Id;
            try
            {
                string probe = Path.Combine(game, "update-check.tmp");
                File.WriteAllText(probe, "");
                File.Delete(probe);

                if (Directory.Exists(work)) Directory.Delete(work, true);
                Directory.CreateDirectory(work);
                string zip = Path.Combine(work, "game.zip");
                string fresh = Path.Combine(work, "new");
                // Off the main thread: there, every little piece waits for the next frame, and a 15-second download takes over four minutes.
                await Task.Run(async () =>
                {
                    if (await Patch(game, fresh)) return;
                    if (Directory.Exists(fresh)) Directory.Delete(fresh, true);
                    Progress = 0;
                    await Download(zip);
                    Unpack(zip, fresh);
                });
                File.WriteAllText(Path.Combine(work, "update.cmd"), Script);
                Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                    $"/c \"\"{Path.Combine(work, "update.cmd")}\" \"{Path.Combine(work, "new")}\" \"{game}\" {me} \"{(Application.isBatchMode ? "-batchmode -nographics" : "")}\"\"")
                { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = work });
            }
            catch (UnauthorizedAccessException)
            {
                throw new Failed("Windows won't let the game change this folder. Move it to your desktop and try again.");
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException)
            {
                throw new Failed("The update didn't work: " + e.Message);
            }
        }

        /// <summary>Fetches only what's changed. False if that can't be done, because the server has no list of what's in the new version, or something didn't match.</summary>
        async Task<bool> Patch(string game, string folder)
        {
            string at = $"{_server}/update/{_latest.version}";
            using var reply = await _http.GetAsync(at + "/files", _closing.Token);
            if (!reply.IsSuccessStatusCode || !(Rules.FileList.Read(await reply.Content.ReadAsStringAsync(), _latest.version) is { } list)) return false;
            try
            {
                await Patcher.Build(_http, at, list, game, folder, p => Progress = p, _closing.Token);
            }
            catch (InvalidDataException)
            {
                return false;
            }
            CheckIsGame(folder);
            return true;
        }

        async Task Download(string zip)
        {
            using var reply = await _http.GetAsync($"{_server}/update/{_latest.version}", HttpCompletionOption.ResponseHeadersRead, _closing.Token);
            if (!reply.IsSuccessStatusCode) throw new Failed("The server couldn't send the update. Try again in a minute.");
            using var from = await reply.Content.ReadAsStreamAsync();
            using var to = File.Create(zip);
            var buffer = new byte[1 << 17];
            long got = 0;
            for (int n; (n = await from.ReadAsync(buffer, 0, buffer.Length, _closing.Token)) > 0;)
            {
                got += n;
                if (got > _latest.size) break;
                await to.WriteAsync(buffer, 0, n, _closing.Token);
                Progress = (float)got / _latest.size;
            }
            if (got != _latest.size) throw new Failed("The download stopped partway. Try again.");
        }

        void Unpack(string zip, string folder)
        {
            using (var sha = SHA256.Create())
            using (var file = File.OpenRead(zip))
                if (string.Concat(sha.ComputeHash(file).Select(b => b.ToString("x2"))) != _latest.sha256) throw new Failed("The download was damaged. Try again.");
            ZipFile.ExtractToDirectory(zip, folder);
            CheckIsGame(folder);
        }

        static void CheckIsGame(string folder)
        {
            string inner = Path.Combine(folder, "While You Were Out"); // everything's in one folder in the zip
            if (!File.Exists(Path.Combine(inner, Exe)) || !Directory.Exists(Path.Combine(inner, Data))) throw new Failed("The update isn't this game.");
        }

        // The old data folder is set aside until the new one is in, so a failed copy puts the old game back.
        static readonly string Script = string.Join("\r\n", "@echo off",
            "rem Waits for While You Were Out to close, puts the new version in its folder, and starts it again the way it was started.",
            "setlocal",
            "set \"NEW=%~1\\While You Were Out\"",
            "set \"GAME=%~2\"",
            "set \"OLD=%~2\\" + Data + ".old\"",
            ":wait",
            "tasklist /FI \"PID eq %~3\" /NH | \"%SystemRoot%\\System32\\find.exe\" \"%~3\" >nul",
            "if not errorlevel 1 ( ping -n 2 127.0.0.1 >nul & goto wait )",
            "if exist \"%OLD%\" rmdir /s /q \"%OLD%\"",
            "set TRIES=0",
            ":move",
            "move \"%GAME%\\" + Data + "\" \"%OLD%\" >nul 2>nul",
            "if not exist \"%GAME%\\" + Data + "\" goto copy",
            "set /a TRIES+=1",
            "if %TRIES% lss 15 ( ping -n 2 127.0.0.1 >nul & goto move )",
            "goto start",
            ":copy",
            "robocopy \"%NEW%\" \"%GAME%\" /E /R:10 /W:1 /NFL /NDL /NJH /NJS /NP >nul",
            "if errorlevel 8 (",
            "  rmdir /s /q \"%GAME%\\" + Data + "\"",
            "  move \"%OLD%\" \"%GAME%\\" + Data + "\" >nul",
            ") else rmdir /s /q \"%OLD%\"",
            ":start",
            "start \"\" \"%GAME%\\" + Exe + "\" %~4",
            "");

#pragma warning disable 0649 // filled in by JsonUtility
        [Serializable] sealed class Latest { public string version, sha256, signature; public long size; }
#pragma warning restore 0649
    }
}
