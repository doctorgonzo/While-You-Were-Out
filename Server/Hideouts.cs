using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Where our own burglars live: one each, in houses of ours that nobody has moved into. What they've stolen is in there until
/// somebody steals it from them.
/// </summary>
public sealed class Hideouts(Database database, Town town)
{
    /// <summary>The rest is kept, and turns up as these get taken.</summary>
    const int MostShown = 8;

    /// <summary>Something in there that was stolen: which one it is, and who from.</summary>
    public sealed record Stolen(long Id, string Item, long Victim);

    /// <summary>One of their houses as it is now. Where is the spot each of the stolen things is in.</summary>
    public sealed record Place(int Lot, Crook Who, string Live, string Outside, List<(Stolen thing, LootDef where)> Things)
    {
        /// <summary>Which of the things in this copy of the house are the stolen ones.</summary>
        public Dictionary<LootDef, Stolen> In(HouseLayout house)
        {
            var found = new Dictionary<LootDef, Stolen>();
            foreach (var (thing, where) in Things)
                if (house.Loot.Find(l => l.Id == where.Id && l.Inside == null && (l.Position - where.Position).Length() < 0.02f && !found.ContainsKey(l)) is { } here) found[here] = thing;
            return found;
        }
    }

    readonly Dictionary<int, (string key, Place place)> _places = [];

    /// <summary>All of them, with anybody whose house has been taken moved somewhere else first.</summary>
    public List<Place> All() => database.Remember<List<Place>>(("hideouts", DateTime.UtcNow.Ticks / TimeSpan.TicksPerMinute), () => // some of them are only around at some times of year
    {
        lock (_places)
        {
            var homes = Homes();
            return homes.Count == 0 ? [] : [.. homes.Select(h => PlaceOf(h.who, h.lot))];
        }
    });

    public Place? On(int lot) => All().Find(p => p.Lot == lot);

    public int? LotOf(int crook) => All().Find(p => p.Who.Id == crook)?.Lot;

    /// <summary>True if it was still there to take.</summary>
    public bool Take(long id) => database.Run("DELETE FROM hoards WHERE id = $id", c => c.ExecuteNonQuery(), ("$id", id)) > 0;

    List<(Crook who, int lot)> Homes()
    {
        var taken = Numbers("SELECT lot FROM houses UNION SELECT lot FROM shops");
        var holding = Numbers("SELECT DISTINCT crook FROM hoards");
        // The street's no longer than it would be without them.
        int lots = Patrols.SideOf(taken.DefaultIfEmpty(0).Max()) * 2;
        var free = Enumerable.Range(0, lots).Where(l => Business.On(l) == null && !taken.Contains(l)).ToHashSet();
        var now = database.Run("SELECT crook, lot FROM hideouts", command =>
        {
            using var row = command.ExecuteReader();
            var found = new Dictionary<int, int>();
            while (row.Read()) found[row.GetInt32(0)] = row.GetInt32(1);
            return found;
        });
        var homes = new List<(Crook, int)>();
        var moving = new List<Crook>();
        foreach (var who in Crook.All)
        {
            if ((town.BurglarHours == 0 || !who.HasHome(DateTime.UtcNow)) && !holding.Contains(who.Id)) continue; // whoever runs this server doesn't want them around, or it isn't his time of year
            if (now.TryGetValue(who.Id, out int lot) && free.Remove(lot)) homes.Add((who, lot));
            else moving.Add(who);
        }
        foreach (var who in moving)
        {
            if (free.Count == 0) break; // he'll find somewhere when there's room
            // New players get the lowest number that's free, so anywhere in the top half is likely to stay his.
            var choice = free.OrderDescending().Take((free.Count + 1) / 2).ToList();
            int lot = choice[Random.Shared.Next(choice.Count)];
            free.Remove(lot);
            database.Run("INSERT OR REPLACE INTO hideouts (crook, lot) VALUES ($crook, $lot)", c => c.ExecuteNonQuery(), ("$crook", who.Id), ("$lot", lot));
            homes.Add((who, lot));
        }
        return homes;
    }

    HashSet<int> Numbers(string sql) => database.Run(sql, command =>
    {
        using var row = command.ExecuteReader();
        var found = new HashSet<int>();
        while (row.Read()) found.Add(row.GetInt32(0));
        return found;
    });

    Place PlaceOf(Crook who, int lot)
    {
        var things = database.Run("SELECT id, item, victim FROM hoards WHERE crook = $crook ORDER BY id DESC LIMIT $most", command =>
        {
            using var row = command.ExecuteReader();
            var found = new List<Stolen>();
            while (row.Read()) found.Add(new Stolen(row.GetInt64(0), row.GetString(1), row.GetInt64(2)));
            return found;
        }, ("$crook", who.Id), ("$most", MostShown));
        things.Reverse();
        string key = $"{lot}: {string.Join(",", things.Select(t => t.Id))}";
        if (_places.TryGetValue(who.Id, out var known) && known.key == key) return known.place;
        var house = StandIns.For(lot);
        var put = Stash.Put(house, things.Select(t => t.Item));
        string live = HouseFile.Write(house);
        var place = new Place(lot, who, live, HouseFile.Write(Outside.Of(HouseFile.Read(live))), [.. things.Zip(put).Where(p => p.Second != null)]);
        _places[who.Id] = (key, place);
        return place;
    }
}
