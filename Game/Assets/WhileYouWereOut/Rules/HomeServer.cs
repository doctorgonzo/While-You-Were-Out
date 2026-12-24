using System;
using System.Security.Cryptography;
using System.Text;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// The server a game comes with, as server.txt has it: its address, and after a space, what it was called before it moved, if it ever has.
    /// Players' keys go by the first name it had, so whoever signs in with one is still themselves at the new address. (0.9)
    /// </summary>
    public readonly struct HomeServer
    {
        public readonly string Address, KnownAs;

        HomeServer(string address, string knownAs) => (Address, KnownAs) = (address, knownAs);

        /// <summary>An address on its own is a server that's never moved.</summary>
        public static HomeServer Read(string text)
        {
            string[] words = (text ?? "").Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            string address = words.Length > 0 ? words[0].TrimEnd('/') : "";
            return new HomeServer(address, words.Length > 1 ? NameOf(words[1]) : NameOf(address));
        }

        /// <summary>What a server's called when it's first heard of: the address, without the http or anything after it.</summary>
        static string NameOf(string address) => Uri.TryCreate(address.TrimEnd('/'), UriKind.Absolute, out var uri) && uri.Authority.Length > 0 ? uri.Authority.ToLowerInvariant() : address.Contains("://") ? address : address.TrimEnd('/').ToLowerInvariant();

        /// <summary>The key one server knows somebody by, made from their own secret and what that server was called first. It's no use anywhere else.</summary>
        public static string KeyFor(string secret, string knownAs)
        {
            using var mac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
            return Convert.ToBase64String(mac.ComputeHash(Encoding.UTF8.GetBytes("While You Were Out\n" + knownAs))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        /// <summary>Why a game that comes with this can't follow one that came with that, or null. Everybody with a key would be a stranger there.</summary>
        public string WhyNotAfter(HomeServer last) => KnownAs == last.KnownAs ? null
            : $"the server's address changed, and everybody who signs in with a key would lose their house. Put its first name after the address in server.txt: \"{Address} {last.KnownAs}\"";
    }
}
