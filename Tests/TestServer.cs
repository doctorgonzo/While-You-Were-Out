using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using NUnit.Framework;

namespace WhileYouWereOut.Tests;

/// <summary>The real server, started on a spare port with a database of its own in a temporary folder. It never goes near the live one.</summary>
public sealed class TestServer : IDisposable
{
    /// <summary>For anything that works in parallel. Left alone it takes every thread there is, and a server's answer to another test waits so long for one that the test gives up.</summary>
    public static readonly ParallelOptions OnePerCore = new() { MaxDegreeOfParallelism = Environment.ProcessorCount };

    readonly StringBuilder _said = new();
    string[] _more;
    Process _process;

    public string Folder { get; } = Path.Combine(Path.GetTempPath(), "wywo-tests", Guid.NewGuid().ToString("N"));
    public string Database => Path.Combine(Folder, "game.db");
    public string Address { get; private set; }
    public HttpClient Http { get; } = new() { Timeout = TimeSpan.FromSeconds(20) };
    public string Said
    {
        get
        {
            lock (_said) return _said.ToString();
        }
    }

    // The tests hold on to a thread while they wait for a server. A machine with few cores starts with few of them, and then everything stops for half a minute.
    static TestServer() => ThreadPool.SetMinThreads(64, 64);

    /// <param name="prepare">Puts something in the folder before the server first starts.</param>
    /// <param name="more">More settings for it, after the usual ones.</param>
    public TestServer(Action<string> prepare = null, params string[] more)
    {
        _more = more;
        for (int tries = 1; ; tries++)
        {
            Directory.CreateDirectory(Folder);
            FindAddress();
            prepare?.Invoke(Database);
            if (TryStart()) return;
            if (tries == 5 || !Said.Contains("address already in use")) Assert.Fail("The server never started.\n" + Said);
            // Somebody else got there first, like another run of these. It starts over with nothing left from the one that failed.
            Stop();
            Directory.Delete(Folder, true);
            lock (_said) _said.Clear();
        }
    }

    void FindAddress()
    {
        using var spare = new TcpListener(IPAddress.Loopback, 0);
        spare.Start();
        Address = $"http://localhost:{((IPEndPoint)spare.LocalEndpoint).Port}";
    }

    Process Launch(params string[] more)
    {
        string program = Path.Combine(AppContext.BaseDirectory, "WhileYouWereOut.Server" + (OperatingSystem.IsWindows() ? ".exe" : ""));
        var how = new ProcessStartInfo(program)
        {
            WorkingDirectory = Folder, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8,
        };
        // Noon for as long as it's up, with nobody on patrol, so nothing depends on when the tests are run.
        foreach (string word in new[] { "--database", Database, "--listen", Address, "--address", Address, "--keys", "true", "--console", "full", "--testHour", "12" }.Concat(_more).Concat(more)) how.ArgumentList.Add(word);
        how.Environment["WYWO_SECRETS"] = Path.Combine(Folder, "none.json");
        how.Environment["NO_COLOR"] = "1";
        var process = new Process { StartInfo = how };
        void Hear(object _, DataReceivedEventArgs line)
        {
            lock (_said) _said.AppendLine(line.Data);
        }
        process.OutputDataReceived += Hear;
        process.ErrorDataReceived += Hear;
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        return process;
    }

    /// <summary>Goes down and comes back with other settings, the way it does when somebody's turned something on or off.</summary>
    public void RestartWith(params string[] more)
    {
        Stop();
        _more = more;
        Start();
    }

    public void Start()
    {
        if (!TryStart()) Assert.Fail("The server never started.\n" + Said);
    }

    /// <summary>
    /// Whether it started. It has to say so itself: if another run of these has the same address, that one's server answers just as well, and
    /// then whoever joins is in somebody else's town.
    /// </summary>
    public bool TryStart()
    {
        int before = Said.Length;
        _process = Launch();
        for (var began = Stopwatch.StartNew(); began.Elapsed.TotalSeconds < 30 && !_process.HasExited; Thread.Sleep(100))
        {
            if (!Said[before..].Contains("Now listening on")) continue;
            try
            {
                if (Http.GetAsync(Address + "/hello").Result.IsSuccessStatusCode) return true;
            }
            catch (AggregateException)
            {
            }
        }
        return false;
    }

    /// <summary>Whether it's still up, and not stopped by itself.</summary>
    public bool Running => _process is { HasExited: false };

    /// <summary>How much processor time it has used since it started.</summary>
    public double CpuSeconds
    {
        get
        {
            _process.Refresh();
            return _process.TotalProcessorTime.TotalSeconds;
        }
    }

    /// <summary>Starts it again at another address, with everything it had.</summary>
    public void MoveAway()
    {
        Stop();
        FindAddress();
        Start();
    }

    public void Stop()
    {
        if (_process == null) return;
        if (!_process.HasExited) _process.Kill(true);
        _process.WaitForExit();
        _process.Dispose();
        _process = null;
    }

    /// <summary>Starts it only to put a backup back. Returns whether it said that worked.</summary>
    public bool Restore(string which)
    {
        using var process = Launch("--restore", which);
        process.WaitForExit();
        return process.ExitCode == 0;
    }

    /// <summary>Starts a second one on the same database, which should stop by itself. Returns what it ended with.</summary>
    public int StartAnother()
    {
        using var process = Launch();
        if (!process.WaitForExit(30_000)) process.Kill(true);
        process.WaitForExit();
        return process.ExitCode;
    }

    public void Dispose()
    {
        Stop();
        Http.Dispose();
        try
        {
            Directory.Delete(Folder, true);
        }
        catch (IOException)
        {
        }
    }

    public List<object[]> Sql(string words, params object[] values)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Database, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = words;
        for (int i = 0; i < values.Length; i++) command.Parameters.AddWithValue("$" + i, values[i]);
        using var row = command.ExecuteReader();
        var rows = new List<object[]>();
        while (row.Read())
        {
            var cells = new object[row.FieldCount];
            row.GetValues(cells);
            rows.Add(cells);
        }
        return rows;
    }

    /// <summary>Somebody new, signed in with a key of their own, the way a game does it.</summary>
    public Player Join(string name) => new(this, name);
}

public sealed class Player
{
    readonly TestServer _server;
    readonly string _token;

    public string Token => _token;
    public string Key { get; }
    static string NewKey() => Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    public long Id { get; }
    public int Lot { get; }

    /// <param name="hurry">Signs in and goes no further.</param>
    public Player(TestServer server, string name, string key = null, bool hurry = false)
    {
        (_server, Key) = (server, key ?? NewKey());
        _token = Need("POST", "/session/key", new { key = Key, name }).GetProperty("token").GetString();
        Id = Need("GET", "/me").GetProperty("id").GetInt64();
        if (hurry) return;
        Need("GET", "/street");
        Need("GET", "/house");
        Need("GET", "/money");
        List<object[]> Mine() => server.Sql("SELECT lot FROM houses WHERE account = $0", Id);
        var mine = Mine();
        if (mine.Count == 0) // it was another run's server that answered, the one time it said why (TryStart)
        {
            Thread.Sleep(500);
            Assert.Fail($"The server said {name} had a house, and it wasn't in the database. Half a second later it {(Mine().Count > 0 ? "was" : "still wasn't")}. {string.Join(", ", new DirectoryInfo(server.Folder).GetFiles().Select(f => $"{f.Name} {f.Length}"))}\n{server.Said}");
        }
        Lot = Convert.ToInt32(mine[0][0]);
    }

    public (int status, string text) Ask(string method, string path, object body = null)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), _server.Address + path);
        if (_token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        if (path.StartsWith("/admin/bot/")) request.Headers.Add("X-WYWO-Admin", "1"); // the way the bot window asks
        if (body != null) request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        using var reply = _server.Http.Send(request);
        using var reader = new StreamReader(reply.Content.ReadAsStream());
        return ((int)reply.StatusCode, reader.ReadToEnd());
    }

    /// <summary>Sends bytes as they are, the way a photo goes up, and gets bytes back.</summary>
    public (int status, byte[] bytes) AskBytes(string method, string path, byte[] body = null, string kind = null)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), _server.Address + path);
        if (_token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        if (body != null) request.Content = new ByteArrayContent(body);
        if (kind != null) request.Content!.Headers.ContentType = new MediaTypeHeaderValue(kind);
        using var reply = _server.Http.Send(request);
        using var bytes = new MemoryStream();
        reply.Content.ReadAsStream().CopyTo(bytes);
        return ((int)reply.StatusCode, bytes.ToArray());
    }

    /// <summary>The same, for something that has to work.</summary>
    public JsonElement Need(string method, string path, object body = null)
    {
        var (status, text) = Ask(method, path, body);
        Assert.That(status, Is.InRange(200, 299), $"{method} {path} said {text}\n{_server.Said}");
        return text.Length == 0 ? default : JsonDocument.Parse(text).RootElement;
    }

    public void MoveIn(string house) => _server.Sql("UPDATE houses SET house = $0, live = $0 WHERE account = $1", house, Id);

    /// <summary>Says where they are on the street. "home" is walking around in their own house.</summary>
    public void IsAt(string how) => Need("POST", "/street/here", new { how, time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0, x = 0, y = 0, z = 0, yaw = 0, pitch = 0, flags = 0, vanX = 0, vanZ = 0, vanYaw = 0 });

    public Body Rob(Player victim, bool undercover = false)
    {
        var job = Need("POST", $"/street/{victim.Lot}/rob{(undercover ? "?undercover=true" : "")}");
        return new Body(this, "/robbery/" + job.GetProperty("id").GetString(), new Vector3(7, 0, -4.5f));
    }
}

/// <summary>Somebody in a house, burglar or owner, moved about the way a game would: a report every eighth of a second.</summary>
public sealed class Body(Player who, string path, Vector3 at)
{
    int _number;
    float _yaw;

    public Vector3 At { get; private set; } = at;
    public string Path => path;
    public int Number => _number;
    public List<string> Heard { get; } = [];

    public List<string> Send(params string[] lines)
    {
        var (status, text) = who.Ask("POST", path, new { number = ++_number, text = string.Join("\n", lines) });
        Assert.That(status, Is.EqualTo(200), text);
        var said = JsonDocument.Parse(text).RootElement.GetProperty("reply").GetString().Split('\n', StringSplitOptions.RemoveEmptyEntries).ToList();
        Heard.AddRange(said);
        if (said.FindLast(l => l.StartsWith("back ")) is { } back)
        {
            var n = back.Split(' ').Skip(1).Take(3).Select(w => float.Parse(w, CultureInfo.InvariantCulture)).ToArray();
            At = new Vector3(n[0], n[1], n[2]);
        }
        return said;
    }

    string Move(float seconds) => FormattableString.Invariant($"move {seconds} {At.X:0.###} {At.Y:0.###} {At.Z:0.###} {_yaw:0.#} 0 0");

    /// <summary>Walks there in a straight line. False if the server put them back.</summary>
    public bool Walk(float x, float z, float speed = 3.5f)
    {
        while (true)
        {
            var lines = new string[2];
            for (int i = 0; i < 2; i++)
            {
                var way = new Vector3(x - At.X, 0, z - At.Z);
                float far = way.Length(), step = Math.Min(far, speed / 15);
                if (far > 0.001f)
                {
                    _yaw = MathF.Atan2(way.X, way.Z) * 180 / MathF.PI;
                    At += way / far * step;
                }
                lines[i] = Move(0.066f);
            }
            Thread.Sleep(135);
            if (Send(lines).Exists(l => l.StartsWith("back ") || l.StartsWith("over"))) return false;
            if (Math.Abs(At.X - x) + Math.Abs(At.Z - z) < 0.01f) return true;
        }
    }

    public void Stay(float seconds, float? yaw = null)
    {
        _yaw = yaw ?? _yaw;
        for (var began = Stopwatch.StartNew(); began.Elapsed.TotalSeconds < seconds;)
        {
            Thread.Sleep(135);
            Send(Move(0.066f), Move(0.066f));
        }
    }

    public void JumpTo(float x, float z)
    {
        At = new Vector3(x, 0, z);
        Send(Move(0.066f));
    }
}
