using System.IO.Compression;
using System.Net;
using NUnit.Framework;
using WhileYouWereOut.Play;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Getting a new version by fetching only what changed, from the real server.</summary>
[TestFixture]
public sealed class UpdateTests
{
    const string Version = "9.9.9";
    string _folder, _old, _new, _into, _updates, _zip;

    [SetUp]
    public void SetUp()
    {
        _folder = Path.Combine(Path.GetTempPath(), "wywo-tests", Guid.NewGuid().ToString("N"));
        (_old, _new, _into, _updates) = (Path.Combine(_folder, "old"), Path.Combine(_folder, "source", "While You Were Out"), Path.Combine(_folder, "into"), Path.Combine(_folder, "updates"));
        _zip = Path.Combine(_updates, Version + ".zip");
        Directory.CreateDirectory(_updates);
        // Noise, so it doesn't pack any smaller. Every third big one changes, and they're far enough apart to be fetched on their own.
        for (int i = 0; i < 12; i++)
        {
            Write(_old, $"Data/big{i:00}", Noise(i, 1_500_000));
            Write(_new, $"Data/big{i:00}", Noise(i % 3 == 1 ? 100 + i : i, 1_500_000));
        }
        Write(_old, "Data/gone", Noise(50, 1000));
        Write(_new, "Data/deeper/added here", Noise(51, 1000));
        Write(_old, "Data/same size", new byte[5000]);
        Write(_new, "Data/same size", Enumerable.Repeat((byte)1, 5000).ToArray());
        Write(_old, "README.txt", Noise(52, 700));
        Write(_new, "README.txt", Noise(52, 900));
        Write(_new, "empty", []);
        // In order, the way Windows packs a release. Linux lists a folder in any order, and then the ones that changed can end up side by side.
        using var zip = ZipFile.Open(_zip, ZipArchiveMode.Create);
        foreach (string file in Directory.GetFiles(_new, "*", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase))
            zip.CreateEntryFromFile(file, "While You Were Out/" + Path.GetRelativePath(_new, file).Replace('\\', '/'), CompressionLevel.Optimal);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, true);

    static byte[] Noise(int seed, int size)
    {
        var bytes = new byte[size];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }

    static void Write(string folder, string path, byte[] bytes)
    {
        string at = Path.Combine(folder, path);
        Directory.CreateDirectory(Path.GetDirectoryName(at));
        File.WriteAllBytes(at, bytes);
    }

    TestServer Serve()
    {
        File.WriteAllText(Path.Combine(_updates, "latest.json"), $"{{\"version\":\"{Version}\",\"sha256\":\"{new string('0', 64)}\",\"size\":{new FileInfo(_zip).Length}}}");
        return new TestServer(null, "--updates", _updates);
    }

    Task<long> Build(TestServer server, FileList list, HttpClient http = null) =>
        Patcher.Build(http ?? server.Http, $"{server.Address}/update/{Version}", list, _old, _into, p => Assert.That(p, Is.InRange(0, 1)), default);

    void IsAllThere()
    {
        string made = Path.Combine(_into, "While You Were Out");
        string[] In(string folder) => Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(folder, f)).Order().ToArray();
        Assert.That(In(made), Is.EqualTo(In(_new)));
        foreach (string file in In(_new)) Assert.That(File.ReadAllBytes(Path.Combine(made, file)).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(_new, file))), file);
    }

    sealed class Counting() : DelegatingHandler(new HttpClientHandler())
    {
        public int Asked;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage ask, CancellationToken token)
        {
            Asked++;
            return base.SendAsync(ask, token);
        }
    }

    [Test]
    public async Task AnUpdateOnlyFetchesWhatChanged()
    {
        var list = FileList.Parse(FileList.Make(Version, _zip).Words()); // as it comes out the other end
        Assert.That((list.Version, list.Files.Count), Is.EqualTo((Version, 16)));
        using var server = Serve();
        var counting = new Counting();
        using var http = new HttpClient(counting);
        long got = await Build(server, list, http);
        IsAllThere();
        Assert.That(counting.Asked, Is.InRange(1, Patcher.MostRequests));
        // Four big ones changed, and a few little things.
        Assert.That(got, Is.LessThan(new FileInfo(_zip).Length * 0.5));
        Assert.That(server.Said, Does.Contain($"of version {Version} to"));
    }

    [Test]
    public async Task AFewSmallChangesAreASmallDownload()
    {
        Directory.Delete(_old, true);
        ZipFile.ExtractToDirectory(_zip, _folder + "/had");
        _old = Path.Combine(_folder, "had", "While You Were Out");
        var list = FileList.Make(Version, _zip);
        using var server = Serve();
        Assert.That(await Build(server, list), Is.Zero, "they had it all");
        IsAllThere();

        // One's damaged and one's missing.
        Directory.Delete(_into, true);
        Write(_old, "Data/same size", Enumerable.Repeat((byte)2, 5000).ToArray());
        File.Delete(Path.Combine(_old, "README.txt"));
        Assert.That(await Build(server, list), Is.InRange(1, 10_000));
        IsAllThere();
    }

    /// <summary>Only the zips, the way a storage place has them.</summary>
    sealed class Storage : IDisposable
    {
        readonly HttpListener _listener = new();
        public readonly string Address;
        public int Parts, Wholes;

        public Storage(string folder)
        {
            using (var spare = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0))
            {
                spare.Start();
                Address = $"http://localhost:{((IPEndPoint)spare.LocalEndpoint).Port}";
            }
            _listener.Prefixes.Add(Address + "/");
            _listener.Start();
            _ = Task.Run(async () =>
            {
                while (_listener.IsListening)
                {
                    HttpListenerContext asked;
                    try { asked = await _listener.GetContextAsync(); }
                    catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { return; }
                    string file = Path.Combine(folder, Path.GetFileName(asked.Request.Url.AbsolutePath));
                    using var reply = asked.Response;
                    if (!File.Exists(file)) { reply.StatusCode = 404; continue; }
                    byte[] all = File.ReadAllBytes(file);
                    if (asked.Request.HttpMethod == "HEAD") { reply.ContentLength64 = all.Length; continue; }
                    int first = 0, last = all.Length - 1;
                    if (asked.Request.Headers["Range"] is { } range)
                    {
                        string[] ends = range["bytes=".Length..].Split('-');
                        (first, last) = (int.Parse(ends[0]), int.Parse(ends[1]));
                        reply.StatusCode = 206;
                        reply.Headers["Content-Range"] = $"bytes {first}-{last}/{all.Length}";
                        Interlocked.Increment(ref Parts);
                    }
                    else Interlocked.Increment(ref Wholes);
                    reply.ContentLength64 = last - first + 1;
                    reply.OutputStream.Write(all, first, last - first + 1);
                }
            });
        }

        public void Dispose() => _listener.Close();
    }

    [Test]
    public async Task TheBigFilesCanComeFromSomewhereElse()
    {
        var list = FileList.Make(Version, _zip);
        string elsewhere = Path.Combine(_folder, "elsewhere");
        Directory.CreateDirectory(elsewhere);
        using var storage = new Storage(elsewhere);
        TestServer There() { Serve().Dispose(); return new TestServer(null, "--updates", _updates, "--downloads", storage.Address + "/"); }

        // It isn't all there yet, so it comes from here.
        File.WriteAllBytes(Path.Combine(elsewhere, Version + ".zip"), [1, 2, 3]);
        using (var server = There())
        {
            await Build(server, list);
            IsAllThere();
            Assert.That(storage.Parts + storage.Wholes, Is.Zero);
        }
        Directory.Delete(_into, true);
        File.Copy(_zip, Path.Combine(elsewhere, Version + ".zip"), true);
        using (var server = There())
        {
            await Build(server, list);
            IsAllThere();
            Assert.That(storage.Parts, Is.GreaterThan(0), "still only the parts that changed");
            Assert.That(storage.Wholes, Is.Zero);
            Assert.That(await server.Http.GetByteArrayAsync($"{server.Address}/update/{Version}"), Is.EqualTo(File.ReadAllBytes(_zip)));
            Assert.That(storage.Wholes, Is.EqualTo(1));
        }
    }

    [Test]
    public void AnUpdateThatDoesntMatchItsListIsRefused()
    {
        var list = FileList.Make(Version, _zip);
        // Whoever runs the server swaps something in, in the right place.
        var changed = list.Files.Single(f => f.Path.EndsWith("big01"));
        using (var zip = File.Open(_zip, FileMode.Open))
        {
            zip.Position = changed.At + changed.Packed / 2;
            zip.Write(Noise(7, 100));
        }
        using var server = Serve();
        Assert.ThrowsAsync<InvalidDataException>(() => Build(server, list));
    }

    [Test]
    public async Task AFileThatCantBeReadIsDownloadedInstead()
    {
        var list = FileList.Make(Version, _zip);
        using var server = Serve();
        using (File.Open(Path.Combine(_old, "Data", "big00"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.That(await Patcher.TryBuild(server.Http, $"{server.Address}/update/{Version}", list, _old, _into, _ => { }, default), Is.True);
        IsAllThere();
    }

    [Test]
    public async Task WhenPiecesWontDoItSaysToGetTheWholeThing()
    {
        var list = FileList.Make(Version, _zip);
        using var server = Serve();
        string at = Path.Combine(_into, "While You Were Out", "Data", "big01"), zip = $"{server.Address}/update/{Version}";
        Directory.CreateDirectory(Path.GetDirectoryName(at));
        using (File.Open(at, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            Assert.That(await Patcher.TryBuild(server.Http, zip, list, _old, _into, _ => { }, default), Is.False, "there's nowhere to put one of them");
        // Closing the game isn't a reason to start over with a bigger download.
        Assert.CatchAsync<OperationCanceledException>(() => Patcher.TryBuild(server.Http, zip, list, _old, _into, _ => { }, new CancellationToken(true)));
    }

    const string Start = "go.exe";

    /// <summary>A game folder with a new version waiting for it, and somebody's own file in it. The game's a copy of curl, since that can leave a file behind to say it was started.</summary>
    (string game, string fresh) Installed()
    {
        string game = Path.Combine(_folder, "my games & (things)", "game"), fresh = Path.Combine(_folder, "fresh"), next = Path.Combine(fresh, "While You Were Out");
        foreach (var (folder, name) in new[] { (game, "old"), (next, "new") })
        {
            Write(folder, Start, File.ReadAllBytes(Path.Combine(Environment.SystemDirectory, "curl.exe")));
            Write(folder, "engine.dll", System.Text.Encoding.ASCII.GetBytes(name));
            Write(folder, "Data/level", System.Text.Encoding.ASCII.GetBytes(name));
        }
        Write(game, "Data/dropped", [1]);
        Write(game, "my notes.txt", [2]);
        Write(next, "Data/added", [3]);
        return (game, fresh);
    }

    /// <summary>Runs the script the way the game does, and waits for the game to start again.</summary>
    void Swap(string game, string fresh)
    {
        string script = Path.Combine(_folder, "update.cmd"), said = Path.Combine(_folder, "started.txt");
        File.WriteAllText(Path.Combine(_folder, "from.txt"), "hello");
        File.WriteAllText(script, Patcher.Swap(Start));
        using var cmd = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c \"\"{script}\" \"{fresh}\" \"{game}\" 999999 \"-s -o started.txt file:///{Path.Combine(_folder, "from.txt").Replace('\\', '/')}\"\"") { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = _folder });
        Assert.That(cmd.WaitForExit(60_000), Is.True);
        for (int i = 0; i < 100 && !(File.Exists(said) && new FileInfo(said).Length > 0); i++) Thread.Sleep(50);
        Thread.Sleep(200);
        Assert.That(File.ReadAllText(said), Is.EqualTo("hello"), "it's started again, the way it was");
    }

    static void IsWhole(string game, string name)
    {
        foreach (string file in new[] { "engine.dll", "Data/level" }) Assert.That(File.ReadAllText(Path.Combine(game, file)), Is.EqualTo(name), file);
        Assert.That(File.Exists(Path.Combine(game, "Data/dropped")), Is.EqualTo(name == "old"));
        Assert.That(File.Exists(Path.Combine(game, "Data/added")), Is.EqualTo(name == "new"));
        Assert.That(File.Exists(Path.Combine(game, "my notes.txt")), Is.True, "that wasn't the game's");
        Assert.That(Directory.GetDirectories(game).Select(Path.GetFileName), Is.EqualTo(new[] { "Data" }), "nothing's left lying around");
    }

    [Test, Platform("Win")]
    public void TheNewVersionReplacesTheOldOne()
    {
        var (game, fresh) = Installed();
        Swap(game, fresh);
        IsWhole(game, "new");
    }

    [Test, Platform("Win")]
    public void AVersionThatWontCopyLeavesTheWholeOldGame()
    {
        var (game, fresh) = Installed();
        using (File.Open(Path.Combine(fresh, "While You Were Out", "Data", "level"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Swap(game, fresh);
        IsWhole(game, "old");
    }

    [Test, Platform("Win")]
    public void AGameThatsStillInUseIsLeftWhole()
    {
        var (game, fresh) = Installed();
        using (File.Open(Path.Combine(game, "Data", "level"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Swap(game, fresh);
        IsWhole(game, "old");
    }

    [Test]
    public void OnlyAListWeSignedCounts()
    {
        string words = FileList.Make(Version, _zip).Words();
        foreach (string signature in new[] { "", "not base64!", Convert.ToBase64String(new byte[384]) }) Assert.That(FileList.Read(signature + "\n" + words, Version), Is.Null);
        foreach (string text in new[] { null, "", words }) Assert.That(FileList.Read(text, Version), Is.Null);

        // Even one that was signed can't put anything outside the game's folder.
        foreach (string path in new[] { "../out", "While You Were Out/../../out", "While You Were Out/a\\..\\..\\out", "C:/out", "While You Were Out//out", "While You Were Out/C:out", "Elsewhere/out" })
            Assert.Throws<FormatException>(() => FileList.Parse($"While You Were Out files\n{Version}\n{new string('0', 64)} 1 1 1 stored {path}\n"), path);
    }

    [Test]
    public async Task TheListIsHandedOutAndDoesntCountAsADownload()
    {
        using var server = Serve();
        async Task<(HttpStatusCode, string)> Ask(string path)
        {
            using var ask = new HttpRequestMessage(HttpMethod.Get, server.Address + path);
            ask.Headers.Add("CF-Connecting-IP", "203.0.113.9"); // from outside, where there are limits
            using var reply = await server.Http.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead);
            return (reply.StatusCode, path.EndsWith("/files") ? await reply.Content.ReadAsStringAsync() : "");
        }
        Assert.That((await Ask($"/update/{Version}/files")).Item1, Is.EqualTo(HttpStatusCode.NotFound), "a version from before there were lists");
        File.WriteAllText(Path.Combine(_updates, Version + ".files"), "the list\n");
        for (int i = 0; i < 70; i++) Assert.That(await Ask($"/update/{Version}/files"), Is.EqualTo((HttpStatusCode.OK, "the list\n")));
        for (int i = 0; i < 100; i++) Assert.That((await Ask($"/update/{Version}")).Item1, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await Ask($"/update/{Version}")).Item1, Is.EqualTo(HttpStatusCode.TooManyRequests));
    }
}
