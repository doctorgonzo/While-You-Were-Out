using System.Text.RegularExpressions;

namespace WhileYouWereOut.Server;

/// <summary>
/// Words that can't go in a crew's name, which strangers read in the newspaper, or in a player's, which they read on the crew board. It looks through the usual tricks: numbers for
/// letters, spaces and dots in between, and stretched-out letters. The short ones only count as whole words, so nobody's told
/// off for Scunthorpe or a cockatoo.
/// </summary>
public static class BadWords
{
    // Found anywhere, even in the middle of something.
    static readonly string[] Anywhere = ["nigger", "nigga", "faggot", "fuck", "shit", "cunt", "bitch", "whore", "retard", "tranny", "wetback", "kike", "hitler", "rapist", "pedophile", "blowjob", "asshole", "motherf"];

    // Only as a word on their own, or with an s.
    static readonly string[] Alone = ["fag", "spic", "chink", "gook", "coon", "paki", "dyke", "rape", "nazi", "kkk", "pedo", "cock", "dick", "pussy", "slut", "cum", "tits", "penis", "vagina", "wank", "twat"];

    static readonly string[] Fine = ["scunthorpe", "shiitake", "shitake", "therapist", "therapists"];

    static char Plain(char c) => char.ToLowerInvariant(c) switch
    {
        '0' => 'o', '1' or '!' or '|' => 'i', '3' => 'e', '4' or '@' => 'a', '5' or '$' => 's', '7' => 't', var other => other,
    };

    /// <summary>Each letter can be stretched out, so that doesn't hide it. A letter that's there twice has to be, so Niger's fine.</summary>
    static string Stretched(string word)
    {
        var pattern = new System.Text.StringBuilder();
        for (int i = 0, run; i < word.Length; i += run)
        {
            for (run = 1; i + run < word.Length && word[i + run] == word[i];) run++;
            pattern.Append(word[i]).Append('{').Append(run).Append(",}");
        }
        return pattern.ToString();
    }

    static readonly Regex Inside = new(string.Join('|', Anywhere.Select(Stretched)), RegexOptions.CultureInvariant),
        Whole = new($"^({string.Join('|', Alone.Select(Stretched))})s?$", RegexOptions.CultureInvariant);

    public static bool In(string name)
    {
        // Accents come off, so they don't hide anything either.
        string plain = string.Concat(name.Normalize(System.Text.NormalizationForm.FormKD)
            .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark).Select(Plain));
        var words = plain.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => string.Concat(w.Where(char.IsLetter))).Where(w => w.Length > 0).ToList();
        foreach (string word in words)
        {
            if (Fine.Contains(word)) continue;
            if (Inside.IsMatch(word) || Whole.IsMatch(word)) return true;
        }
        // One letter at a time: "f u c k".
        string spelled = string.Concat(words.Where(w => w.Length == 1));
        return Inside.IsMatch(spelled) || Whole.IsMatch(spelled);
    }
}
