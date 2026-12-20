using System;
using System.Text.RegularExpressions;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// Takes anything that could say who somebody is out of a crash report, before it's written down or sent. The game and the
    /// server both do it, so it isn't up to whoever's sending.
    /// </summary>
    public static class Scrub
    {
        public const int Longest = 24000;

        static readonly Regex
            Homes = new Regex(@"([A-Za-z]:[\\/]+Users[\\/]+|/(?:home|Users)/)[^\\/\r\n""'<>|]+", RegexOptions.IgnoreCase),
            Links = new Regex(@"\b[a-z][a-z0-9+.-]*://[^\s""'<>)]+", RegexOptions.IgnoreCase),
            Mail = new Regex(@"[^\s@""'<>(]+@[^\s@""'<>)]+\.[a-z]{2,}", RegexOptions.IgnoreCase),
            Addresses = new Regex(@"\b\d{1,3}(?:\.\d{1,3}){3}(?::\d+)?\b"),
            Tokens = new Regex(@"(?<![A-Za-z0-9_-])(?=[A-Za-z0-9_-]*\d)[A-Za-z0-9_-]{32,}"),
            Ids = new Regex(@"(?<![0-9A-Fa-fx])\d{15,}\b");

        public static string Clean(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            if (text.Length > Longest) text = text.Substring(0, Longest);
            text = Homes.Replace(text, "$1<somebody>");
            text = Links.Replace(text, "<address>");
            text = Mail.Replace(text, "<email>");
            text = Addresses.Replace(text, "<address>");
            text = Tokens.Replace(text, "<key>");
            text = Ids.Replace(text, "<id>");
            foreach (string name in new[] { Environment.UserName, Environment.MachineName })
                if (name != null && name.Length > 2) text = Regex.Replace(text, @"\b" + Regex.Escape(name) + @"\b", "<somebody>", RegexOptions.IgnoreCase);
            return text;
        }
    }
}
