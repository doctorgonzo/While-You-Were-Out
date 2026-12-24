using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The servers this game knows, and which one it last played on. Also the game's own key: one secret, made here and
    /// kept in key.txt, from which every server gets a different key to know you by. Whoever runs one server never
    /// sees anything that works on another. Copying key.txt to another computer moves all of it there.
    /// </summary>
    public static class Servers
    {
        public sealed class Entry
        {
            /// <summary>What it was called when it was added. The key goes by this, so it's kept when the address changes.</summary>
            public string KnownAs;
            public string Address;

            /// <summary>The one the game came with.</summary>
            public bool BuiltIn;

            public string Host => Uri.TryCreate(Address, UriKind.Absolute, out var uri) ? uri.Authority : Address;

            /// <summary>Goes in front of the names of files kept for an account here, so two servers' accounts never share one.</summary>
            public string Prefix => BuiltIn ? "" : Short(KnownAs) + "-";
            // The editor keeps its own, so it can be one player and a built game on the same PC another. They share persistentDataPath.
            public string TokenPath => Path.Combine(Folder, (Application.isEditor ? "editor-" : "") + (BuiltIn ? "signin.txt" : $"signin-{Short(KnownAs)}.txt"));
        }

        static string ListPath => Path.Combine(Folder, "servers.txt");
        /// <summary>The whole account, for whoever plays without one anywhere else.</summary>
        public static string KeyPath => Path.Combine(Folder, "key.txt");

        /// <summary>The folder key.txt is in, and everything else the game keeps.</summary>
        public static string Folder => _folder ??= FindFolder();
        static string _folder;

        /// <summary>
        /// Who this window's playing as, for testing with several on one computer: started with "-as Amy", it keeps everything in
        /// a folder of its own, so it's somebody else. Only on a test server on this computer. Otherwise null.
        /// </summary>
        public static string PlayingAs { get; } = FindPlayingAs();

        static string FindPlayingAs()
        {
            string[] said = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(said, "-as");
            if (Application.isEditor || at < 0 || at + 1 >= said.Length || !said[at + 1].All(char.IsLetterOrDigit)) return null;
            return Uri.TryCreate(Environment.GetEnvironmentVariable("WYWO_SERVER"), UriKind.Absolute, out var server) && server.IsLoopback ? said[at + 1] : null;
        }

        static string FindFolder()
        {
            if (PlayingAs == null) return Application.persistentDataPath;
            string own = Path.Combine(Application.persistentDataPath, "testers", PlayingAs);
            Directory.CreateDirectory(own);
            return own;
        }

        static Entry BuiltIn()
        {
            string address = Online.Server;
            return new Entry { Address = address, KnownAs = Uri.TryCreate(address, UriKind.Absolute, out var uri) ? uri.Authority.ToLowerInvariant() : address, BuiltIn = true };
        }

        /// <summary>The one the game came with first, then the ones added since.</summary>
        public static List<Entry> All()
        {
            var all = new List<Entry> { BuiltIn() };
            foreach (var words in Lines())
                if (words[0] == "server" && words.Length == 3 && all.All(e => e.KnownAs != words[1])) all.Add(new Entry { KnownAs = words[1], Address = words[2] });
            return all;
        }

        /// <summary>The one played on last.</summary>
        public static Entry Current()
        {
            var all = All();
            string last = Lines().Where(w => w[0] == "current" && w.Length == 2).Select(w => w[1]).LastOrDefault();
            return all.Find(e => e.KnownAs == last) ?? all[0];
        }

        static IEnumerable<string[]> Lines()
        {
            try
            {
                return File.Exists(ListPath) ? File.ReadAllLines(ListPath).Select(l => l.Split(' ')).Where(w => w.Length > 1).ToList() : new List<string[]>();
            }
            catch (IOException)
            {
                return new List<string[]>();
            }
        }

        static void Save(List<Entry> all, Entry current)
        {
            var lines = all.Where(e => !e.BuiltIn).Select(e => $"server {e.KnownAs} {e.Address}").ToList();
            lines.Add("current " + current.KnownAs);
            File.WriteAllLines(ListPath, lines);
        }

        public static void Choose(Entry entry) => Save(All(), entry);

        /// <summary>Adds a server by its address, or finds it if it's known already. Null if that isn't an address.</summary>
        public static Entry Add(string typed)
        {
            if (Tidy(typed) is not string address) return null;
            var all = All();
            string knownAs = new Uri(address).Authority.ToLowerInvariant();
            var entry = all.Find(e => e.KnownAs == knownAs || e.Address == address);
            if (entry == null) all.Add(entry = new Entry { KnownAs = knownAs, Address = address });
            Save(all, entry);
            return entry;
        }

        /// <summary>The same server, somewhere new. It still knows you, because the key goes by what it was called first. False if that isn't an address.</summary>
        public static bool Move(Entry entry, string typed)
        {
            if (entry.BuiltIn || Tidy(typed) is not string address) return false;
            var all = All();
            if (all.Find(e => e.KnownAs == entry.KnownAs) is not { } kept) return false;
            entry.Address = kept.Address = address;
            Save(all, kept);
            return true;
        }

        public static void Forget(Entry entry)
        {
            if (entry.BuiltIn) return;
            var all = All();
            all.RemoveAll(e => e.KnownAs == entry.KnownAs);
            Save(all, all[0]);
            if (File.Exists(entry.TokenPath)) File.Delete(entry.TokenPath);
        }

        /// <summary>
        /// An address as somebody typed or pasted it. Without http in front, a name gets https, and a number, a port or
        /// a name on this network gets plain http, which is all a server at home has.
        /// </summary>
        static string Tidy(string typed)
        {
            string address = (typed ?? "").Trim().TrimEnd('/');
            if (address.Length == 0 || address.Any(char.IsWhiteSpace)) return null;
            if (!address.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !address.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                string host = address.Split('/')[0];
                bool plain = host.Contains(":") || !host.Contains(".") || host.All(c => char.IsDigit(c) || c == '.');
                address = (plain ? "http://" : "https://") + address;
            }
            if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme != "http" && uri.Scheme != "https" || uri.Host.Length == 0) return null;
            return uri.GetLeftPart(UriPartial.Authority).ToLowerInvariant();
        }

        /// <summary>The key this server knows you by. It's no use anywhere else.</summary>
        public static string KeyFor(Entry entry)
        {
            using var mac = new HMACSHA256(Encoding.UTF8.GetBytes(Secret()));
            return Base64Url(mac.ComputeHash(Encoding.UTF8.GetBytes("While You Were Out\n" + entry.KnownAs)));
        }

        /// <summary>True if this computer has a key already, which means somebody's played on it before.</summary>
        public static bool HasKey => File.Exists(KeyPath);

        static string Secret()
        {
            if (File.Exists(KeyPath) && File.ReadAllText(KeyPath).Trim() is { Length: >= 43 } kept) return kept;
            var bytes = new byte[32];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
            string made = Base64Url(bytes);
            File.WriteAllText(KeyPath, made);
            return made;
        }

        static string Short(string name)
        {
            using var sha = SHA256.Create();
            return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(name)).Take(6).Select(b => b.ToString("x2")));
        }

        static string Base64Url(byte[] bytes) => System.Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
