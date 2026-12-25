namespace WhileYouWereOut.Server;

/// <summary>
/// What we watch to see whether crews are working out (docs/plan-crews.md): crews formed and how big, crew against solo pay per
/// person per hour, bails and leash kills, and how people found their crew. And how far new players get. Nothing in here says who anybody is.
/// </summary>
public sealed class Metrics(Database database)
{
    bool _ready;

    void Table()
    {
        if (_ready) return;
        database.Run("CREATE TABLE IF NOT EXISTS metrics (id INTEGER PRIMARY KEY, at INTEGER NOT NULL, kind TEXT NOT NULL, detail TEXT NOT NULL, amount INTEGER NOT NULL, people INTEGER NOT NULL, seconds REAL NOT NULL)",
            c => c.ExecuteNonQuery());
        _ready = true;
    }

    /// <param name="onlyTheDay">Keeps the day and not the time, which could be put next to when somebody signed up.</param>
    public void Note(string kind, string detail = "", long amount = 0, int people = 1, double seconds = 0, bool onlyTheDay = false)
    {
        lock (database.Changing)
        {
            Table();
            database.Run("INSERT INTO metrics (at, kind, detail, amount, people, seconds) VALUES ($at, $kind, $detail, $amount, $people, $seconds)", c => c.ExecuteNonQuery(),
                ("$at", onlyTheDay ? Database.Now - Database.Now % 86400 : Database.Now), ("$kind", kind), ("$detail", detail), ("$amount", amount), ("$people", people), ("$seconds", seconds));
        }
    }

    /// <summary>The last so many days of it, added up.</summary>
    public object Summary(int days)
    {
        lock (database.Changing)
        {
            Table();
            long since = Database.Now - days * 86400L;
            List<(string kind, string detail, long amount, int people, double seconds)> rows = database.Run("SELECT kind, detail, amount, people, seconds FROM metrics WHERE at > $since", c =>
            {
                var list = new List<(string, string, long, int, double)>();
                using var row = c.ExecuteReader();
                while (row.Read()) list.Add((row.GetString(0), row.GetString(1), row.GetInt64(2), (int)row.GetInt64(3), row.GetDouble(4)));
                return list;
            }, ("$since", since));
            double PerHour(string detail)
            {
                var jobs = rows.Where(r => r.kind == "job" && r.detail == detail).ToList();
                double hours = jobs.Sum(r => r.seconds) / 3600;
                return hours <= 0 ? 0 : Math.Round(jobs.Sum(r => (double)r.amount / r.people) / hours);
            }
            return new
            {
                days,
                crewsFormed = rows.Count(r => r.kind == "formed"),
                biggest = rows.Where(r => r.kind == "joined").GroupBy(r => r.people).OrderBy(g => g.Key).ToDictionary(g => g.Key.ToString(), g => g.Count()),
                joinedBy = rows.Where(r => r.kind == "joined").GroupBy(r => r.detail).ToDictionary(g => g.Key, g => g.Count()),
                payPerPersonPerHour = new { crew = PerHour("crew"), solo = PerHour("solo") },
                jobs = new { crew = rows.Count(r => r.kind == "job" && r.detail == "crew"), solo = rows.Count(r => r.kind == "job" && r.detail == "solo") },
                bails = rows.Count(r => r.kind == "bail"),
                leashKills = rows.Count(r => r.kind == "leash"),
                newPlayers = NewPlayers.Steps.Select(s => new { step = s, count = rows.Count(r => r.kind == "step" && r.detail == s) }),
            };
        }
    }
}
