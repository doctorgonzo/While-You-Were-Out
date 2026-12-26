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
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>The game's line to a server: signing in, with the game's own key or through the browser, and staying signed in.</summary>
    public sealed class Online : IDisposable
    {
        /// <summary>The server the game came with: the address in server.txt beside the game's files, or a server on this computer.</summary>
        public static string Server => Home.Address;

        /// <summary>The same, with what it was called before it moved, if it has.</summary>
        internal static HomeServer Home
        {
            get
            {
                if (_builtIn is { } known) return known;
                const string here = "http://localhost:5180";
                string set = Environment.GetEnvironmentVariable("WYWO_SERVER"), file = Path.Combine(Application.streamingAssetsPath, "server.txt");
                try
                {
                    _builtIn = known = HomeServer.Read(set ?? (File.Exists(file) ? File.ReadAllText(file) : here));
                    return known;
                }
                catch (Exception e) when (IsDiskTrouble(e))
                {
                    return HomeServer.Read(here); // and it's looked for again next time
                }
            }
        }
        static HomeServer? _builtIn;

        // The editor can keep statics from one Play to the next, and the file might have changed.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => _builtIn = null;

        static bool IsDiskTrouble(Exception e) => e is IOException || e is UnauthorizedAccessException;

        readonly string _server, _tokenPath;
        readonly HttpClient _http = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.GZip }) { Timeout = TimeSpan.FromSeconds(10) };

        /// <summary>Who's signed in, or null.</summary>
        public string Name { get; private set; }

        /// <summary>Their name's one the server made up, because it was never told one.</summary>
        public bool Unnamed { get; private set; }

        /// <summary>Whether you run this server. The server checks it again for anything that matters.</summary>
        public bool IsOperator { get; private set; }

        /// <summary>You run it, and it's set to let you see into every house.</summary>
        public bool CanWatch { get; private set; }

        /// <summary>There's no room on the street for you right now.</summary>
        public bool Full { get; private set; }

        /// <summary>Which server this is.</summary>
        public Servers.Entry At { get; }

        /// <summary>How long the police take here, next to the usual. The street says.</summary>
        public float Police { get; set; } = 1;
        public long Id { get; private set; }
        public bool Remembered => Token != null;

        /// <summary>What the server knows this sign-in by, or null. Read from disk once, and kept.</summary>
        string Token
        {
            get
            {
                if (_token != null) return _token;
                try
                {
                    string kept = File.Exists(_tokenPath) ? File.ReadAllText(_tokenPath).Trim() : "";
                    return _token = kept.Length > 0 ? kept : null;
                }
                catch (Exception e) when (IsDiskTrouble(e))
                {
                    return null; // something else has it open. It's looked for again next time
                }
            }
        }
        string _token;

        /// <summary>Signed in, here and for next time. If it can't be written down, it's only for now.</summary>
        void Keep(string token)
        {
            _token = token;
            try
            {
                File.WriteAllText(_tokenPath, token);
            }
            catch (Exception e) when (IsDiskTrouble(e))
            {
                Debug.LogWarning("Couldn't keep the sign-in for next time: " + e.Message);
            }
        }

        void Forget()
        {
            _token = null;
            try
            {
                File.Delete(_tokenPath);
            }
            catch (Exception e) when (IsDiskTrouble(e))
            {
                Debug.LogWarning("Couldn't delete the sign-in: " + e.Message);
            }
        }

        /// <summary>Which version of the game this is. Kept, since only Unity's own thread can ask it.</summary>
        public static string Version { get; set; }

        /// <summary>The connection the game's using now, for dev tools.</summary>
        public static Online Current { get; private set; }

        public Online(Servers.Entry at)
        {
            Current = this;
            At = at;
            (string server, string tokenPath) = (at.Address, at.TokenPath);
            // Two at a time is the usual limit. A robbery and the street need one each, all the time.
            ServicePointManager.DefaultConnectionLimit = Math.Max(ServicePointManager.DefaultConnectionLimit, 8);
            _server = server;
            _tokenPath = tokenPath;
            Version = Application.version;
            _http.DefaultRequestHeaders.Add(ClosingBanner.VersionHeader, Version);
        }

        /// <summary>How well it's getting through to the server.</summary>
        public Connection Link { get; } = new Connection();

        bool _over;

        public void Dispose()
        {
            _over = true;
            if (Current == this)
            {
                Current = null;
                ClosingBanner.NeverMind();
            }
            _http.Dispose();
        }

        /// <summary>The server doesn't know this sign-in any more, so there's no playing on. The game closes, unless there's a newer one on disk.</summary>
        void ShownOut(HttpResponseMessage reply)
        {
            string sent = reply.RequestMessage?.Headers.Authorization?.Parameter;
            _token = null;
            if (!_over && sent != null && (Token == null || Token == sent)) ClosingBanner.ShowOut(reply);
        }

        /// <summary>Everything asked of the server goes through here, so all of it's timed.</summary>
        async Task<HttpResponseMessage> Deliver(HttpRequestMessage request)
        {
            var reply = await Time(request);
            ClosingBanner.Heard(reply); // the server's countdown, if it's stopping
            return reply;
        }

        /// <summary>It stops the clock wherever the answer comes in, instead of waiting for the game's next frame, or a slow PC would look like a slow connection.</summary>
        async Task<HttpResponseMessage> Time(HttpRequestMessage request)
        {
            var asked = Link.Ask();
            try
            {
                var reply = await _http.SendAsync(request).ConfigureAwait(false);
                Link.Heard(asked, reply);
                return reply;
            }
            catch (Exception e) when (!_over && Unreachable(e))
            {
                Link.Lose(asked);
                throw;
            }
        }

        /// <summary>Asks the server who we are. Throws HttpRequestException or OperationCanceledException if it can't be reached.</summary>
        /// <param name="playing">Takes a place on the street, if there's room. Full says whether there was.</param>
        public async Task Check(bool playing = false)
        {
            string token = Token;
            using var reply = await Send(HttpMethod.Get, playing ? "/me?playing=true" : "/me", token);
            Name = null;
            if (reply.StatusCode == HttpStatusCode.Unauthorized)
            {
                if (token != null) Forget();
                return;
            }
            ServerError.Check(reply);
            var me = JsonUtility.FromJson<Me>(await reply.Content.ReadAsStringAsync());
            Name = me.name;
            Id = me.id;
            IsOperator = me.@operator;
            CanWatch = me.watch;
            Unnamed = me.unnamed;
            Full = me.full;
            Locked = me.locked;
            CanBuy = me.buy;
            (HomeOutfit, JobOutfit, Van, Voice) = (me.home, me.job, me.van, me.voice);
        }

        /// <summary>This server keeps skins, vans and mohawks for people with premium, and they haven't got it.</summary>
        public bool Locked { get; private set; }

        /// <summary>This server checks itch.io for people who bought the game.</summary>
        public bool CanBuy { get; private set; }

        /// <summary>What they've picked to wear, or empty until they do.</summary>
        public string HomeOutfit { get; private set; }
        public string JobOutfit { get; private set; }
        public string Van { get; private set; }
        public string Voice { get; private set; }

        public Task PickOutfits(string home, string job, string van, string voice) => Ask(HttpMethod.Post, "/me/outfits", JsonUtility.ToJson(new OutfitsIn { home = home, job = job, van = van, voice = voice }));

        /// <summary>Takes a name for good, for somebody who hasn't got one of their own. Refused if it's no good.</summary>
        public async Task PickName(string name)
        {
            using var reply = await Send(HttpMethod.Post, "/me/name", Token, JsonUtility.ToJson(new NameIn { name = name }));
            if (reply.StatusCode == HttpStatusCode.BadRequest) throw new Refused((await reply.Content.ReadAsStringAsync()).Trim('"'));
            ServerError.Check(reply);
            await Check();
        }

        /// <summary>What a server says about itself before anybody signs in.</summary>
        [Serializable]
        public sealed class Welcome
        {
            public string game, name;
            public string[] signin = Array.Empty<string>();
            public bool watched;
            public int startingCash = Rules.Shop.StartingCash, paycheck = Rules.Shop.Paycheck, policePercent = 100;
            public bool HasOwnRules => startingCash != Rules.Shop.StartingCash || paycheck != Rules.Shop.Paycheck || policePercent != 100;
        }

        /// <summary>Asks the server what it is. Refused if there's something at that address, and it isn't one of these.</summary>
        public async Task<Welcome> Hello()
        {
            using var reply = await Send(HttpMethod.Get, "/hello", null);
            // Servers from before there was any choice of them don't know the question. They take Discord and Google.
            if (reply.StatusCode == HttpStatusCode.NotFound) return new Welcome { signin = new[] { "discord", "google" } };
            if (ServerError.IsPassing((int)reply.StatusCode)) ServerError.Check(reply);
            Welcome found = null;
            if (reply.IsSuccessStatusCode)
            {
                try
                {
                    found = JsonUtility.FromJson<Welcome>(await reply.Content.ReadAsStringAsync());
                }
                catch (ArgumentException)
                {
                }
            }
            if (found?.game != "While You Were Out") throw new Refused("That isn't a While You Were Out server.");
            found.signin ??= Array.Empty<string>();
            return found;
        }

        /// <summary>
        /// Signs in with this game's key for this server. False if the server doesn't know the key yet, and wants a name
        /// to go with it.
        /// </summary>
        public async Task<bool> SignInWithKey(string key, string name)
        {
            using var reply = await Send(HttpMethod.Post, "/session/key", null, JsonUtility.ToJson(new KeyIn { key = key, name = name ?? "" }));
            if (reply.StatusCode == HttpStatusCode.NotFound) return false;
            if (reply.StatusCode == HttpStatusCode.BadRequest) throw new Refused((await reply.Content.ReadAsStringAsync()).Trim('"'));
            ServerError.Check(reply);
            Keep(JsonUtility.FromJson<Session>(await reply.Content.ReadAsStringAsync()).token);
            await Check();
            return true;
        }

        /// <summary>The server understood, and said no. The message says why.</summary>
        public sealed class Refused : Exception
        {
            public Refused(string why) : base(why) { }
        }

        /// <summary>Things have changed on the server since this game last looked.</summary>
        public sealed class OutOfDate : Exception { }

        /// <summary>What to tell the player about something that went wrong talking to the server. Never the error's own words.</summary>
        public static string Explain(Exception e) =>
            e is Refused ? e.Message // the server's own words, written for players
            : e is ServerError error ? error.Explanation
            : e is SavingNote.StillSaving ? "Still saving your house. Try again in a moment."
            : e is OutOfDate ? "Something changed on the server since you last looked. Try that again."
            : e is FormatException ? "This version of the game can't read that. Is it up to date?"
            : "Can't reach the server.";

        /// <summary>True for the errors that mean nothing came of asking the server: there was no answer, or it was a ServerError.</summary>
        public static bool Unreachable(Exception e) => e is HttpRequestException || e is OperationCanceledException || e is ObjectDisposedException;

        /// <summary>Says who's asking, on something for the server the game came with. If they're signed in anywhere else, that's not for this one to know.</summary>
        public static void SignFor(HttpRequestMessage request)
        {
            request.Headers.Add(ClosingBanner.VersionHeader, Version ?? Application.version);
            if (Current is { } on && on.At.Address == Server && on.Token is { } token) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        /// <summary>Asks the server for something as whoever's signed in, and returns its answer.</summary>
        public async Task<string> Ask(HttpMethod method, string path, string json = null)
        {
            using var reply = await Send(method, path, Token, json);
            string answer = await reply.Content.ReadAsStringAsync();
            if (reply.StatusCode == HttpStatusCode.Unauthorized)
            {
                ShownOut(reply);
                throw new Refused("You're not signed in any more. Restart the game to sign in.");
            }
            if (reply.StatusCode == HttpStatusCode.BadRequest) throw new Refused(answer.Trim('"'));
            if (reply.StatusCode == HttpStatusCode.Conflict) throw new OutOfDate();
            ServerError.Check(reply);
            return answer;
        }

        /// <summary>Sends bytes as they are, like a photo, and gets bytes back. Null for something that isn't there.</summary>
        public async Task<byte[]> AskBytes(HttpMethod method, string path, byte[] body = null)
        {
            var request = new HttpRequestMessage(method, _server + path);
            if (Token is { } token) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (body != null) request.Content = new ByteArrayContent(body);
            using var reply = await Deliver(request);
            if (reply.StatusCode == HttpStatusCode.NotFound) return null;
            if (reply.StatusCode == HttpStatusCode.Unauthorized)
            {
                ShownOut(reply);
                throw new Refused("You're not signed in any more. Restart the game to sign in.");
            }
            if (reply.StatusCode == HttpStatusCode.BadRequest) throw new Refused((await reply.Content.ReadAsStringAsync()).Trim('"'));
            ServerError.Check(reply);
            return await reply.Content.ReadAsByteArrayAsync();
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
            ServerError.Check(reply);
            cancel.ThrowIfCancellationRequested();
            Keep(JsonUtility.FromJson<Session>(await reply.Content.ReadAsStringAsync()).token);
            await Check();
        }

        /// <summary>Forgets the sign-in here even if the server can't be told.</summary>
        public async Task SignOut()
        {
            string token = Token;
            Forget();
            Name = null;
            if (token == null) return;
            using var reply = await Send(HttpMethod.Delete, "/session", token);
        }

        [Serializable] sealed class GoneText { public string name; }

        /// <summary>Deletes their account, and everything on this server that's theirs. They have to type their name.</summary>
        public async Task DeleteAccount(string typed)
        {
            await Ask(HttpMethod.Post, "/me/delete", JsonUtility.ToJson(new GoneText { name = typed }));
            Forget();
            Name = null;
        }

        async Task<HttpResponseMessage> Send(HttpMethod method, string path, string token, string json = null)
        {
            var request = new HttpRequestMessage(method, _server + path);
            if (token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (json != null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            return await Deliver(request);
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
        [Serializable] sealed class Me { public long id; public string name; public bool @operator, watch, unnamed, full, locked, buy; public string home, job, van, voice; }
        [Serializable] sealed class OutfitsIn { public string home, job, van, voice; }
        [Serializable] sealed class NameIn { public string name; }
        [Serializable] sealed class KeyIn { public string key, name; }
        [Serializable] sealed class Session { public string token; }
        [Serializable] sealed class TradeIn { public string code, verifier; }
#pragma warning restore 0649
    }
}
