using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Where the crime's been. Every break-in counts against its street for a few hours, and the police send more cars to the ones that keep
/// getting it. It's settled as each shift starts, so everybody's game works out the same rounds. (docs/plan-cops.md)
/// </summary>
public sealed class Trouble
{
    /// <summary>Seconds a break-in counts for, and how long a house has before the next one there is another break-in and not the same one.</summary>
    public const int Remembered = 6 * 3600, SameOne = 600;

    /// <summary>Settled this long before a shift starts, so that everybody's heard by then.</summary>
    const int Early = 60;

    readonly Database _database;
    readonly Lock _gate = new();
    readonly Dictionary<long, string> _shifts = [];
    (long shift, string streets)[] _now = [];
    long _asked;

    public Trouble(Database database)
    {
        _database = database;
        database.Run("CREATE TABLE IF NOT EXISTS street_crimes (at INTEGER NOT NULL, lot INTEGER NOT NULL)", c => c.ExecuteNonQuery());
    }

    /// <summary>How bad that many break-ins make a street.</summary>
    public static int Worth(int crimes) => crimes >= 7 ? 3 : crimes >= 4 ? 2 : crimes >= 2 ? 1 : 0;

    public void Add(int lot)
    {
        long now = Database.Now;
        lock (_gate)
        {
            _database.Run("DELETE FROM street_crimes WHERE at < $old", c => c.ExecuteNonQuery(), ("$old", now - 4 * Remembered));
            _database.Run("INSERT INTO street_crimes (at, lot) SELECT $at, $lot WHERE NOT EXISTS (SELECT 1 FROM street_crimes WHERE lot = $lot AND at > $since)", c => c.ExecuteNonQuery(),
                ("$at", now), ("$lot", lot), ("$since", now - SameOne));
        }
    }

    /// <summary>Every shift anybody out there could have set out in, that had a bad street, and how bad each street was.</summary>
    public (long shift, string streets)[] For(Patrols patrols)
    {
        lock (_gate)
        {
            long now = Database.Now;
            if (now - _asked < 5) return _now;
            _asked = now;
            long last = Patrols.ShiftAt(DateTime.UtcNow.AddSeconds(Early)), first = last - patrols.ShiftsBack - 1;
            foreach (long old in _shifts.Keys.Where(s => s < first).ToList()) _shifts.Remove(old);
            for (long shift = first; shift <= last; shift++)
                if (!_shifts.ContainsKey(shift)) _shifts[shift] = At(shift);
            return _now = [.. _shifts.Where(s => s.Value.Length > 0).OrderBy(s => s.Key).Select(s => (s.Key, s.Value))];
        }
    }

    string At(long shift)
    {
        long until = Patrols.StartOf(shift) - Early;
        var crimes = _database.Run("SELECT lot FROM street_crimes WHERE at >= $from AND at < $until", c =>
        {
            var lots = new List<int>();
            using var row = c.ExecuteReader();
            while (row.Read()) lots.Add(row.GetInt32(0));
            return lots;
        }, ("$from", until - Remembered), ("$until", until));
        var streets = crimes.GroupBy(l => Road.StreetOfHouse(l / 2)).ToDictionary(g => g.Key, g => Worth(g.Count()));
        if (streets.Count == 0 || streets.Values.Max() == 0) return "";
        return string.Concat(Enumerable.Range(0, streets.Keys.Max() + 1).Select(s => streets.GetValueOrDefault(s)));
    }
}
