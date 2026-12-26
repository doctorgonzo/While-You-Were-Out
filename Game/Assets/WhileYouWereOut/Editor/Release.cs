using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace WhileYouWereOut.Editor
{
    /// <summary>
    /// Tests everything, makes the build that players get, signs it, and puts it on this PC's server as the newest version. Their games
    /// find it there the next time they start. release.ps1 at the top of the repository runs this. The server people can run for a
    /// street of their own is packed on its own, by PackServerZip, and isn't handed out yet.
    /// </summary>
    public static class Release
    {
        const string Name = "While You Were Out", Folder = "Builds/Release";
        const string VisualC = "Microsoft's Visual C++ runtime, which the Unity engine needs to run.";
        const string DirectStorage = "Microsoft's DirectStorage, which Unity uses to read the game's files quickly.";

        /// <summary>What ships, and why. Anything not listed here stops the release, so the README is never behind.</summary>
        static readonly Dictionary<string, string> Ships = new Dictionary<string, string>
        {
            [Name + ".exe"] = "Starts the game.",
            [Name + "_Data"] = "The game itself: its code, models, sounds and settings. StreamingAssets\\server.txt in it is the address of the server the game plays on.",
            ["UnityPlayer.dll"] = "The Unity engine, which the game is made with.",
            ["UnityCrashHandler64.exe"] = "Unity's crash reporter. If the game crashes, it writes a report on this computer. IF THE GAME BREAKS, above, says what gets sent.",
            ["MonoBleedingEdge"] = "The .NET runtime that runs the game's code.",
            ["D3D12"] = "Microsoft's Direct3D 12 files, which Unity uses to draw.",
            ["README.txt"] = "This file.",
            ["concrt140.dll"] = VisualC, ["msvcp140.dll"] = VisualC, ["msvcp140_1.dll"] = VisualC, ["msvcp140_2.dll"] = VisualC,
            ["msvcp140_atomic_wait.dll"] = VisualC, ["msvcp140_codecvt_ids.dll"] = VisualC,
            ["vcruntime140.dll"] = VisualC, ["vcruntime140_1.dll"] = VisualC, ["vcruntime140_threads.dll"] = VisualC,
            ["dstorage.dll"] = DirectStorage, ["dstoragecore.dll"] = DirectStorage,
        };

        const string ServerName = "While You Were Out Server";

        /// <summary>The same, for the server's own download.</summary>
        static readonly Dictionary<string, string> ServerShips = new Dictionary<string, string>
        {
            ["WhileYouWereOut.Server.exe"] = "The server. The .NET runtime it needs is inside it, so there's nothing to install.",
            ["settings.json"] = "Your settings. SETTINGS, above, says what each one does.",
            ["cloudflared.exe"] = "Cloudflare's tunnel program, as Cloudflare released it and signed it. The server starts it to get an address your friends can reach.",
            ["cloudflared-LICENSE.txt"] = "The license Cloudflare gives that program under, which says a copy of it has to come along.",
            ["admin.cmd"] = "Opens the admin window: everybody who's ever signed in, with premium, kicking, banning and renaming. It only works on this PC, while the server is running.",
            ["README.txt"] = "This file.",
        };

        /// <summary>The key that signs every release. It stays on this PC, outside the repository.</summary>
        static string KeyPath => Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), "WhileYouWereOut-secrets", "update-key.xml");

        /// <summary>Our signature on one version, or on its list of files, or null if it can't be made, or doesn't check against the key the game carries.</summary>
        static string Sign(string version, string hash, long size) => Sign(Rules.Signed.Words(version, hash, size));

        static string Sign(byte[] words)
        {
            try
            {
                using var key = new RSACryptoServiceProvider();
                key.FromXmlString(File.ReadAllText(KeyPath));
                string signature = System.Convert.ToBase64String(key.SignData(words, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
                return Rules.Signed.IsOurs(words, signature) ? signature : null;
            }
            catch (System.Exception e) when (e is IOException || e is CryptographicException || e is System.FormatException)
            {
                return null;
            }
        }

        /// <summary>Builds the server as one program, with its settings and its README, and zips it. Returns what went wrong, or null.</summary>
        static string PackServer(string version, string address, out string zip)
        {
            zip = Path.GetFullPath($"Builds/{ServerName} {version}.zip");
            string top = Path.GetFullPath("Builds/Server"), folder = Path.Combine(top, ServerName);
            if (Directory.Exists(top)) Directory.Delete(top, true);
            var start = new System.Diagnostics.ProcessStartInfo("dotnet",
                "publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true " +
                $"-p:EnableCompressionInSingleFile=true -p:DebugType=none -p:Version={version} -o \"{folder}\"")
            {
                WorkingDirectory = Path.GetFullPath("../Server"), UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
            };
            try
            {
                using var dotnet = System.Diagnostics.Process.Start(start);
                string said = dotnet.StandardOutput.ReadToEnd();
                dotnet.WaitForExit();
                if (dotnet.ExitCode != 0) return "the server didn't build: " + (said.Split('\n').FirstOrDefault(l => l.Contains("error")) ?? "dotnet publish failed").Trim();
            }
            catch (System.ComponentModel.Win32Exception)
            {
                return "dotnet isn't installed, so the server can't be built";
            }

            // Cloudflare's tunnel, so nobody has to go and find it. It's kept beside the server's source, and out of the repository.
            foreach (string tool in new[] { "cloudflared.exe", "cloudflared-LICENSE.txt" })
            {
                string from = Path.GetFullPath("../Server/tools/cloudflared/" + tool);
                if (!File.Exists(from)) return $"{tool} isn't in Server/tools/cloudflared. Server/README.md says where it comes from";
                File.Copy(from, Path.Combine(folder, tool), true);
            }

            File.Copy(Path.GetFullPath("../Server/admin.cmd"), Path.Combine(folder, "admin.cmd"), true);

            // What a web project leaves behind, which this has no use for.
            foreach (string extra in Directory.GetFiles(folder).Where(f => f.EndsWith("web.config") || f.EndsWith(".staticwebassets.endpoints.json"))) File.Delete(extra);
            File.WriteAllText(Path.Combine(folder, "settings.json"), string.Join("\r\n",
                "{",
                "  // README.txt says what each of these does. Start the server again after changing one.",
                "  \"name\": \"\",",
                "  \"rules\": { \"startingCash\": 5000, \"paycheck\": 150, \"policePercent\": 100, \"burglarHours\": 24 },",
                "  \"mostPlayers\": 100,",
                "  \"watch\": false,",
                "  \"tunnel\": \"auto\",",
                "  \"reports\": true,",
                "  \"backupTo\": \"\",",
                "  \"listen\": \"http://0.0.0.0:5180\",",
                $"  \"updatesFrom\": \"{address}\"",
                "}", ""));
            File.WriteAllText(Path.Combine(folder, "README.txt"), "");
            var files = Directory.GetFileSystemEntries(folder).Select(Path.GetFileName).OrderBy(f => f).ToList();
            if (files.Find(f => !ServerShips.ContainsKey(f)) is string unknown) return $"{unknown} is in the server's folder, and Release.cs doesn't say why. Add it to ServerShips";
            string list = string.Concat(files.Select(f => $"  {f}\n      {ServerShips[f]}\n"));
            string readme = File.ReadAllText("Assets/WhileYouWereOut/Editor/ServerReadme.txt").Replace("{version}", version).Replace("{files}", list);
            File.WriteAllText(Path.Combine(folder, "README.txt"), readme.Replace("\r\n", "\n").Replace("\n", "\r\n"));
            File.Delete(zip);
            ZipFile.CreateFromDirectory(folder, zip, System.IO.Compression.CompressionLevel.Optimal, true);
            return null;
        }

        /// <summary>Runs everything in the Tests folder, which takes about four minutes. Returns what failed, or null.</summary>
        static string Test()
        {
            var start = new System.Diagnostics.ProcessStartInfo("dotnet", "test ../Tests -c Check --nologo -v q --logger \"console;verbosity=normal\"")
            {
                WorkingDirectory = Path.GetFullPath("."), UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
            };
            // It also tries this version on a copy of the real houses.
            string real = Path.GetFullPath("../Server/data/game.db");
            if (File.Exists(real)) start.EnvironmentVariables["WYWO_REHEARSE"] = real;
            try
            {
                using var dotnet = System.Diagnostics.Process.Start(start);
                var all = new System.Text.StringBuilder();
                bool failing = false, stopped = false;
                using (var log = new StreamWriter("Logs/tests.txt") { AutoFlush = true })
                    while (dotnet.StandardOutput.ReadLine() is string line)
                    {
                        all.Append(line).Append('\n');
                        log.WriteLine(line);
                        failing |= line.TrimStart().StartsWith("Failed ");
                        // One that fails is enough to not release, so nobody waits for the rest. Once it's said why, that is.
                        if (stopped || !failing || !line.TrimStart().StartsWith("Stack Trace:")) continue;
                        stopped = true;
                        using var stop = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("taskkill", $"/T /F /PID {dotnet.Id}") { UseShellExecute = false, CreateNoWindow = true });
                        stop.WaitForExit();
                    }
                string said = all.ToString();
                dotnet.WaitForExit();
                if (dotnet.ExitCode == 0 && !stopped) return null;
                var failed = said.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("Failed ") || l.Contains("error CS")).Distinct().Take(5).ToList();
                return (failed.Count > 0 ? string.Join("; ", failed) : "the tests didn't run") + ". All of it is in Game/Logs/tests.txt";
            }
            catch (System.ComponentModel.Win32Exception)
            {
                return "dotnet isn't installed, so the tests can't be run";
            }
        }

        [MenuItem("While You Were Out/Release to Players")]
        public static void FromMenu() => Debug.Log("Release: " + Build());

        /// <summary>For Unity started without a window: -executeMethod WhileYouWereOut.Editor.Release.FromCommandLine</summary>
        public static void FromCommandLine()
        {
            string answer;
            try
            {
                answer = Build();
            }
            catch (System.Exception e)
            {
                answer = "failed: " + e.Message;
            }
            File.WriteAllText("Logs/release.txt", answer);
            EditorApplication.Exit(answer.StartsWith("ok ") ? 0 : 1);
        }

        [MenuItem("While You Were Out/Pack the Server")]
        public static void PackServerFromMenu() => Debug.Log("Server: " + PackServerZip());

        /// <summary>
        /// Packs the server people can run for a street of their own into Builds, at the game's version, and does nothing else with it:
        /// nobody's handed it yet. Returns "ok" and where the zip is, or "failed:" and why.
        /// </summary>
        public static string PackServerZip()
        {
            string server = Path.Combine(Application.streamingAssetsPath, "server.txt");
            if (!File.Exists(server) || !File.ReadAllText(server).Trim().StartsWith("https://"))
                return "failed: Assets/StreamingAssets/server.txt has to hold the server's https address";
            return PackServer(PlayerSettings.bundleVersion, Rules.HomeServer.Read(File.ReadAllText(server)).Address, out string zip) is string trouble ? "failed: " + trouble : "ok " + zip;
        }

        /// <summary>What's wrong with sending players to this server after the one they have now, going by the newest version that's out, or null.</summary>
        static string Strands(string server, string updates)
        {
            string last = Directory.Exists(updates) ? Directory.GetFiles(updates, "*.zip").Where(f => System.Version.TryParse(Path.GetFileNameWithoutExtension(f), out _))
                .OrderBy(f => System.Version.Parse(Path.GetFileNameWithoutExtension(f))).LastOrDefault() : null;
            if (last == null) return null; // nobody has it yet
            using var zip = ZipFile.OpenRead(last);
            if (zip.Entries.FirstOrDefault(e => e.FullName.EndsWith("/StreamingAssets/server.txt")) is not { } was) return $"there's no server.txt in {Path.GetFileName(last)}, so there's no telling where players are now";
            using var words = new StreamReader(was.Open());
            return Rules.HomeServer.Read(server).WhyNotAfter(Rules.HomeServer.Read(words.ReadToEnd()));
        }

        /// <summary>Returns "ok" and the version, or "failed:" and why.</summary>
        public static string Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "failed: stop playing first";
            string server = Path.Combine(Application.streamingAssetsPath, "server.txt");
            if (!File.Exists(server) || !File.ReadAllText(server).Trim().StartsWith("https://"))
                return "failed: Assets/StreamingAssets/server.txt has to hold the server's https address";
            string version = PlayerSettings.bundleVersion, updates = Path.GetFullPath("../Server/data/updates");
            if (!System.Version.TryParse(version, out _)) return $"failed: the version, {version}, has to be numbers and dots";
            if (File.Exists(Path.Combine(updates, version + ".zip"))) return $"failed: version {version} is already out. Raise the version first";
            if (Sign(version, new string('0', 64), 1) == null) return "failed: the key that signs updates isn't in WhileYouWereOut-secrets, or isn't the one the game checks against";
            if (Strands(File.ReadAllText(server), updates) is string stranded) return "failed: " + stranded;
            // release.ps1 -SkipTests asks for this, for that one time.
            if (System.Environment.GetEnvironmentVariable("WYWO_SKIP_TESTS") == "1") Debug.LogWarning("Release: the tests were skipped.");
            else if (Test() is string broken) return "failed: " + broken;

            PrototypeSetup.SetUp();
            string game = $"{Folder}/{Name}";
            if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { PrototypeSetup.ScenePath },
                locationPathName = $"{game}/{Name}.exe",
                target = BuildTarget.StandaloneWindows64,
            });
            if (report.summary.result != BuildResult.Succeeded) return $"failed: the build had {report.summary.totalErrors} errors";

            // Unity leaves these beside the game for whoever built it.
            foreach (string extra in Directory.GetDirectories(game).Where(d => d.EndsWith("DoNotShip") || d.EndsWith("DontShipItWithYourGame")))
                Directory.Delete(extra, true);
            File.WriteAllText(game + "/README.txt", "");
            var files = Directory.GetFileSystemEntries(game).Select(Path.GetFileName).OrderBy(f => f).ToList();
            if (files.Find(f => !Ships.ContainsKey(f)) is string unknown) return $"failed: {unknown} is in the build, and Release.cs doesn't say why. Add it to Ships";
            // Files that are there for the same reason are listed together.
            string list = string.Concat(files.GroupBy(f => Ships[f]).Select(g => string.Concat(g.Select(f => $"  {f}\n")) + $"      {g.Key}\n"));
            string readme = File.ReadAllText("Assets/WhileYouWereOut/Editor/PlayerReadme.txt").Replace("{version}", version).Replace("{files}", list);
            File.WriteAllText(game + "/README.txt", readme.Replace("\r\n", "\n").Replace("\n", "\r\n"));

            string zip = $"Builds/{Name} {version}.zip";
            File.Delete(zip);
            ZipFile.CreateFromDirectory(game, zip, System.IO.Compression.CompressionLevel.Optimal, true);
            string hash;
            using (var sha = SHA256.Create())
            using (var file = File.OpenRead(zip))
                hash = string.Concat(sha.ComputeHash(file).Select(b => b.ToString("x2")));

            // What's in it, so a game that's nearly the same only fetches what changed.
            string words = Rules.FileList.Make(version, zip).Words(), listed = Sign(System.Text.Encoding.UTF8.GetBytes(words)) + "\n" + words;
            if (Rules.FileList.Read(listed, version) == null) return "failed: the list of what's in the update doesn't check out";

            // These go first, so the server never names a version it can't hand over.
            Directory.CreateDirectory(updates);
            File.WriteAllText(Path.Combine(updates, version + ".files"), listed);
            File.Copy(zip, Path.Combine(updates, version + ".zip"));
            string latest = Path.Combine(updates, "latest.json");
            long size = new FileInfo(zip).Length;
            File.WriteAllText(latest + ".new", $"{{\"version\":\"{version}\",\"sha256\":\"{hash}\",\"size\":{size},\"signature\":\"{Sign(version, hash, size)}\"}}");
            File.Delete(latest);
            File.Move(latest + ".new", latest);
            return "ok " + version;
        }
    }
}
