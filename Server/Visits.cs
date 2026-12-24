using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Sends our own burglars round to people's houses while they're out, so there's a tape to come home to even when nobody
/// else is playing. Each one is a real break-in with a Referee watching, over in the moment it takes to work out.
/// </summary>
public sealed partial class Robberies
{
    const int MostWhileAway = 3; // visits in a row, for somebody who hasn't been home since
    const float TooNear = 70; // meters. Nobody should see their own front door open by itself. Where they left their van doesn't matter (Issue 70)

    /// <summary>On a robbery, ours are whoever has a number below zero.</summary>
    internal static long IdOf(Crook who) => -who.Id;

    Task _visiting = Task.CompletedTask;

    void SendSomebody(CancellationToken stopping)
    {
        if (_town.BurglarHours == 0 || !_visiting.IsCompleted) return;
        _visiting = Task.Run(() =>
        {
            // Each house on its own, so one he can't manage doesn't stop him going to all the rest.
            foreach (var row in _houses.Built())
            {
                if (stopping.IsCancellationRequested) return;
                try
                {
                    if (IsDue(row.Account)) Visit(row.Account, row.Lot);
                }
                catch (Exception e)
                {
                    Terminal.Say("ERROR", $"lot {row.Lot}  one of our burglars got lost: {e}", Shade.Warn);
                    Reports.Own("One of our burglars got lost", e);
                    PutOff(row.Account);
                }
            }
        }, stopping);
    }

    /// <summary>Between 5/6 and 7/6 of the usual wait, so nobody can set a clock by it.</summary>
    long NextTime() => Database.Now + (long)(_town.BurglarHours * 3600 * (5 + 2 * Random.Shared.NextDouble()) / 6);

    void SetNext(long account, long next, int waiting) => _database.Run("INSERT OR REPLACE INTO visits (account, next, waiting) VALUES ($account, $next, $waiting)",
        c => c.ExecuteNonQuery(), ("$account", account), ("$next", next), ("$waiting", waiting));

    /// <summary>Tries that house again the next time it would have come round, not every half minute.</summary>
    void PutOff(long account)
    {
        try
        {
            _database.Run("UPDATE visits SET next = $next WHERE account = $account", c => c.ExecuteNonQuery(), ("$account", account), ("$next", NextTime()));
        }
        catch (Exception)
        {
        }
    }

    bool IsDue(long account)
    {
        var (next, waiting) = _database.Run("SELECT next, waiting FROM visits WHERE account = $account", command =>
        {
            using var row = command.ExecuteReader();
            return row.Read() ? (row.GetInt64(0), row.GetInt32(1)) : (-1L, 0);
        }, ("$account", account));
        if (next < 0)
        {
            // Somebody who's never been robbed doesn't have to wait a day to find out what it's like.
            bool isNew = _database.Run("SELECT COUNT(*) FROM robberies WHERE owner = $owner", c => (long)c.ExecuteScalar()!, ("$owner", account)) == 0;
            SetNext(account, _town.BurglarsHurry ? Database.Now : isNew ? Database.Now + Random.Shared.Next(15 * 60, 30 * 60) : NextTime(), 0);
            return false;
        }
        if (Database.Now < next || waiting >= MostWhileAway) return false;
        // A real one has been today, and that's enough.
        if (_database.Run("SELECT COUNT(*) FROM robberies WHERE owner = $owner AND robber > 0 AND at > $since", c => (long)c.ExecuteScalar()!, ("$owner", account), ("$since", Database.Now - _town.BurglarHours * 3600L)) == 0) return true;
        SetNext(account, NextTime(), waiting);
        return false;
    }

    /// <summary>They've come home, so it counts from the start again.</summary>
    void HasComeHome(long account) => _database.Run("UPDATE visits SET waiting = 0 WHERE account = $account AND waiting > 0", c => c.ExecuteNonQuery(), ("$account", account));

    void Visit(long owner, int lot)
    {
        bool isFirst = _database.Run("SELECT COUNT(*) FROM robberies WHERE owner = $owner", c => (long)c.ExecuteScalar()!, ("$owner", owner)) == 0;
        var who = Crook.All.FirstOrDefault(c => c.Id == _town.TestBurglar) ?? (!isFirst && KrampusComes(owner) ? Crook.Krampus : Crook.Next(DateTime.UtcNow, isFirst, Random.Shared));
        Job job;
        lock (_starting)
        {
            // If it isn't a good moment, he'll try again in a bit.
            if (_houses.OnLot(lot) is not { Shop: null, Live: { } live, IsTaped: false } row || row.Account != owner || IsIn(owner, lot) || IsBeingRobbed(lot) || _walkers.IsNear(owner, lot, TooNear, orVan: false)) return;
            var layout = HouseFile.Read(live);
            layout.VaultCash = _money.VaultOf(owner);
            layout.Settle();
            float hour = Town.Hour;
            bool disarmed = row.Disarmed && layout.HasAlarmPanel;
            job = new Job
            {
                Id = Accounts.NewSecret(), Robber = IdOf(who), RobberName = who.Name + ", one of ours", Owner = owner, OwnerName = $"{row.Name}#{owner}", Lot = lot, House = live, Hour = hour, Outfit = who.Outfit, AtOnce = true,
                Referee = new Referee(layout, false, hour, who.Tools, Police.Response(lot, Random.Shared.NextDouble()) * _town.Police, false, disarmed),
            };
            job.Referee.Job.StartedAt = Town.Began(job.Started);
            PutOnStreet(job.Referee.Job, lot, _houses.PerSide(), hour);
            job.Whose = _houses.WhoseIn(owner, job.Referee.Job.House);
            _jobs[job.Id] = job;
            Terminal.Say("HEIST", $"lot {lot} ► {job.RobberName}, is breaking into {job.OwnerName}'s house{(disarmed ? ". THE ALARM WAS LEFT ON HOME" : "")}", Shade.Loud);
            _database.Run("INSERT OR REPLACE INTO visits (account, next, waiting) VALUES ($account, $next, COALESCE((SELECT waiting FROM visits WHERE account = $account), 0) + 1)",
                c => c.ExecuteNonQuery(), ("$account", owner), ("$next", NextTime()));
        }
        lock (job.Gate)
        {
            try
            {
                var burglar = Burglar.Rob(who, job.Referee, Random.Shared.Next(), LessonsOf(who, owner));
                job.Reports.Append(burglar.Reports);
                End(job);
                foreach (var tile in burglar.Learned)
                    _database.Run("INSERT OR IGNORE INTO lessons (account, crook, x, z, y) VALUES ($account, $crook, $x, $z, $y)", c => c.ExecuteNonQuery(), ("$account", owner), ("$crook", who.Id), ("$x", tile.X), ("$z", tile.Z), ("$y", tile.Y));
                if (who.IsMonster) AfterKrampus(owner, lot, job);
                // If the police got him, they put it all back.
                if ((who.MessesAbout || who.Lingers) && job.Referee.Job.Outcome != Outcome.Busted && _houses.LeaveMess(owner, lot, job.Referee.Job)) Terminal.Say("HEIST", $"lot {lot}  {job.RobberName}, left a mess");
            }
            finally
            {
                job.AtOnce = false;
                job.Ended = true; // whatever happens, nobody's locked out of their own house
            }
        }
    }

    long VisitsFrom(Crook who, long owner, DateTime since) => _database.Run("SELECT COUNT(*) FROM robberies WHERE owner = $owner AND robber = $robber AND at >= $since",
        c => (long)c.ExecuteScalar()!, ("$owner", owner), ("$robber", IdOf(who)), ("$since", new DateTimeOffset(since).ToUnixTimeSeconds()));

    /// <summary>Once each December, after dark, and only for somebody who's been robbing.</summary>
    bool KrampusComes(long owner)
    {
        var (now, who) = (DateTime.UtcNow, Crook.Krampus);
        return who.IsAround(now) && Patrols.IsDark(Town.Hour) && Random.Shared.NextDouble() < Crook.KrampusShare(_money.RobbedSince(owner, Season.Began(now))) && VisitsFrom(who, owner, Season.Began(now)) == 0;
    }

    /// <summary>Coal and a card if he got away with something, and his basket if he didn't get away at all.</summary>
    void AfterKrampus(long owner, int lot, Job job)
    {
        var done = job.Referee.Job;
        if (done.Outcome == Outcome.Escaped && _houses.LeaveCoal(owner, lot, [.. done.Stolen])) Terminal.Say("HEIST", $"lot {lot}  {job.RobberName}, left coal");
        if (done.Outcome != Outcome.Died) return;
        // One to a customer, however many Decembers they get him.
        if (_database.Run("SELECT COUNT(*) FROM robberies WHERE owner = $owner AND robber = $robber AND outcome = 'Died'", c => (long)c.ExecuteScalar()!, ("$owner", owner), ("$robber", job.Robber)) != 1) return;
        _money.Win(owner, Catalog.KrampusBasket, "Your house got Krampus. His basket's in storage, and it's yours.");
        Terminal.Say("HEIST", $"lot {lot}  {job.OwnerName} got Krampus, and has his basket", Shade.Loud);
    }

    /// <summary>The traps that have already got him in this house.</summary>
    List<Tile> LessonsOf(Crook who, long owner) => _database.Run("SELECT x, z, y FROM lessons WHERE account = $account AND crook = $crook", command =>
    {
        var tiles = new List<Tile>();
        using var row = command.ExecuteReader();
        while (row.Read()) tiles.Add(new Tile(row.GetInt32(0), row.GetInt32(1), row.GetInt32(2)));
        return tiles;
    }, ("$account", owner), ("$crook", who.Id));

    /// <summary>What one of ours got away with. It goes to his house, so somebody can go and take it back.</summary>
    void Hoard(Job job, LootDef item, long victim)
    {
        _database.Run("INSERT INTO hoards (crook, item, victim, at) VALUES ($crook, $item, $victim, $at)", c => c.ExecuteNonQuery(), ("$crook", -job.Robber), ("$item", item.Id), ("$victim", victim), ("$at", Database.Now));
        if (_hideouts.LotOf((int)-job.Robber) is { } lot) _houses.LooksDifferent(lot);
    }
}
