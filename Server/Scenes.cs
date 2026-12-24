using System.Collections.Concurrent;
using System.Globalization;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// What a lot is like after the last burglar, for the next one. Nothing's fresh: what went is gone till it's restocked,
/// an alarm that's going is still going, and once the police have been the front door's taped off till somebody opens it.
/// (Issue 34, step 1 of docs/plan-shared-world.md)
/// </summary>
public sealed class Scenes
{
    /// <summary>How long, in seconds, before something stolen from a shop or a house nobody owns is back. Each thing picks its own time in here.</summary>
    public const int BackSoonest = 30 * 60, BackLatest = 60 * 60;

    public sealed class Scene
    {
        /// <summary>What went, by <see cref="KeyOf"/>, and when it's back, in Unix seconds.</summary>
        public readonly Dictionary<string, long> Gone = [];

        /// <summary>When the alarm went off and when the police get there, in Unix seconds, or 0.</summary>
        public long Alarm, Police;

        /// <summary>The police have been, and crossed the front door off. It's only for looks: it doesn't keep anybody out.</summary>
        public bool Taped => TapedAt != 0;

        /// <summary>When they did, in Unix seconds, or 0. Ones from before this was kept say 1, which is long enough ago.</summary>
        public long TapedAt;

        /// <summary>A number for how its doors and windows were left, so a game knows when to ask again. 0 if they're all as they were built.</summary>
        public int Marks;

        /// <summary>Doors, windows and the rest as the last burglar left them, and when. (Step 2)</summary>
        public Dictionary<string, EntityState> Left = [];
        public long LeftAt;

        /// <summary>Where there's no player to fix it: when each broken thing's put right, by its key in Left. (Issues 75 and 87)</summary>
        public readonly Dictionary<string, long> Mends = [];

        /// <summary>When each thing was last put right here, for a job that started before that and still has it broken. Not kept over a restart.</summary>
        public readonly Dictionary<string, long> Mended = [];

        /// <summary>Dead burglars' tools, which stay until somebody takes them.</summary>
        public string Tools = "";

        /// <summary>When to ask again whether anybody's coming home here, so it isn't asked every time.</summary>
        public long AskAgain;

        public bool IsHot => Police > Database.Now;
    }

    readonly Database _database;
    readonly ConcurrentDictionary<int, Scene> _lots = new();

    /// <summary>Whether there's no player to come home to a lot. Filled in by Robberies.</summary>
    public Func<int, bool> IsNobodys = _ => false;

    /// <summary>The shops that are being robbed right now, which are shut till it's over. Filled in by Robberies.</summary>
    public Func<HashSet<int>> ShutNow = () => [];

    /// <summary>How long the tape stays up where nobody's coming home to take it down, in seconds.</summary>
    public const int TapeLasts = 4 * 60 * 60;

    /// <summary>Somebody should look at this lot again. The street hears about it with the next walkers.</summary>
    public Action<int> Changed = _ => { };

    public Scenes(Database database)
    {
        _database = database;
        database.Run("CREATE TABLE IF NOT EXISTS lot_scenes (lot INTEGER PRIMARY KEY, gone TEXT NOT NULL, alarm INTEGER NOT NULL, police INTEGER NOT NULL, taped INTEGER NOT NULL, left TEXT NOT NULL DEFAULT '', left_at INTEGER NOT NULL DEFAULT 0, tools TEXT NOT NULL DEFAULT '')", c => c.ExecuteNonQuery());
        if (database.Run("SELECT COUNT(*) FROM pragma_table_info('lot_scenes') WHERE name = 'tools'", c => (long)c.ExecuteScalar()!) == 0)
            database.Run("ALTER TABLE lot_scenes ADD COLUMN tools TEXT NOT NULL DEFAULT ''", c => c.ExecuteNonQuery());
        if (database.Run("SELECT COUNT(*) FROM pragma_table_info('lot_scenes') WHERE name = 'mends'", c => (long)c.ExecuteScalar()!) == 0)
            database.Run("ALTER TABLE lot_scenes ADD COLUMN mends TEXT NOT NULL DEFAULT ''", c => c.ExecuteNonQuery());
        database.Run("SELECT lot, gone, alarm, police, taped, left, left_at, tools, mends FROM lot_scenes", c =>
        {
            using var row = c.ExecuteReader();
            while (row.Read())
            {
                var scene = new Scene { Alarm = row.GetInt64(2), Police = row.GetInt64(3), TapedAt = row.GetInt64(4), LeftAt = row.GetInt64(6), Tools = row.GetString(7) };
                foreach (var line in row.GetString(5).Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    var parts = line.Split('|');
                    if (parts.Length == 2) try { scene.Left[parts[0]] = StateText.Read(parts[1].Split(' '), 0); } catch (FormatException) { }
                }
                ReadTimes(row.GetString(1), scene.Gone);
                ReadTimes(row.GetString(8), scene.Mends);
                scene.Marks = MarksOf(scene);
                _lots[row.GetInt32(0)] = scene;
            }
            return 0;
        });
    }

    static void ReadTimes(string text, Dictionary<string, long> times)
    {
        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            int space = line.LastIndexOf(' ');
            if (space > 0 && long.TryParse(line[(space + 1)..], out long at)) times[line[..space]] = at;
        }
    }

    static string WriteTimes(Dictionary<string, long> times) => string.Join("\n", times.Select(t => $"{t.Key} {t.Value}"));

    /// <summary>The same thing in the same place, however the house gets built again.</summary>
    public static string KeyOf(LootDef loot) => string.Create(CultureInfo.InvariantCulture, $"{loot.Id}@{loot.Position.X:0.0},{loot.Position.Y:0.0},{loot.Position.Z:0.0}");

    /// <summary>The lot as it stands, with anything that's run out caught up: things that are back, and police who've been.</summary>
    public Scene Of(int lot)
    {
        var scene = _lots.GetOrAdd(lot, _ => new Scene());
        lock (scene)
        {
            long now = Database.Now;
            bool changed = false;
            foreach (var back in scene.Gone.Where(g => g.Value <= now).Select(g => g.Key).ToList()) changed |= scene.Gone.Remove(back);
            if (scene.Left.Count > 0 && scene.LeftAt + BackLatest <= now && scene.Left.Any(l => !Leftovers.IsDamage(l.Key, l.Value)))
            {
                // Somebody's been round and put it straight. Anything broken stays broken until it's fixed.
                scene.Left = Leftovers.DamageIn(scene.Left);
                changed = true;
            }
            var mended = scene.Mends.Where(m => m.Value <= now).Select(m => m.Key).ToList();
            foreach (string key in mended)
            {
                scene.Mends.Remove(key);
                scene.Left.Remove(key);
                scene.Mended[key] = now;
            }
            if (mended.Count > 0)
            {
                changed = true;
                Changed(lot);
            }
            if (scene.Police != 0 && scene.Police <= now)
            {
                // The police came and went, and crossed the front door off on the way out.
                (scene.Alarm, scene.Police, scene.TapedAt) = (0, 0, scene.Police);
                changed = true;
                Changed(lot);
            }
            if (scene.Taped && scene.TapedAt + TapeLasts <= now && scene.AskAgain <= now)
            {
                scene.AskAgain = now + 60;
                if (IsNobodys(lot))
                {
                    scene.TapedAt = 0;
                    changed = true;
                    Changed(lot);
                }
            }
            if (changed) Save(lot, scene);
            return scene;
        }
    }

    /// <summary>Every lot that's been robbed since there were scenes.</summary>
    public IEnumerable<int> Known() => _lots.Keys;

    /// <summary>Takes out of a house what's still gone from it.</summary>
    public HouseLayout Strip(int lot, HouseLayout house)
    {
        var scene = Of(lot);
        lock (scene)
        {
            if (scene.Gone.Count == 0) return house;
            var gone = house.Loot.Where(l => !l.InVault && scene.Gone.ContainsKey(KeyOf(l))).ToList();
            foreach (var item in gone)
            {
                // Whatever was hidden in it went with it.
                house.Loot.RemoveAll(l => l.Inside == item);
                house.Loot.Remove(item);
            }
            return house;
        }
    }

    /// <summary>How the alarm stands for somebody walking in now, in seconds from now: when it went (0 or less) and when the police get there.</summary>
    public (float alarm, float police)? HotFor(int lot)
    {
        var scene = Of(lot);
        lock (scene)
        {
            if (!scene.IsHot) return null;
            long now = Database.Now;
            return (scene.Alarm - now, scene.Police - now);
        }
    }

    const int JustRobbed = 600; // seconds

    /// <summary>Whether somebody broke in there in the last few minutes, or the police are on their way.</summary>
    public bool WasJustRobbed(int lot)
    {
        var scene = Of(lot);
        lock (scene) return scene.IsHot || Database.Now - scene.LeftAt < JustRobbed;
    }

    /// <summary>After a job: what went that'll be back, and where the alarm and police were up to when it ended.</summary>
    public void After(int lot, DateTime started, BreakIn result, IEnumerable<LootDef> restocking)
    {
        var scene = Of(lot);
        lock (scene)
        {
            long start = new DateTimeOffset(started).ToUnixTimeSeconds(), now = Database.Now;
            foreach (var item in restocking) scene.Gone[KeyOf(item)] = now + Random.Shared.Next(BackSoonest, BackLatest);
            if (result.AlarmAt >= 0 && result.PoliceAt < float.MaxValue)
            {
                long police = start + (long)MathF.Ceiling(result.PoliceAt);
                if (result.Outcome == Outcome.Busted || police <= now)
                {
                    (scene.Alarm, scene.Police, scene.TapedAt) = (0, 0, now); // they're already here
                    Changed(lot);
                }
                else (scene.Alarm, scene.Police) = (Math.Min(now, start + (long)result.AlarmAt), police);
            }
            Save(lot, scene);
        }
    }

    /// <summary>What the last burglar left different, for the next job to start from.</summary>
    public IReadOnlyDictionary<string, EntityState> LeftIn(int lot)
    {
        var scene = Of(lot);
        lock (scene) return new Dictionary<string, EntityState>(scene.Left);
    }

    /// <summary>How a job left the place. It started from whatever was left before, so this is all of it.</summary>
    /// <param name="mends">There's no player to fix what's broken, so it gets fixed by itself.</param>
    /// <param name="started">When the job did. Whatever's been put right since then stays right.</param>
    public void Leave(int lot, Dictionary<string, EntityState> left, bool mends = false, DateTime? started = null)
    {
        var scene = Of(lot);
        lock (scene)
        {
            if (mends && started is { } since)
            {
                long began = new DateTimeOffset(since).ToUnixTimeSeconds();
                foreach (var (key, at) in scene.Mended) if (at > began && !scene.Left.ContainsKey(key)) left.Remove(key);
            }
            (scene.Left, scene.LeftAt) = (left, Database.Now);
            if (mends) PlanMending(scene);
            else scene.Mends.Clear();
            Save(lot, scene);
        }
    }

    /// <summary>For a lot with no player to fix it, robbed before anything there got fixed by itself.</summary>
    public void LeaveToMend(int lot)
    {
        var scene = Of(lot);
        lock (scene)
            if (PlanMending(scene)) Save(lot, scene);
    }

    /// <summary>
    /// Each broken thing's fixed, and each register and safe shut again, about when what was stolen is back. What was broken already keeps the time it had, or a place that's robbed
    /// every hour would never get fixed. True if anything changed.
    /// </summary>
    static bool PlanMending(Scene scene)
    {
        bool changed = false;
        foreach (string key in scene.Mends.Keys.Where(k => !scene.Left.ContainsKey(k)).ToList()) changed |= scene.Mends.Remove(key);
        foreach (string key in scene.Left.Where(l => MendsItself(l.Key, l.Value)).Select(l => l.Key)) changed |= scene.Mends.TryAdd(key, scene.LeftAt + Random.Shared.Next(BackSoonest, BackLatest));
        return changed;
    }

    /// <summary>Broken, or an open register, which used to stay empty for as long as people kept coming in. (Issues 73 and 75)</summary>
    static bool MendsItself(string key, EntityState state) => Leftovers.IsDamage(key, state) || Leftovers.KindOf(key) == EntityKind.Appliance && (state.State & Appliance.Open) != 0;

    /// <summary>The tools on the floor here, as ToolPile writes them.</summary>
    public string ToolsAt(int lot)
    {
        var scene = Of(lot);
        lock (scene) return scene.Tools;
    }

    public void KeepTools(int lot, string tools)
    {
        var scene = Of(lot);
        lock (scene)
        {
            if (scene.Tools == tools) return;
            scene.Tools = tools;
            Save(lot, scene);
        }
    }

    /// <summary>The owner's home, and has shut the doors and put things back. What's broken needs a hammer.</summary>
    public void Tidy(int lot)
    {
        if (!_lots.TryGetValue(lot, out var scene)) return;
        lock (scene)
        {
            var damage = Leftovers.DamageIn(scene.Left);
            if (damage.Count == scene.Left.Count && !scene.Taped && scene.Police == 0) return;
            // They've been in through the front door, and any police still on their way have nobody to come for.
            (scene.Left, scene.TapedAt, scene.Alarm, scene.Police) = (damage, 0, 0, 0);
            Save(lot, scene);
        }
    }

    /// <summary>What's broken here, waiting for its owner.</summary>
    public Dictionary<string, EntityState> DamageAt(int lot)
    {
        var scene = Of(lot);
        lock (scene) return Leftovers.DamageIn(scene.Left);
    }

    /// <summary>The owner fixed one broken thing. False if it wasn't broken, or wasn't there.</summary>
    public bool Repair(int lot, string key)
    {
        var scene = Of(lot);
        lock (scene)
        {
            if (!scene.Left.TryGetValue(key, out var state) || !Leftovers.IsDamage(key, state)) return false;
            scene.Left.Remove(key);
            scene.Mends.Remove(key);
            Save(lot, scene);
            return true;
        }
    }

    /// <summary>Nobody lives there any more, so whoever's next moves into a clean lot.</summary>
    public void Forget(int lot)
    {
        _lots.TryRemove(lot, out _);
        _database.Run("DELETE FROM lot_scenes WHERE lot = $lot", c => c.ExecuteNonQuery(), ("$lot", lot));
    }

    /// <summary>Somebody opened the front door and broke the tape across it.</summary>
    public void BreakTape(int lot)
    {
        var scene = Of(lot);
        lock (scene)
        {
            if (!scene.Taped) return;
            scene.TapedAt = 0;
            Save(lot, scene);
        }
        Changed(lot);
    }

    /// <summary>What can be seen from the street of how it was left: its doors and windows.</summary>
    static IEnumerable<KeyValuePair<string, EntityState>> OutsideIn(Scene scene) => scene.Left.Where(l => Leftovers.KindOf(l.Key) is EntityKind.Door or EntityKind.Window);

    /// <summary>The same for the same doors and windows, even after a restart.</summary>
    static int MarksOf(Scene scene)
    {
        uint hash = 2166136261;
        bool any = false;
        foreach (string line in OutsideIn(scene).Select(l => $"{l.Key}|{l.Value.State}").Order(StringComparer.Ordinal))
            foreach (char c in line + "\n") (hash, any) = ((hash ^ c) * 16777619, true);
        return any ? (int)(hash % int.MaxValue) + 1 : 0;
    }

    /// <summary>How the doors and windows here were left, out of the ones in this house, which is all of it that anybody's told about.</summary>
    public (int marks, Dictionary<string, EntityState> left) MarksOn(int lot, HouseLayout seen)
    {
        var scene = Of(lot);
        lock (scene)
        {
            var left = OutsideIn(scene).ToDictionary(l => l.Key, l => l.Value);
            return (scene.Marks, left.Count == 0 ? left : Leftovers.In(new BreakIn(seen), left));
        }
    }

    void Save(int lot, Scene scene)
    {
        scene.Marks = MarksOf(scene);
        Write(lot, scene);
    }

    void Write(int lot, Scene scene) => _database.Run(
        "INSERT OR REPLACE INTO lot_scenes (lot, gone, alarm, police, taped, left, left_at, tools, mends) VALUES ($lot, $gone, $alarm, $police, $taped, $left, $leftAt, $tools, $mends)", c => c.ExecuteNonQuery(),
        ("$lot", lot), ("$gone", WriteTimes(scene.Gone)), ("$alarm", scene.Alarm), ("$police", scene.Police), ("$taped", scene.TapedAt),
        ("$left", string.Join("\n", scene.Left.Select(l => $"{l.Key}|{StateText.Write(l.Value)}"))), ("$leftAt", scene.LeftAt), ("$tools", scene.Tools), ("$mends", WriteTimes(scene.Mends)));
}
