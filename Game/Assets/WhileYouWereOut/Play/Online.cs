using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>The game's line to the server: signing in through the browser, and staying signed in.</summary>
    public sealed class Online : IDisposable
    {
        /// <summary>The address in server.txt beside the game's files, or a server on this computer.</summary>
        public static string Server
        {
            get
            {
                string set = Environment.GetEnvironmentVariable("WYWO_SERVER"), file = Path.Combine(Application.streamingAssetsPath, "server.txt");
                return (set ?? (File.Exists(file) ? File.ReadAllText(file) : "http://localhost:5180")).Trim().TrimEnd('/');
            }
        }
        public static string TokenPath => Path.Combine(Application.persistentDataPath, "signin.txt");

        readonly string _server, _tokenPath;
        readonly HttpClient _http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };

        /// <summary>Who's signed in, or null.</summary>
        public string Name { get; private set; }

        /// <summary>Whether you run this server. It doesn't do anything yet, and the server has to check it for itself when it does.</summary>
        public bool IsOperator { get; private set; }
        public long Id { get; private set; }
        public bool Remembered => File.Exists(_tokenPath);

        public Online(string server, string tokenPath)
        {
            // Two at a time is the usual limit. A robbery and the street need one each, all the time.
            ServicePointManager.DefaultConnectionLimit = Math.Max(ServicePointManager.DefaultConnectionLimit, 8);
            _server = server;
            _tokenPath = tokenPath;
        }

        public void Dispose() => _http.Dispose();

        /// <summary>Asks the server who we are. Throws HttpRequestException or OperationCanceledException if it can't be reached.</summary>
        public async Task Check()
        {
            string token = Remembered ? File.ReadAllText(_tokenPath).Trim() : null;
            using var reply = await Send(HttpMethod.Get, "/me", token);
            Name = null;
            if (reply.StatusCode == HttpStatusCode.Unauthorized)
            {
                if (token != null) File.Delete(_tokenPath);
                return;
            }
            reply.EnsureSuccessStatusCode();
            var me = JsonUtility.FromJson<Me>(await reply.Content.ReadAsStringAsync());
            Name = me.name;
            Id = me.id;
            IsOperator = me.@operator;
        }

        /// <summary>The server understood, and said no. The message says why.</summary>
        public sealed class Refused : Exception
        {
            public Refused(string why) : base(why) { }
        }

        /// <summary>Things have changed on the server since this game last looked.</summary>
        public sealed class OutOfDate : Exception { }

        /// <summary>True for the errors that mean there's no server to talk to right now.</summary>
        public static bool Unreachable(Exception e) => e is HttpRequestException || e is OperationCanceledException || e is ObjectDisposedException;

        /// <summary>Asks the server for something as whoever's signed in, and returns its answer.</summary>
        public async Task<string> Ask(HttpMethod method, string path, string json = null)
        {
            using var reply = await Send(method, path, Remembered ? File.ReadAllText(_tokenPath).Trim() : null, json);
            string answer = await reply.Content.ReadAsStringAsync();
            if (reply.StatusCode == HttpStatusCode.Unauthorized) throw new Refused("You're not signed in any more. Restart the game to sign in.");
            if (reply.StatusCode == HttpStatusCode.BadRequest) throw new Refused(answer.Trim('"'));
            if (reply.StatusCode == HttpStatusCode.Conflict) throw new OutOfDate();
            reply.EnsureSuccessStatusCode();
            return answer;
        }

        /// <summary>
        /// Opens the browser to sign in, then waits for it to come back to a port only this game is listening on.
        /// The code it brings is no use without the verifier, which never leaves the game until the server asks.
        /// </summary>
        public async Task SignIn(string provider, Action<string> openBrowser, CancellationToken cancel)
        {
            string verifier = NewSecret(), state = NewSecret();
            string code;
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                var arrived = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                using var stop = cancel.Register(() => arrived.TrySetCanceled());
                _ = Listen(listener, state, arrived);
                int port = ((IPEndPoint)listener.LocalEndpoint).Port;
                openBrowser($"{_server}/signin/{provider}/start?port={port}&challenge={Fingerprint(verifier)}&state={state}");
                code = await arrived.Task;
            }
            finally
            {
                listener.Stop();
            }

            using var reply = await Send(HttpMethod.Post, "/session", null, JsonUtility.ToJson(new TradeIn { code = code, verifier = verifier }));
            reply.EnsureSuccessStatusCode();
            cancel.ThrowIfCancellationRequested();
            File.WriteAllText(_tokenPath, JsonUtility.FromJson<Session>(await reply.Content.ReadAsStringAsync()).token);
            await Check();
        }

        /// <summary>Forgets the sign-in here even if the server can't be told.</summary>
        public async Task SignOut()
        {
            string token = Remembered ? File.ReadAllText(_tokenPath).Trim() : null;
            File.Delete(_tokenPath);
            Name = null;
            if (token == null) return;
            using var reply = await Send(HttpMethod.Delete, "/session", token);
        }

        Task<HttpResponseMessage> Send(HttpMethod method, string path, string token, string json = null)
        {
            var request = new HttpRequestMessage(method, _server + path);
            if (token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (json != null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            return _http.SendAsync(request);
        }

        static async Task Listen(TcpListener listener, string state, TaskCompletionSource<string> arrived)
        {
            try
            {
                // Browsers open spare connections, so each one is answered on its own.
                while (!arrived.Task.IsCompleted) _ = Answer(await listener.AcceptTcpClientAsync(), state, arrived);
            }
            catch (Exception e) when (e is SocketException || e is ObjectDisposedException || e is InvalidOperationException)
            {
                arrived.TrySetCanceled(); // the listener was stopped
            }
        }

        static async Task Answer(TcpClient client, string state, TaskCompletionSource<string> arrived)
        {
            using (client)
            {
                try
                {
                    var stream = client.GetStream();
                    var buffer = new byte[8192];
                    int length = 0;
                    var tooLong = Task.Delay(10_000);
                    string request = "";
                    while (length < buffer.Length && !request.Contains("\r\n\r\n"))
                    {
                        var read = stream.ReadAsync(buffer, length, buffer.Length - length);
                        if (await Task.WhenAny(read, tooLong) != read || await read == 0) return;
                        length += read.Result;
                        request = Encoding.ASCII.GetString(buffer, 0, length);
                    }

                    var match = Regex.Match(request, @"\AGET /\?code=([A-Za-z0-9_-]{43})&state=([A-Za-z0-9_-]{43}) HTTP");
                    bool ours = match.Success && match.Groups[2].Value == state;
                    string page = ours ? Page : "";
                    var reply = Encoding.UTF8.GetBytes($"HTTP/1.1 {(ours ? "200 OK" : "404 Not Found")}\r\nContent-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nContent-Length: {Encoding.UTF8.GetByteCount(page)}\r\nConnection: close\r\n\r\n{page}");
                    await stream.WriteAsync(reply, 0, reply.Length);
                    if (ours) arrived.TrySetResult(match.Groups[1].Value);
                }
                catch (Exception e) when (e is IOException || e is SocketException || e is ObjectDisposedException)
                {
                    // The browser hung up. If that was the one we wanted, the player can try again.
                }
            }
        }

        const string Page = "<!doctype html><meta charset=\"utf-8\"><title>While You Were Out</title><style>body{background:#14161c;color:#e9e2d0;font:18px system-ui;display:grid;place-items:center;min-height:100vh;margin:0}main{text-align:center}small{color:#f0a93a}</style><main><small>WHILE YOU WERE OUT</small><h1>Go back to the game</h1>You can close this page.</main>";

        static string NewSecret()
        {
            var bytes = new byte[32];
            using var random = RandomNumberGenerator.Create();
            random.GetBytes(bytes);
            return Base64Url(bytes);
        }

        static string Fingerprint(string secret)
        {
            using var sha = SHA256.Create();
            return Base64Url(sha.ComputeHash(Encoding.UTF8.GetBytes(secret)));
        }

        static string Base64Url(byte[] bytes) => System.Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

#pragma warning disable 0649 // filled in by JsonUtility
        [Serializable] sealed class Me { public long id; public string name; public bool @operator; }
        [Serializable] sealed class Session { public string token; }
        [Serializable] sealed class TradeIn { public string code, verifier; }
#pragma warning restore 0649
    }
}
