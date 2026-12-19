namespace WhileYouWereOut.Server;

/// <summary>
/// Who runs this server, from operators.txt beside the database. Each line is how somebody signs in, and the house number
/// they always get if they want one: "discord:1234 420". It goes by the account's id and never by its name, since names can be changed.
/// Operators are told who people are: on the street, and whose house is whose. Nobody else is.
/// </summary>
public sealed class Operators
{
    readonly Dictionary<string, int> _numbers = [];
    readonly string _path;
    readonly Lock _changing = new();

    public Operators(string path)
    {
        _path = path;
        if (!File.Exists(path)) return;
        foreach (string line in File.ReadLines(path))
        {
            var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0 || words[0].StartsWith('#')) continue;
            _numbers[words[0]] = words.Length > 1 && int.TryParse(words[1], out int number) ? number : 0;
        }
    }

    public int Count
    {
        get
        {
            lock (_changing) return _numbers.Count;
        }
    }

    public bool Has(string provider, string subject)
    {
        lock (_changing) return _numbers.ContainsKey($"{provider}:{subject}");
    }

    /// <summary>The number on their house, or 0 if it goes by where on the street it is.</summary>
    public int NumberOf(string provider, string subject)
    {
        lock (_changing) return _numbers.GetValueOrDefault($"{provider}:{subject}");
    }

    /// <summary>
    /// A server nobody runs yet goes to the first person who signs in from the PC it's on. False if somebody already has it,
    /// or it couldn't be written down.
    /// </summary>
    public bool Claim(string provider, string subject)
    {
        lock (_changing)
        {
            if (_numbers.Count > 0) return false;
            try
            {
                File.AppendAllText(_path, $"# Whoever runs this server. The first sign-in from this PC was written here.\n{provider}:{subject}\n");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return false;
            }
            _numbers[$"{provider}:{subject}"] = 0;
            return true;
        }
    }
}
