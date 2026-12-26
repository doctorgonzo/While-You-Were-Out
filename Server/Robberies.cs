using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Compression;
using System.Numerics;
using System.Text;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Break-ins as they happen. The burglar's game sends what they do, and a Referee here decides what comes
/// of it. An owner proving their own house goes through the same thing.
/// </summary>
public sealed partial class Robberies : BackgroundService
{
    static readonly TimeSpan Longest = TimeSpan.FromMinutes(20), GoneQuiet = TimeSpan.FromSeconds(45), CrewGoneQuiet = TimeSpan.FromSeconds(60), HomeLasts = TimeSpan.FromSeconds(50);
    const int LongestReport = 100_000;
    const float ShopDoor = 15; // meters from a shop you can still be, to buy at its counter: inside it, your spot stays at the door
    /// <summary>All that's kept of one break-in. A whole 20 minutes of it is about 5 million letters.</summary>
    const int MostReports = 8_000_000;
    const string Crowded = "It's crowded enough in there.";
    const float ConnectionSlack = 1.5f, OwnerGoneQuiet = 6;

    sealed class Job
    {
        public required string Id;
        public required long Robber; // below zero if it's one of ours
        public bool IsOurs => Robber < 0;
        public required string RobberName;
        public long? Owner;
        public Business? Shop; // if it's a shop of theirs, and not their house
        public string? OnNews; // the shop's name, if its cameras catching somebody is news
        public string? OwnerName;
        public int Shown, Refused; // how much of it the window has been told
        public required int Lot;
        public required Referee Referee;
        public required string House;
        public required float Hour;
        public readonly DateTime Started = DateTime.UtcNow;
        public DateTime Heard = DateTime.UtcNow;

        /// <summary>Only in there to buy something, or to look after it, or as a guest. (docs/plan-seamless.md, step 1)</summary>
        public bool Customer => Referee.Job.Robbers[Referee.Robber].Customer;
        public bool Turned = true; // it's been worked out what their robbing it means. A customer's hasn't
        public bool ShutOnThem; // they were only going shopping, and it shut as they got to the door
        public bool IsGuest; // round at a crewmate's when somebody broke in
        public DateTime? TurnedAt;
        public DateTime Began => TurnedAt ?? Started; // when they began robbing it

        /// <summary>What they've bought to eat since their game last said anything. Taking it here would mean waiting on the house with the money held.</summary>
        public readonly ConcurrentQueue<string> Bought = new();
        public readonly StringBuilder Reports = new();
        public int Number;
        public string Reply = "";
        public bool Ended, Settling; // and settling is while it's being worked out who lost what
        public volatile bool AtOnce; // one of ours, whose whole visit is being worked out this moment, with the gate held for all of it
        public string? Why; // if it was called off
        public bool HasSeat; // they've got a seat in the crew's van from sitting in it on this job
        public bool InRealVan; // they're sitting in the crew's van, and it's really outside (DrivingAway)
        public bool MayTakeWheel; // the leader's been arrested or quit, so whoever gets in the driver's seat leads
        public string? LastWord; // what their game's told next, if the crew's leader ended it
        public CrewJob? Crew; // their crew's part in it (crews)
        public int Cased; // seconds of police time from casing
        public IReadOnlyList<long> Shares => Crew?.Shares ?? []; // whoever was in their crew when the job started, who split what it gets (crews)
        public List<long> CasedBy = []; // whose photos went into it: theirs, and their crewmates' (crews)
        public Dictionary<LootDef, Hideouts.Stolen> Hoard = []; // the same, if it's one of our own burglars who stole them
        public EntityState[] Start = []; // how everything was when the house was built, before what the last burglar left (Issue 34)
        public string LeftOver = "";

        /// <summary>Everybody who was in on one break-in shares this, so the owner gets the one tape. (Issue 34, step 3.5)</summary>
        public Incident Together = new();

        /// <summary>The tape they're on, which only a crew shares. A stranger who comes in after somebody gets one that starts when they do.</summary>
        public Footage Film = new();

        /// <summary>Everybody in the one house shares it, so this is what they all lock. (Issue 34, step 3.2)</summary>
        public object Gate => Referee.Job;
        public Dictionary<LootDef, long> Whose = []; // the things in there that were stolen from somebody else

        // The owner, if they've walked in on it
        public required string Outfit; // what the burglar wore. It stays this way on the tape
        public bool OwnerIn;
        public bool TheyreOut; // one of ours lives there, and wasn't in when this started, so they could still come home to it
        public bool OwnerWasHome; // they were in the house when the burglar came, so they're in it wherever they were standing (Step 4)
        public DateTime OwnerHeard;
        public int OwnerNumber;
        public string OwnerReply = "";
    }

    public sealed record Report(int Number, string? Text);
    public sealed record AtHome(bool Home);
    public sealed record Relabel(string? Label, bool Binned, bool? Kept = null);

    readonly Database _database;
    readonly Accounts _accounts;
    readonly Houses _houses;
    readonly Walkers _walkers;
    readonly Money _money;
    readonly Casings _casings;
    readonly Cards _cards;
    readonly Town _town;
    readonly Shops _shops;
    readonly Hideouts _hideouts;
    readonly Scenes _scenes;
    readonly ConcurrentDictionary<long, DateTime> _watching = new();
    readonly ConcurrentDictionary<string, Job> _jobs = new();

    /// <summary>
    /// Lots with nobody in them that are still going: the police on their way or there. The last one out's job keeps the house, and it's
    /// caught up to now whenever somebody comes. (Issue 34, step 3.4)
    /// </summary>
    readonly ConcurrentDictionary<int, (Job job, DateTime upTo)> _live = new();

    /// <summary>The owner's back, and it's their house again, but the police who were there are still walking to their car. Only for showing them.</summary>
    readonly ConcurrentDictionary<int, (Job job, DateTime upTo)> _leaving = new();

    /// <summary>The police have nothing left to do on this lot. They don't vanish, they go.</summary>
    bool SendPoliceOff(int lot)
    {
        if (!_live.TryRemove(lot, out var live)) return false;
        lock (live.job.Gate)
            if (live.job.Referee.Job.SendCopsOff()) _leaving[lot] = live;
        return true;
    }

    /// <summary>Moves the ones who are leaving on to now, and forgets them once they've gone, or once somebody's robbing the place again.</summary>
    void WalkBack(int lot)
    {
        if (!_leaving.TryGetValue(lot, out var going)) return;
        lock (going.job.Gate)
        {
            var house = going.job.Referee.Job;
            var now = DateTime.UtcNow;
            house.Idle((float)Math.Min((now - going.upTo).TotalSeconds, 60));
            if (IsRunning(lot) || !house.SendCopsOff()) _leaving.TryRemove(lot, out _);
            else _leaving[lot] = (going.job, now);
        }
    }

    /// <summary>Somebody in the doorway, where the tape is.</summary>
    static bool ThroughTheTape(BreakIn house, int door)
    {
        var at = house.Doors[door].Center;
        return house.Robbers.Any(r => !r.Left && Vector2.Distance(new Vector2(house.States[r.Id].Position.X, house.States[r.Id].Position.Z), new Vector2(at.X, at.Z)) < TapeReach);
    }

    const float TapeReach = 0.8f;

    /// <summary>Every lot with the police there, and where each of them is. Empty lots are caught up first. (Issue 34, step 4)</summary>
    IEnumerable<(int lot, float time, EntityState[] cops, (EntityState at, string outfit, int can, long who)[] burglars, bool beeping, float sirens, int round, bool quiet, bool otherWay, int taken, int[] who, float[] spots)> PoliceOut()
    {
        foreach (int lot in _live.Keys) StillGoingOn(lot);
        foreach (int lot in _leaving.Keys) WalkBack(lot);
        var others = _live.Values.Concat(_leaving.Values).Select(l => l.job).ToList();
        var looking = new List<int>();
        var lots = _jobs.Values.Where(j => !j.Ended).Select(j => j.Referee.Job).Concat(others.Select(j => j.Referee.Job)).Distinct();
        foreach (var job in lots)
        {
            if (job.Proving) continue;
            var one = _jobs.Values.Concat(others).FirstOrDefault(j => j.Referee.Job == job);
            if (one == null || one.AtOnce) continue; // everybody's game asks this, and none of them can wait for that
            int lot = one.Lot;
            EntityState[] cops;
            float time;
            (EntityState, string, int, long)[] burglars;
            bool beeping, quiet, otherWay;
            float sirens;
            int round, taken;
            float[] spots;
            int[] who; // which officer each of them is, so nobody's taken for somebody else as they leave
            lock (job)
            {
                // The panel counting down, and then the police on their way: how long till they pull up, if they're near enough to hear.
                beeping = job.AlarmAt >= 0 && !job.HasCalled;
                if (job.OnBeat is { } beat) Brief(beat);
                sirens = job.CarIsComing ? Math.Max(0, job.PoliceAt - job.Time) : -1;
                (quiet, otherWay, taken) = (job.QuietPolice, job.Answering?.OtherWay == true, job.CarsTaken);
                spots = [job.SpotOf(0), job.SpotOf(1)];
                looking.AddRange(job.LookingOut);
                HoldUp(one, job);
                // Whoever left their round to come after them is last, and it's theirs that's stopped.
                round = job.BeatOut ? job.ChasedBy!.Value.Id : 0;
                who = Enumerable.Range(0, BreakIn.MostCops).Where(i => i == BreakIn.Beat ? job.BeatOut : job.IsCopOut(i)).ToArray();
                cops = who.Select(i =>
                {
                    // Off the ground while they're jumping a pit. Nobody watching knows there is one.
                    var cop = job.Cops[i];
                    cop.Position.Y += job.JumpOf(i);
                    return cop;
                }).ToArray();
                time = job.Time;
                // Everybody in on it, indoors too: the house's walls hide them from the street, and its windows don't. (Step 4)
                var outfits = _jobs.Values.Where(j => !j.Ended && j.Referee.Job == job).ToDictionary(j => j.Referee.Robber, j => j.Outfit);
                burglars = Enumerable.Range(0, job.Robbers.Count).Where(r => !job.Robbers[r].Left && outfits.ContainsKey(r))
                    .Select(r => (job.States[job.Robbers[r].Id], outfits[r], _walkers.CanOf(job.Robbers[r].Account), job.Robbers[r].Account)).ToArray();
            }
            if (cops.Length > 0 || burglars.Length > 0 || beeping || sirens >= 0) yield return (lot, time, cops, burglars, beeping, sirens, round, quiet, otherWay, taken, who, spots);
        }
        _lookingOut = [.. looking.Distinct()];
    }

    /// <summary>The job somebody's being arrested on right now, or null if they're caught anywhere else.</summary>
    Job? Losing(long account) => _jobs.Values.FirstOrDefault(j => j.Robber == account && j.Settling && !j.Referee.Job.Proving);

    /// <summary>The police car that came for them, on the map, which is about to leave with them in it. Null if there isn't one parked there, or it's by the jail already.</summary>
    (Vector2 at, float yaw, bool isSecond)? TakePoliceCar(long account)
    {
        if (Losing(account) is not { } job) return null;
        var house = job.Referee.Job;
        lock (house)
        {
            if (house.CarLeft is not { } car) return null;
            var at = Road.OutOfLot(job.Lot, car.at.X, car.at.Z);
            if (!JailRide.Needed(at)) return null;
            house.TakeCar(car.isSecond);
            return (at, (car.yaw + Road.Lot(job.Lot).yaw + 360) % 360, car.isSecond);
        }
    }

    /// <summary>Residents who've followed somebody out of the house, till they're back in it. PoliceOut has just caught the empty ones up.</summary>
    IEnumerable<(int lot, float time, EntityState at, string skin)> ResidentsOut()
    {
        foreach (var one in _jobs.Values.Where(j => !j.Ended).Concat(_live.Values.Select(l => l.job)).Where(j => !j.AtOnce && j.Referee.Job is { HasResident: true, Proving: false }).DistinctBy(j => j.Referee.Job))
        {
            var job = one.Referee.Job;
            (float, EntityState)? outside = null;
            lock (job)
                if (job.ResidentOut) outside = (job.Time, job.Other);
            if (outside is var (time, at)) yield return (one.Lot, time, at, Outfits.Resident(one.Lot));
        }
    }

    /// <summary>The dogs in houses that are being robbed, for anybody out on the street.</summary>
    IEnumerable<(int lot, EntityState dog)> DogsOnJobs()
    {
        foreach (var one in _jobs.Values.Where(j => !j.Ended && !j.Customer).Concat(_live.Values.Select(l => l.job)).Where(j => !j.AtOnce && j.Referee.Job is { HasDog: true, Proving: false }).DistinctBy(j => j.Referee.Job))
        {
            var job = one.Referee.Job;
            EntityState dog;
            lock (job) dog = job.Dog;
            if ((dog.State & (int)RobberFlags.Absent) == 0) yield return (one.Lot, dog);
        }
    }

    /// <summary>The houses with a neighbor at the window, because of whatever's going on by them. Never changed, only swapped for another.</summary>
    volatile int[] _lookingOut = [];
    public int[] LookingOutNow() => _lookingOut;

    /// <summary>Officers a break-in's held up, and how long they were behind on their round when it was heard, for Walls to pass on to the street.</summary>
    public readonly ConcurrentQueue<(int officer, float late)> HeldUp = new();

    /// <summary>Only while it's getting longer, or they'd never make it up. Called with the job held.</summary>
    void HoldUp(Job of, BreakIn job)
    {
        foreach (var (officer, late) in job.Lateness)
        {
            if (late <= of.Together.Held.GetValueOrDefault(officer)) continue;
            of.Together.Held[officer] = late;
            HeldUp.Enqueue((officer, late));
        }
    }

    /// <summary>The house still going on this lot, caught up to now, or null once it's settled down.</summary>
    Job? StillGoingOn(int lot)
    {
        if (!_live.TryGetValue(lot, out var live)) return null;
        lock (live.job.Gate)
        {
            var house = live.job.Referee.Job;
            var now = DateTime.UtcNow;
            house.Idle((float)Math.Min((now - live.upTo).TotalSeconds, 900));
            if (!house.StillGoing && !live.job.Together.Crews.Values.Any(c => c.Waits) || !house.Empty)
            {
                // Settled down: what the police left behind is how the next one finds it.
                if (house.Empty && live.job.Start.Length > 0) LeaveIt(lot, Leftovers.Take(house, live.job.Start), live.job.Started);
                _live.TryRemove(lot, out _);
                return null;
            }
            _live[lot] = (live.job, now);
            return live.job;
        }
    }
    readonly ConcurrentDictionary<long, DateTime> _home = new();
    /// <summary>When they last came to their own door and found somebody in there. Walking in on a burglar starts there, not from across town.</summary>
    readonly ConcurrentDictionary<long, DateTime> _atTheDoor = new();
    static readonly TimeSpan AtTheDoorLasts = TimeSpan.FromSeconds(30);
    /// <summary>When they last went out, and from where. The door gets said on the way out, and that can land after they've gone.</summary>
    readonly ConcurrentDictionary<long, (int lot, DateTime at)> _wentOut = new();
    /// <summary>Burglars who pulled up and left without going in, and where. Doing that over and over would bury the owner's tapes.</summary>
    readonly ConcurrentDictionary<(long robber, int lot), DateTime> _noShows = new();
    readonly bool _bodiesStay; // (Bodies)
    static readonly TimeSpan NoShowWait = TimeSpan.FromMinutes(2);
    const float JustShut = 20f / TownClock.DaySeconds * 24; // hours in town, for 20 seconds: how long ago a shop can have shut on somebody who asked to go shopping
    readonly ConcurrentDictionary<long, int> _lots = new(); // where everyone who's been home was: their house, or their shop
    readonly Lock _starting = new();

    readonly Faces _faces;

    public Robberies(Database database, Accounts accounts, Houses houses, Walkers walkers, Money money, Casings casings, Cards cards, Town town, Shops shops, Hideouts hideouts, Scenes scenes, Faces faces, IConfiguration settings)
    {
        _drivesAway = Town.IsOn(settings, "driveAway");
        _bodiesStay = Town.IsOn(settings, "bodiesStay");
        walkers.JobVan = JobVanOf;
        (_town, _shops, _hideouts, _scenes, _faces) = (town, shops, hideouts, scenes, faces);
        (_database, _accounts, _houses, _walkers, _money, _casings, _cards) = (database, accounts, houses, walkers, money, casings, cards);
        walkers.Police = PoliceOut;
        (walkers.ArrestedOn, walkers.TakePoliceCar) = (account => Losing(account)?.Lot ?? -1, TakePoliceCar);
        walkers.ResidentsOut = ResidentsOut;
        walkers.DogsOnJobs = DogsOnJobs;
        _trouble = new Trouble(database);
        walkers.IsShopping = account => _jobs.Values.Any(j => j.Robber == account && !j.Ended && j.Customer);
        walkers.CameOnFoot = account => _jobs.Values.Any(j => j.Robber == account && !j.Ended && j.Referee.Job.Robbers[j.Referee.Robber].OnFoot);
        walkers.IsBusy = account => IsHome(account) || _watching.TryGetValue(account, out var at) && DateTime.UtcNow - at < TimeSpan.FromSeconds(5) || _jobs.Values.Any(j => j.Owner == account && j.OwnerIn) || _jobs.Values.Any(j => j.Robber == account && !j.Ended) || IsWaitingToGoBack(account);
        walkers.BeltOf = money.BeltOf;
        walkers.HasDrone = money.HasDrone;
        walkers.CallOff = CallOff;
        walkers.HomeLot = account => IsHome(account) && _lots.TryGetValue(account, out int lot) ? lot : null;
        walkers.OwnLot = houses.LotOf;
        houses.IsBeingRobbed = lot => _jobs.Values.Any(j => j.Owner != null && j.Lot == lot && !j.Customer && (!j.Ended || j.Settling));
        scenes.IsNobodys = lot => houses.OnLot(lot) == null;
        houses.CanGoBack = CanGoBack;
        shops.LetIn = (account, lot) =>
        {
            lock (_starting)
            {
                if (!IsIn(account, lot) && !IsRunning(lot)) scenes.Tidy(lot);
                GoneIn(account, lot);
            }
        };
        // Until who's been arrested has been worked out too.
        money.IsStillOn = (incident, account) => _jobs.Values.Any(j => (!j.Ended || j.Settling) && !j.Customer && j.Together.Id == incident && j.Shares.Contains(account))
            || _live.Values.Any(l => l.job.Together.Id == incident && l.job.Together.Crews.Values.Any(c => c.Waits && c.Shares.Contains(account)));
        money.IsBeingRobbed = account => _jobs.Values.Any(j => j.Owner == account && j.Shop == null && !j.Customer && (!j.Ended || j.Settling));
        (money.IsAtStorage, money.IsVanAtStorage, money.IsVanHome) = (walkers.IsAtStorage, walkers.IsVanAtStorage, walkers.IsVanHome);
        money.HasPhone = account => IsHome(account) && _lots.TryGetValue(account, out int lot) && _houses.OnLot(lot) is { Shop: null } && _houses.HasPhone(account);
        money.ShopNear = (account, lot) => lot < 0 || lot >= _houses.PerSide() * 2 || !walkers.IsNear(account, lot, ShopDoor) ? null : _houses.OnLot(lot)?.Shop ?? Business.On(lot);
        money.IsOnJob = account => _jobs.Values.Any(j => j.Robber == account && !j.Ended && !j.Customer);
        // Read without waiting for whoever's in there, since the money's held while it asks.
        money.IsServing = lot => _jobs.Values.FirstOrDefault(j => j.Lot == lot && !j.Ended && !j.AtOnce && !j.Referee.Job.Proving)?.Referee.Job.ClerkServes != false;
        money.Pocketed = (account, id, count) =>
        {
            if (_jobs.Values.FirstOrDefault(j => j.Robber == account && !j.Ended) is not { } job) return;
            for (int i = 0; i < count; i++) job.Bought.Enqueue(id);
        };
        houses.IsIn = IsIn;
        houses.WasJustIn = (account, lot) => IsIn(account, lot) || _wentOut.TryGetValue(account, out var left) && left.lot == lot && DateTime.UtcNow - left.at < TimeSpan.FromMinutes(1);
    }

    /// <summary>Filled in by Crews. Nobody robs their own crew; leave it, and they're fair game again.</summary>
    public Func<long, long, bool> AreCrewmates = (_, _) => false;
    public Func<long, IReadOnlyList<long>> CrewOf = _ => [];
    public Func<long, long?> LeaderOf = _ => null;
    public Func<long, int> CrewNumber = _ => 0;
    public Func<long, string?> CrewName = _ => null;

    /// <summary>
    /// Where a burglar is inside the place they're robbing, in the house's own space, so the street sees them through the windows
    /// instead of only their van. There's one world, not a copy of the house each. Null when they aren't in one.
    /// </summary>
    public (int Lot, float X, float Y, float Z, float Yaw, int Flags, string Outfit)? Inside(long account)
    {
        if (_jobs.Values.FirstOrDefault(j => j.Robber == account && !j.Ended && !j.Referee.Job.Proving) is not { } job) return null;
        var inside = job.Referee.Job;
        var robber = inside.Robbers[job.Referee.Robber];
        if (robber.Left || robber.Outcome != Outcome.InProgress) return null;
        var at = inside.States[robber.Id];
        return (job.Lot, at.Position.X, at.Position.Y, at.Position.Z, at.Yaw, at.State, job.Outfit);
    }

    // For the phones

    /// <summary>The lot somebody's in the house on, whether they live there or they're robbing it.</summary>
    public int? LotIn(long account) => (_walkers.IsShopping(account) ? null : Inside(account)?.Lot) ?? _jobs.Values.FirstOrDefault(j => j.Owner == account && j.OwnerIn && !j.Ended)?.Lot ??
        (IsHome(account) && _lots.TryGetValue(account, out int lot) ? lot : null);

    /// <summary>They're robbing somewhere, proving their own place, or home with a burglar in it.</summary>
    public bool IsOnJob(long account) => _jobs.Values.Any(j => !j.Ended && (j.Robber == account || j.Owner == account && j.OwnerIn));

    /// <summary>Their account's gone.</summary>
    public void Forget(long account, IEnumerable<int> lots)
    {
        _home.TryRemove(account, out _);
        _lots.TryRemove(account, out _);
        _watching.TryRemove(account, out _);
        _atTheDoor.TryRemove(account, out _);
        _wentOut.TryRemove(account, out _);
        NextJob.TryRemove(account, out _);
        foreach (int lot in lots)
        {
            _leaving.TryRemove(lot, out _);
            _live.TryRemove(lot, out _);
            _lastRobbed.TryRemove(lot, out _);
            _called.TryRemove(lot, out _);
        }
    }

    public bool IsJobOn(int lot) => _jobs.Values.Any(j => j.Lot == lot && !j.Ended && !j.Customer && !j.Referee.Job.Proving);

    /// <summary>Somebody's robbing it right now, and every phone it had is in their hands or their van.</summary>
    public bool IsPhoneGone(int lot)
    {
        if (_jobs.Values.FirstOrDefault(j => j.Lot == lot && !j.Ended && !j.AtOnce && !j.Referee.Job.Proving) is not { } job) return false;
        lock (job.Gate)
        {
            var house = job.Referee.Job;
            var phones = Enumerable.Range(0, house.House.Loot.Count).Where(i => Catalog.IsPhone(house.House.Loot[i].Id)).ToList();
            return phones.Count > 0 && phones.All(i => house.StateOf(EntityKind.Loot, i) is LootState.Held or LootState.Pocketed or LootState.InVan);
        }
    }

    /// <summary>
    /// Somebody's cut the phone line there, and nobody's fixed it. What's broken goes by where it was, so a box that's somewhere else since
    /// the owner moved things around is a new one.
    /// </summary>
    public bool IsLineCut(int lot) => IsCut(lot, EntityKind.PhoneLine);

    /// <summary>The phone line, or the alarm's wire.</summary>
    bool IsCut(int lot, EntityKind kind)
    {
        if (lot < 0) return false;
        if (_jobs.Values.FirstOrDefault(j => j.Lot == lot && !j.Ended && !j.AtOnce && !j.Referee.Job.Proving) is { } job)
            lock (job.Gate) return kind == EntityKind.PhoneLine ? job.Referee.Job.LineCut : job.Referee.Job.WireCut;
        var cut = _scenes.DamageAt(lot).Keys.Where(k => Leftovers.KindOf(k) == kind).ToList();
        return cut.Count > 0 && _houses.OnLot(lot) is { } row && (row.Live ?? row.House) is { } text && HouseFile.Read(text) is var house && (kind == EntityKind.PhoneLine ? house.PhoneBox() : house.AlarmBox()) is { } box &&
            cut.Contains(Leftovers.KeyOf(kind, new EntityState { Position = box.at }));
    }

    /// <summary>What's broken there that the owner could fix. Not a box that isn't there any more.</summary>
    Dictionary<string, EntityState> DamageTo(int lot)
    {
        var damage = _scenes.DamageAt(lot);
        foreach (string key in damage.Keys.Where(IsBox).ToList())
            if (!IsCut(lot, Leftovers.KindOf(key))) damage.Remove(key);
        return damage;
    }

    static bool IsBox(string key) => Leftovers.KindOf(key) is EntityKind.PhoneLine or EntityKind.AlarmWire;

    const float InTheYard = 30;

    /// <summary>
    /// How the last one out left the place. Where there's no player to do it, the phone company and the alarm company fix theirs right away,
    /// and everything else gets fixed within the hour.
    /// </summary>
    void LeaveIt(int lot, Dictionary<string, EntityState> left, DateTime started)
    {
        bool nobodys = _houses.OnLot(lot) == null;
        if (nobodys)
            foreach (string key in left.Keys.Where(IsBox).ToList()) left.Remove(key);
        _scenes.Leave(lot, left, nobodys, started);
    }

    /// <summary>
    /// The phone's ringing in a place that's being robbed, or somebody's on it. True once whoever lives or works there has picked up, false while
    /// they're on their way, and null if nobody's going to. The dog barks at it for as long as it rings.
    /// </summary>
    public bool? ResidentPhone(int lot, bool ringing)
    {
        if (_jobs.Values.FirstOrDefault(j => j.Lot == lot && !j.Ended && !j.AtOnce && !j.Customer && !j.Referee.Job.Proving) is not { } job) return null;
        lock (job.Gate)
        {
            if (ringing) job.Referee.Job.PhoneRings();
            return job.Referee.Job.HasClerk ? job.Referee.Job.ClerkPhone() : job.Referee.Job.ResidentPhone();
        }
    }

    /// <summary>Whether the clerk there is on a call, or whoever lives there if it isn't a player, for when somebody walks in on it.</summary>
    public Func<int, bool> IsClerkOnPhone = _ => false;

    readonly ConcurrentDictionary<int, DateTime> _lastRobbed = new();

    /// <summary>911, from the owner. False if there's no burglar, and hasn't just been one.</summary>
    public bool CallPolice(int lot)
    {
        bool real = _lastRobbed.TryGetValue(lot, out var at) && (DateTime.UtcNow - at).TotalSeconds < WhileYouWereOut.Rules.Phones.JustGone;
        foreach (var gate in _jobs.Values.Where(j => j.Lot == lot && !j.Ended && !j.Customer && !j.Referee.Job.Proving).Select(j => j.Referee.Job).Distinct())
            lock (gate)
            {
                gate.OtherCalled(WhileYouWereOut.Rules.Phones.EmergencyTakes);
                real = true;
            }
        return real;
    }

    // For an operator, trying things out

    /// <summary>Whether somebody's in, and whether there's a dog, in the next house each operator robs. It's only for one that's nobody's.</summary>
    public readonly ConcurrentDictionary<long, (bool home, bool dog)> NextJob = new();

    Job? JobOf(long account) => _jobs.Values.FirstOrDefault(j => j.Robber == account && !j.Ended && !j.Referee.Job.Proving);

    /// <summary>What's on their belt on the job they're on, or null if they aren't on one.</summary>
    public string? BeltOn(long account)
    {
        if (JobOf(account) is not { } job) return null;
        lock (job.Gate)
        {
            job.Referee.Use();
            return Toolbelt.Write(job.Referee.Job.Tools);
        }
    }

    public bool AddTool(long account, Tool tool)
    {
        if (JobOf(account) is not { } job) return false;
        lock (job.Gate)
        {
            job.Referee.Use();
            if (job.Ended || !Toolbelt.Fits(job.Referee.Job.Tools, tool, job.Referee.Job.Me.ToolRoom)) return false;
            Toolbelt.Add(job.Referee.Job.Tools, tool.Id, 1);
            return true;
        }
    }

    /// <summary>911, as if from a phone in the house they're robbing, or the one they're standing by. Says how it went.</summary>
    public string CallCopsOn(long account, Vector2? feet)
    {
        int? lot = JobOf(account)?.Lot;
        if (lot == null && feet is { } at && Road.From(at.X, at.Y) is var (along, left) && Road.HouseAt(along) is var house and >= 0) lot = house * 2 + (left > 0 ? 0 : 1);
        if (lot is not { } there || _jobs.Values.FirstOrDefault(j => j.Lot == there && !j.Ended && !j.Customer && !j.Referee.Job.Proving) is not { } job) return "Nobody's robbing anything here, so they won't come. Bring some instead.";
        CallPolice(there);
        lock (job.Gate)
        {
            var on = job.Referee.Job;
            return on.PoliceHere ? "They're here already." : on.PoliceAt < float.MaxValue ? $"They'll be here in {Math.Max(0, on.PoliceAt - on.Time):0} seconds" : "They're on their way";
        }
    }

    /// <summary>Sends one who's out front in after them. False if somebody's after them already.</summary>
    public bool SendAfter(long account, Officer cop)
    {
        if (JobOf(account) is not { } job) return false;
        lock (job.Gate)
        {
            job.Referee.Use();
            if (job.Ended || job.Customer) return false;
            if (job.Referee.Job.OnBeat is { } beat) Brief(beat);
            return job.Referee.Job.SendAfter(cop);
        }
    }

    /// <summary>How long something on the street has held up whoever lives on a lot. Traffic fills it in.</summary>
    public Func<int, float> ResidentLate = _ => 0;

    /// <summary>Whether somebody who'd be out by now ran back home from something they saw. Traffic fills it in.</summary>
    public Func<int, bool> RanHome = _ => false;

    readonly System.Runtime.CompilerServices.ConditionalWeakTable<BreakIn, object> _cases = [];
    long _lastCase = 1L << 42; // clear of what Traffic numbers

    /// <summary>Every burglar that somebody on the sidewalk could see, if they were near enough and looking. (docs/plan-people.md)</summary>
    public List<Spectacle> SeenFromStreet()
    {
        var seen = new List<Spectacle>();
        foreach (var (lot, job) in _jobs.Values.Where(j => !j.Ended && !j.AtOnce && !j.Customer).Select(j => (j.Lot, j.Referee.Job)).DistinctBy(j => j.Job))
        {
            if (job.Proving) continue;
            long number = (long)_cases.GetValue(job, _ => Interlocked.Add(ref _lastCase, 2));
            lock (job)
            {
                bool told = job.PoliceKnow;
                foreach (var (at, inside, crime, armed, lit, who) in job.InPlainSight())
                    // Somebody who's only in the yard has a number of their own, or having stared at that they'd miss what comes after it.
                    seen.Add(new Spectacle { Id = crime ? number : number + 1, At = Road.OutOfLot(lot, at.X, at.Z), Lot = lot, Crime = crime, Told = told, Armed = armed, Lit = lit, Inside = inside, Who = Math.Max(0, who) });
            }
        }
        return seen;
    }

    /// <summary>Whoever saw it is through to the police. False if the burglar's gone already, or they'd heard.</summary>
    public bool CallFromStreet(int lot, long number)
    {
        number &= ~1L; // it's one more for somebody who's only in the yard, which is enough for whoever knows them
        if (OnStreet(lot, number) is not { } job) return false;
        lock (job.Gate)
        {
            job.Referee.Use();
            if (job.Ended || !job.Referee.Job.PhonedIn()) return false;
        }
        Terminal.Say("HEIST", $"lot {lot}  somebody on the sidewalk saw it, and called the police", Shade.Loud);
        return true;
    }

    /// <summary>Somebody's out in front of it, shouting.</summary>
    public void ShoutAt(int lot, Vector2 at)
    {
        if (_jobs.Values.FirstOrDefault(j => j.Lot == lot && !j.Ended && !j.AtOnce && !j.Customer) is not { } job) return;
        var here = Road.InLot(lot, at.X, at.Y);
        lock (job.Gate)
        {
            job.Referee.Use();
            if (!job.Ended) job.Referee.Job.Shouted(new Vector3(here.X, 0, here.Y));
        }
    }

    Job? OnStreet(int lot, long number) => _jobs.Values.FirstOrDefault(j => j.Lot == lot && !j.Ended && !j.AtOnce && !j.Customer && _cases.TryGetValue(j.Referee.Job, out object? n) && (long)n == number);

    /// <summary>The houses of ours with whoever lives there in them, and a burglar too.</summary>
    public List<int> CaughtInside() => [.. _jobs.Values.Where(j => !j.Ended && j.Owner == null && j.Referee.Job.HasResident).Select(j => j.Lot).Distinct()];

    /// <summary>It's time they were back, so they walk in on it. Not while the police are there: they wait outside. (docs/plan-people.md)</summary>
    void SeeWhoComesHome(Job job)
    {
        var inside = job.Referee.Job;
        if (inside.HasResident) job.TheyreOut = false;
        if (!job.TheyreOut || inside.Over || inside.PoliceHere) return;
        if (Lives.IsArriving(job.Lot, Town.Clock - ResidentLate(job.Lot))) inside.OpenUp();
        if (!Lives.IsHome(job.Lot, Town.Clock, ResidentLate(job.Lot)) && !RanHome(job.Lot) || !inside.ComeHome(Residents.TemperOf(job.Lot), byDoor: true)) return;
        job.TheyreOut = false;
        Terminal.Say("HEIST", $"lot {job.Lot} ► whoever lives there just got home", Shade.Loud);
    }

    /// <summary>One of the neighbors got a good look at them. Nothing in the game says so. (docs/plan-people.md, step 4)</summary>
    public void RememberFace(int lot, long account, bool robbed)
    {
        if (_faces.Saw(lot, account, robbed)) Terminal.Say("HEIST", $"lot {lot}  whoever lives there will know {_accounts.Logged(account)} next time");
    }

    /// <summary>Whoever lives there turns up in the middle of it. Says how it went.</summary>
    public string ComeHome(long account)
    {
        if (JobOf(account) is not { } job) return "You're not on a job.";
        if (job.Owner != null || job.Referee.Job.House.Business != null) return "Only in a house nobody owns.";
        lock (job.Gate)
        {
            job.Referee.Use();
            return !job.Ended && job.Referee.Job.ComeHome(Residents.TemperOf(job.Lot)) ? "Somebody's home" : "Nobody can come in there.";
        }
    }

    /// <summary>What's left on somebody's belt while they're on a job. (0.8.10)</summary>
    public bool HasTool(long account, string tool) => OnTheirBelt(account, tool, false);
    public bool UseTool(long account, string tool) => OnTheirBelt(account, tool, true);

    bool OnTheirBelt(long account, string tool, bool use)
    {
        if (_jobs.Values.FirstOrDefault(j => j.Robber == account && !j.Ended && !j.Referee.Job.Proving) is not { } job) return false;
        lock (job.Gate)
        {
            job.Referee.Use();
            var tools = job.Referee.Job.Tools;
            if (job.Ended || Toolbelt.Count(tools, tool) == 0) return false;
            if (use) Toolbelt.Add(tools, tool, -1);
            return true;
        }
    }

    /// <summary>Filled in by Walls: the latest graffiti, for the news. (0.8.10)</summary>
    public Func<int, List<(long at, string line, int piece)>> Painted = _ => [];

    public Metrics? Metrics;
    public Records? Records;

    public void Map(WebApplication app)
    {
        GoThroughOldTapes();
        foreach (int lot in _scenes.Known().ToList())
            if (_houses.OnLot(lot) == null) _scenes.LeaveToMend(lot);
        MapGuests(app);
        app.MapPost("/home", Home);
        app.MapPost("/hospital", Hospital);
        app.MapPost("/repair", Repair);
        app.MapPost("/home/tools", TakeTools);
        app.MapPost("/street/{lot:int}/rob", Rob);
        app.MapPost("/crew/end", EndCrewJob);
        app.MapPost("/prove", Prove);
        app.MapPost("/robbery/{id}", Hear);
        app.MapDelete("/robbery/{id}", Leave);
        app.MapGet("/watch", Watch);
        app.MapGet("/operator/live", Live);
        app.MapPost("/walkin", WalkIn);
        app.MapGet("/shops/{lot:int}/look", LookInShop);
        app.MapPost("/walkin/say", HearOwner);
        app.MapDelete("/walkin", WalkOut);
        app.MapGet("/tapes", List);
        app.MapGet("/news", News);
        app.MapGet("/news/{id:long}", NewsTape);
        app.MapGet("/tapes/{id:long}", Tapes);
        app.MapPut("/tapes/{id:long}", Label);
        app.MapGet("/tapes/{id:long}/log", AlarmLog);
    }

    const string SomeonesHome = Undercover.SomeonesHome;

    /// <summary>Filled in by Walls: whether there's a cop coming along behind them. (docs/plan-cops.md)</summary>
    public Func<long, bool> IsFollowed = _ => false;

    /// <summary>Cops sitting outside somebody's house, for the jobs they could see. Never changed, only swapped for another.</summary>
    public volatile Officer[] Parked = [];

    /// <summary>Cops an operator's put on the street. Never changed, only swapped for another.</summary>
    public volatile Officer[] Extras = [];

    public bool WasJustRobbed(int lot) => _scenes.WasJustRobbed(lot);

    readonly Trouble _trouble;

    /// <summary>Patrol cars that have left their round to answer a call, and when. They don't go back to it.</summary>
    readonly ConcurrentDictionary<int, DateTime> _called = new();
    static readonly TimeSpan CalledFor = TimeSpan.FromHours(1); // long after their round would have been over

    public int[] Called => [.. _called.Keys];
    public (long shift, string streets)[] TroubleFor(Patrols patrols) => _trouble.For(patrols);

    /// <summary>What every round out there goes by: who's parked, who's been called away, and which streets have been getting robbed.</summary>
    public void Brief(Patrols patrols)
    {
        (patrols.Parked, patrols.Extras, patrols.IsCalled, patrols.IsBusy) = (Parked, Extras, _called.ContainsKey, IsBusy);
        patrols.HearTrouble(_trouble.For(patrols));
    }

    /// <summary>Filled in by Walls: whether an officer's off their round, after somebody on the street.</summary>
    public Func<int, bool> IsOnStreetChase = _ => false;

    /// <summary>One that's gone after a van, and won't be back on its round.</summary>
    public void CallAway(int officer) => _called[officer] = DateTime.UtcNow;

    /// <summary>Filled in by Pursuits: done every few seconds, whether anybody's playing or not.</summary>
    public Action Every = () => { };

    /// <summary>Filled in by Pursuits: somebody's driven off with the police after them. Cash is what they took of it.</summary>
    public Action<long, int, (Vector2 at, float yaw, float wait, int officer)?, int, (bool counts, bool alone)> DroveOff = (_, _, _, _, _) => { };

    public bool IsBusy(int officer) => IsOnStreetChase(officer) || IsAtBreakIn(officer);

    /// <summary>They've left their round to go after a burglar, so they aren't where it would have them, even if whoever they were after has gone.</summary>
    public bool IsAtBreakIn(int officer) => _jobs.Values.Where(j => !j.Ended).Concat(_live.Values.Concat(_leaving.Values).Select(l => l.job)).Any(j => j.Referee.Job is { BeatOut: true, ChasedBy: { } by } && by.Id == officer);

    /// <summary>Puts a job on the street, with the police going by, and whoever's home next door and across the road.</summary>
    void PutOnStreet(BreakIn job, int lot, int perSide, float hour)
    {
        job.PulledOff = id =>
        {
            foreach (var (old, at) in _called) if (DateTime.UtcNow - at > CalledFor) _called.TryRemove(old, out _);
            _called[id] = DateTime.UtcNow;
            Terminal.Say("HEIST", $"lot {lot}  a patrol car's answering, and it's nearer than the station");
        };
        if (Town.TestHour == null)
        {
            var patrols = new Patrols(perSide);
            Brief(patrols);
            job.PutOnBeat(lot, patrols);
        }
        if (!Town.Residents || job.House.Business != null) return;
        // Only the ones that aren't anybody's. A player who's home can look out of their own window.
        foreach (int by in BreakIn.LotsBy(lot))
            if (by / 2 < perSide && Business.On(by) == null && _houses.OnLot(by) == null && _hideouts.On(by) == null && (Residents.IsHome(by, Town.Day, hour) || RanHome(by)))
                job.LivesNear(lot, by, StandIns.For(by), Residents.IsBedtime(hour) && !RanHome(by), account => _faces.Of(by, account) == Knowing.Saw);
    }

    bool IsBeingRobbed(int lot) => _jobs.Values.Any(j => j.Owner != null && j.Lot == lot && !j.Ended && !j.Customer);

    /// <summary>There's somebody in there, or the police still are, so it's however it is in there and not how it was left.</summary>
    bool IsRunning(int lot) => _live.ContainsKey(lot) || _jobs.Values.Any(j => j.Lot == lot && !j.Ended && !j.Referee.Job.Proving);
    bool IsIn(long account, int lot) => IsHome(account) && _lots.TryGetValue(account, out int at) && at == lot;

    void GoneIn(long account, int lot)
    {
        EndVisit(account);
        _lots[account] = lot;
        _home[account] = DateTime.UtcNow;
        _walkers.WentIn(account);
    }
    bool IsHome(long account) => _home.TryGetValue(account, out var at) && DateTime.UtcNow - at < HomeLasts;

    /// <summary>The game says this every so often while its player is building. Nobody can be home while they're being robbed.</summary>
    IResult Home(HttpRequest request, AtHome given, bool shop = false, bool opened = false)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        lock (_starting)
        {
            if (_houses.Find(who, Houses.Asked(shop, opened)) is not { } row) return Results.BadRequest("You don't own a shop.");
            // At their shop, they're in there with whoever's robbing it, and nobody's put out.
            bool burglar = row.Shop == null && IsBeingRobbed(row.Lot), was = IsIn(who.Id, row.Lot);
            if (given.Home && !burglar)
            {
                if (was) Terminal.NoRequestLine(request.HttpContext); // they say so every few seconds
                GoneIn(who.Id, row.Lot);
                if (!was && !shop) HasComeHome(who.Id);
                bool running = row.Shop != null && IsRunning(row.Lot);
                if (!was && !running && SendPoliceOff(row.Lot)) Terminal.Say("HOUSE", $"lot {row.Lot}  the owner's back, so the police had a word and left"); // (Step 4)
                if (!was && !running) _scenes.Tidy(row.Lot); // and put right whatever a burglar left (Issue 34)
                if (!was && !shop && _money.TakeTapeDown(who.Id)) _houses.LooksDifferent(_lots[who.Id]);
            }
            else
            {
                if (was) _wentOut[who.Id] = (row.Lot, DateTime.UtcNow);
                _home.TryRemove(who.Id, out _);
            }
            if (was != IsIn(who.Id, row.Lot)) Terminal.Say("HOUSE", $"{Terminal.Name(who)} {(was ? "went out" : shop ? "is at their shop" : "is home")}");
            // Only somebody coming home finds out. Saying you're out tells you nothing, or it'd be a burglar alarm that rings anywhere.
            if (!given.Home) burglar = false;
            if (burglar && !shop) _atTheDoor[who.Id] = DateTime.UtcNow;
            // Home when it started: they're in it already, from wherever they are. (Step 4)
            bool inside = burglar && was && !shop && _jobs.Values.FirstOrDefault(j => j.Lot == row.Lot && j.Owner == who.Id && !j.Ended && !j.OwnerIn) is { } broke && (broke.OwnerWasHome = true);
            string? company = burglar && was ? _jobs.Values.FirstOrDefault(j => j.Lot == row.Lot && j.Owner == who.Id && !j.Ended && !j.OwnerIn)?.Referee.Job is { Undercover: true } job ? job.Company : null : null;
            // What's broken, so their own house looks it, and they can fix it.
            string damage = given.Home && IsIn(who.Id, row.Lot) ? Leftovers.Write(DamageTo(row.Lot)) : "";
            string piles = given.Home && IsIn(who.Id, row.Lot) ? ToolPile.Write(ToolPile.Read(_scenes.ToolsAt(row.Lot)), who.Id) : "";
            return Results.Ok(new { burglar, company, inside, robbed = row.Robbed, outside = given.Home ? _walkers.CountOutside(row.Lot, who.Id) : 0, damage, piles });
        }
    }

    public sealed record RepairText(string Key);

    /// <summary>The owner fixed something a burglar broke, at home, with nobody breaking in. Materials cost money.</summary>
    IResult Repair(HttpRequest request, RepairText given, bool shop = false, bool opened = false)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (_houses.Find(who, Houses.Asked(shop, opened)) is not { } row) return Results.BadRequest("You don't own a shop.");
        // The boxes are out in the yard, and out there you're on the street.
        if (!IsIn(who.Id, row.Lot) && !(IsBox(given.Key ?? "") && _walkers.IsNear(who.Id, row.Lot, InTheYard, orVan: false)))
            return Results.BadRequest("You have to be there for that.");
        if (IsBeingRobbed(row.Lot)) return Results.BadRequest("Not with somebody in here.");
        if (!_scenes.DamageAt(row.Lot).ContainsKey(given.Key ?? "")) return Results.BadRequest("That's not broken.");
        int cost = Leftovers.RepairCost(Leftovers.KindOf(given.Key!));
        if (!_money.PayForRepair(who.Id, Terminal.Name(who), cost, given.Key!)) return Results.BadRequest($"You need ${cost} for the materials.");
        _scenes.Repair(row.Lot, given.Key!);
        return Results.Ok(new { cost });
    }

    public sealed record ToolsText(int Id);

    /// <summary>The owner takes what a dead burglar dropped, onto their bench.</summary>
    IResult TakeTools(HttpRequest request, ToolsText given, bool shop = false, bool opened = false)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (_houses.Find(who, Houses.Asked(shop, opened)) is not { } row) return Results.BadRequest("You don't own a shop.");
        lock (_starting)
        {
            if (!IsIn(who.Id, row.Lot)) return Results.BadRequest("You have to be there for that.");
            if (IsBeingRobbed(row.Lot)) return Results.BadRequest("Not with somebody in here.");
            var piles = ToolPile.Read(_scenes.ToolsAt(row.Lot));
            if (piles.Find(p => p.Id == given.Id) is not { } pile) return Results.BadRequest("They're gone.");
            if (pile.Only != 0 && pile.Only != who.Id) return Results.BadRequest("Those are a new player's. Only they can take them.");
            piles.Remove(pile);
            _scenes.KeepTools(row.Lot, ToolPile.Write(piles));
            // It might still be going on without anybody in there, and a crew could walk back in.
            if (_live.TryGetValue(row.Lot, out var live))
                lock (live.job.Gate) live.job.Referee.Job.LosePile(pile.Id);
            _money.PutOnBench(who.Id, pile.Tools);
            return Results.NoContent();
        }
    }

    /// <summary>Their own house got them. It's only their word for it, but nobody would lie to pay a bill.</summary>
    IResult Hospital(HttpRequest request)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (!IsHome(who.Id)) return Results.BadRequest("You have to be home for that.");
        return Results.Ok(new { paid = _money.PayOwnHospital(who.Id, Terminal.Name(who)) });
    }

    IResult Rob(HttpRequest request, int lot, bool undercover = false, bool walkin = false, float? x = null, float? z = null, float yaw = 0, bool guest = false, float y = 0)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        // Only along the street. Past its end there are only houses nobody would ever drive to.
        if (lot < 0 || lot >= _houses.PerSide() * 2) return Results.BadRequest("There's nothing there to rob.");
        IResult No(string why)
        {
            Terminal.Say("HEIST", $"lot {lot}  {Terminal.Name(who)} pulled up, but: {why}", Shade.Warn);
            return Results.BadRequest(why);
        }
        // On foot, they start where they're standing, by the door they've walked up to. Only where they really are, give or take.
        (Vector3 at, float yaw)? from = null;
        bool onFoot = x != null; // a game from before you could walk up to a door only asks from the van
        if (x is { } right && z is { } back && float.IsFinite(right) && float.IsFinite(back) && float.IsFinite(yaw) && _walkers.FeetOf(who.Id) is { } feet
            && System.Numerics.Vector2.Distance(Road.OutOfLot(lot, right, back), feet) < 3) from = (new Vector3(right, 0, back), yaw);
        // Whoever walks into a shop that's open is a customer, till they do something about it. It's always open to whoever owns it.
        // (docs/plan-seamless.md, step 1)
        if (guest) return StayIn(who, lot, x is { } gx && z is { } gz && float.IsFinite(gx + y + gz + yaw) ? (new Vector3(gx, y, gz), yaw) : null);
        var there = _houses.OnLot(lot);
        bool mine = walkin && !undercover && there is { Shop: not null } && there.Account == who.Id;
        bool shopping = mine || walkin && !undercover && (there != null ? there.Shop : Business.On(lot))?.IsOpenAt(Town.Hour) == true;
        bool shutOnThem = walkin && !undercover && !shopping && (there != null ? there.Shop : Business.On(lot))?.IsOpenAt(Town.Hour + 24 - JustShut) == true;
        if (IsFollowed(who.Id) && !shopping) return No("Not with a cop behind you.");
        Drop(who.Id);
        lock (_starting)
        {
            if (!mine) _home.TryRemove(who.Id, out _); // nobody's in two places at once
            EndVisit(who.Id);
            var row = _houses.OnLot(lot);
            if (shopping) return GoShopping(who, lot, row, onFoot, from);
            if (row?.Account == who.Id) return No(row.Shop == null ? "That's your own house." : "That's your own shop.");
            if (row != null && AreCrewmates(who.Id, row.Account)) return No(row.Shop == null ? "That's a crewmate's house." : "That's a crewmate's shop.");
            if (row != null && TooSoon(who.Id, row) is { } soon) return No(soon);
            if (row is { Live: null }) return No("There's nothing there to rob.");
            bool home = row != null && IsIn(row.Account, lot);
            if (undercover && !home) return No("Nobody's answering the door. You'd just be breaking in.");
            // Somebody's home: in you go anyway, and they're in there with you. Only by looking could you have known. (Issue 34, step 4)
            if (home && undercover && !_money.HasDisguise(who.Id)) return No(SomeonesHome);
            if (undercover && Town.Hour is < BreakIn.CallsFrom or >= BreakIn.CallsUntil) return No("Nobody reads a meter at this hour. Try between 8 AM and 6 PM.");
            // There's only one of anything that was stolen, so one at a time there too.
            var hideout = row == null ? _hideouts.On(lot) : null;
            // Nobody's house, a hideout or a shop on a lot nobody owns: still one burglar at a time. (Issue 18)
            // Somebody's in there already: in you go, alongside them. (Issue 34, step 3.2)
            var going = Going(lot);
            // Walking up to it takes a van parked outside. A crewmate's job already has one.
            bool crews = going != null && CrewsIn(going, who.Id) != null || StillGoingOn(lot) is { } left && CrewsIn(left, who.Id) != null;
            if (onFoot && !crews && (_walkers.VanOf(_walkers.LeaderOf(who.Id) ?? who.Id) is not { } van || !Parking.IsOutside(lot, Road.At(van.x, van.z)))) return No(Parking.NoVan);
            if (going != null)
                // Walking into an open shop with someone already at it is joining them, same as breaking in. Only a disguise needs it to themselves.
                return undercover || going.Referee.Job.Undercover || going.IsOurs ? No("Someone else is already in there.") : JoinIn(who, going, from, shutOnThem: shutOnThem);
            // Nobody's in, but it's still going on in there: in you go, into it as it is. (Step 3.4)
            if (!undercover && StillGoingOn(lot) is { } still && !still.IsOurs && !still.Referee.Job.Undercover) return JoinIn(who, still, from, shutOnThem: shutOnThem);
            if (row != null && IsBeingRobbed(lot)) return No("Someone else is already in there.");
            if (row is { IsTaped: true }) return No("The police have it taped off. Too much went missing.");
            if (_noShows.TryGetValue((who.Id, lot), out var noShow) && DateTime.UtcNow - noShow < NoShowWait) return No("You were just here. Give it a couple of minutes.");
            if (undercover && !_walkers.IsUpAndAbout(row!.Account)) return No("Nobody's coming to the door.");
            if (ShutTo(who.Id, lot) is { } shut) return No(shut);
            return Begin(who, row, lot, row?.Shop != null ? _shops.Stocked(row) : row?.Live ?? hideout?.Live ?? HouseFile.Write(StandIns.For(lot)), false, row?.Disarmed == true, undercover: undercover, hideout: hideout, walkIn: walkin, from: from, shutOnThem: shutOnThem);
        }
    }

    /// <summary>Whoever's in there now, and one who's robbing it if anybody is.</summary>
    Job? Going(int lot) => _jobs.Values.Where(j => j.Lot == lot && !j.Ended && !j.Referee.Job.Proving).OrderBy(j => j.Customer).FirstOrDefault();

    /// <summary>
    /// In the door of a shop that's open, or their own. There's only the one of it, so it's in with whoever's there already: other customers,
    /// somebody robbing it, or the police. What would keep a burglar out only keeps them from being one. (docs/plan-seamless.md, step 1)
    /// </summary>
    IResult GoShopping(Account who, int lot, Houses.Row? row, bool walked, (Vector3 at, float yaw)? from)
    {
        if (row is { Live: null }) return Results.BadRequest("There's nothing there yet.");
        bool mine = row?.Account == who.Id;
        var going = Going(lot);
        if (going is { IsOurs: true }) return Results.BadRequest("You can't get in right now.");
        bool van = !walked || _walkers.VanOf(_walkers.LeaderOf(who.Id) ?? who.Id) is { } parked && Parking.IsOutside(lot, Road.At(parked.x, parked.z));
        var inside = going ?? StillGoingOn(lot);
        string? barred = mine ? "That's your own shop." : row != null && AreCrewmates(who.Id, row.Account) ? "That's a crewmate's shop."
            : row is { IsTaped: true } ? "The police have it taped off. Too much went missing." : inside != null ? KeptOut(who.Id, inside) : ShutTo(who.Id, lot);
        var customer = new Coming(barred, mine, !van);
        return inside != null ? JoinIn(who, inside, from, customer)
            : Begin(who, row, lot, row != null ? _shops.Stocked(row) : HouseFile.Write(StandIns.For(lot)), false, row?.Disarmed == true, walkIn: true, from: from, customer: customer);
    }

    /// <summary>Somebody who's only shopping: why they couldn't rob it, if they couldn't, whether it's theirs, and whether they've no van outside.</summary>
    sealed record Coming(string? Barred, bool Key, bool OnFoot, bool Guest = false);

    /// <summary>Somebody's broken into the crewmate's house they're in. They're in there with it now, from wherever they're standing.</summary>
    IResult StayIn(Account who, int lot, (Vector3 at, float yaw)? from)
    {
        lock (_starting)
        {
            if (!_guests.TryGetValue(who.Id, out var visit) || visit.Lot != lot || !AreCrewmates(who.Id, visit.Owner)) return Results.BadRequest("You're not in there.");
            if (Going(lot) is not { } going || going.IsOurs && going.AtOnce) return Results.BadRequest("That's over.");
            var result = JoinIn(who, going, from, new Coming("That's a crewmate's house.", true, true, Guest: true));
            if (_jobs.Values.Any(j => j.Robber == who.Id && !j.Ended)) EndVisit(who.Id);
            return result;
        }
    }

    /// <summary>A shop as it looks from its door: what's still on the shelves, and what the last burglar broke.</summary>
    IResult LookInShop(HttpRequest request, int lot)
    {
        if (_accounts.WhoIs(request) is null) return Results.Unauthorized();
        if (lot < 0 || lot / 2 >= _houses.PerSide()) return Results.BadRequest("There's nothing there.");
        if (_houses.SeenFromStreet(lot) is not { Business: not null } house) return Results.BadRequest("That's not a shop.");
        _scenes.Strip(lot, house);
        var left = _scenes.LeftIn(lot);
        // Taken out, and not an empty slot, which is only for a job: a house file can't say that, so nobody could read it.
        house.Loot.RemoveAll(l => Catalog.IsCash(l.Id) && l.Inside is LootDef box && Leftovers.IsLeftOpen(box, left));
        return Results.Ok(new { house = HouseFile.Write(house), damage = Leftovers.Write(Leftovers.In(new BreakIn(house), left)) });
    }

    /// <summary>In through the same door as whoever's in there already, into the house as it is right now.</summary>
    IResult JoinIn(Account who, Job lead, (Vector3 at, float yaw)? from = null, Coming? customer = null, bool shutOnThem = false)
    {
        string tools = _money.BeltOf(who.Id);
        int toolRoom = _money.ToolRoomOf(who.Id);
        string outfit = customer != null ? StreetClothes(who.Id) : Outfits.OnJob(_accounts.OutfitsOf(who.Id).Job);
        lock (lead.Gate)
        {
            bool idle = lead.Ended && _live.TryGetValue(lead.Lot, out var live) && live.job == lead;
            if (lead.Ended && !idle || !(customer != null ? lead.Referee.Job.HasRoomForCustomer : lead.Referee.Job.HasRoom)) return Results.BadRequest(Crowded);
            if (customer == null && KeptOut(who.Id, lead) is { } why) return Results.BadRequest(why);
            var house = lead.Referee.Job.House;
            if (from is { } spot && (customer is { Guest: true } ? lead.Referee.Job.OffTheLot(spot.at) || Math.Abs(spot.at.Y) > 20 : !Referee.CanStartAt(lead.Referee.Job, spot.at))) from = null;
            // Whoever robbed it first might have come from a van, and a customer comes in the door.
            var start = from ?? (customer != null ? (DoorstepOf(house), 0) : (house.Start, 0));
            // Into their own crew's job, or their crew's starting one alongside whoever's in there. (Crews)
            var crew = customer != null ? null : CrewsIn(lead, who.Id);
            bool theirs = crew != null;
            var film = crew?.Film ?? new Footage { From = lead.Referee.Job.Time };
            if (customer == null && crew == null && CrewOf(who.Id) is { Count: > 0 } mates) crew = new CrewJob { Number = CrewNumber(who.Id), Shares = [.. mates.Prepend(who.Id)], Film = film };
            var job = new Job
            {
                Id = Accounts.NewSecret(), Robber = who.Id, RobberName = Terminal.Name(who), Owner = lead.Owner, Shop = lead.Shop, OwnerName = lead.OwnerName, Lot = lead.Lot,
                House = lead.House, Hour = lead.Hour, OnNews = lead.OnNews, Outfit = Outfits.Unmasked(outfit, tools), Referee = new Referee(lead.Referee, tools, start.Item1, start.Item2, customer != null),
                Whose = lead.Whose, Hoard = lead.Hoard, Start = lead.Start, LeftOver = lead.LeftOver, Together = lead.Together, Crew = crew, Film = film, TheyreOut = lead.TheyreOut,
                Turned = customer == null, ShutOnThem = shutOnThem, IsGuest = customer is { Guest: true },
            };
            var inside = job.Referee.Job;
            if (customer != null) job.Referee.ComeAsCustomer(customer.Barred, customer.Key, customer.OnFoot);
            else if (!theirs && inside.Burglars == 1 && !inside.PoliceKnow) job.Cased = Case(job, crew?.Shares ?? [who.Id]);
            inside.Robbers[job.Referee.Robber].Outfit = job.Outfit; // so the others see what they're wearing
            inside.Robbers[job.Referee.Robber].Crew = CrewNumber(who.Id);
            inside.Robbers[job.Referee.Robber].Account = who.Id;
            inside.Robbers[job.Referee.Robber].DrivesAway = _drivesAway && who.Id > 0;
            inside.Robbers[job.Referee.Robber].ToolRoom = toolRoom;
            MindVan(job, goingIn: true);
            lock (_starting)
            {
                if (_jobs.Values.Any(j => j.Robber == who.Id && !j.Ended))
                {
                    job.Referee.Leave();
                    return Results.BadRequest("You're already in somewhere.");
                }
                (job.Referee.Job.IsKept, job.Referee.Job.InRoadNow) = (_walkers.IsKept, () => _walkers.VansStand);
                _jobs[job.Id] = job;
                if (crew != null) (lead.Together.Crews[crew.Number], crew.EmptySince) = (crew, null);
                if (idle) _live.TryRemove(lead.Lot, out _); // somebody's in it again
            }
            Terminal.Say("HEIST", customer is { Guest: true } ? $"lot {job.Lot} ► {job.RobberName} was visiting when {lead.RobberName} broke in" : customer != null ? $"lot {job.Lot} ► {job.RobberName} came in to shop. That's {inside.Robbers.Count(r => !r.Left)} in there"
                : $"lot {job.Lot} ► {job.RobberName} came in after {lead.RobberName}, {inside.Time:0}s in. That's {inside.Robbers.Count(r => !r.Left)} in there", customer != null ? Shade.Normal : Shade.Loud);
            return Results.Ok(new
            {
                job.Id, hour = job.Hour, time = inside.Time, tools, cased = theirs ? crew!.Cased : job.Cased, disarmed = inside.Disarmed, resident = (lead.Shop ?? (lead.Owner == null ? Business.On(lead.Lot) : null)) is { } sells ? sells.ClerkOn(lead.Lot) : lead.Owner == null ? Outfits.Resident(lead.Lot) : "",
                customer = customer != null, barred = customer?.Barred, key = customer?.Key == true, onfoot = customer?.OnFoot == true, full = inside.IsFull, startX = start.Item1.X, startY = start.Item1.Y, startZ = start.Item1.Z, perSide = _houses.PerSide(), company = (string?)null,
                insured = false, vaultStacks = HouseLayout.StacksFor(house.VaultCash), house = job.Referee.HouseForBurglar(), scene = job.Referee.AsItIs(), yours = Array.Empty<int>(), placed = from != null, drives = _drivesAway, vanAt = VanAt(job),
            });
        }
    }

    static Vector3 DoorstepOf(HouseLayout house) => house.TryGetFrontDoor(out var door, out var outward) ? new Vector3(door.Center.X + outward.X * 0.9f, 0, door.Center.Z + outward.Z * 0.9f) : house.Start;

    /// <summary>What they're wearing out on the street, which is what they'd go shopping in.</summary>
    string StreetClothes(long account) => Outfits.AtHome(_accounts.OutfitsOf(account).Home, _houses.LotOf(account) ?? -1);

    /// <summary>
    /// Somebody's photos of the place count from when they start robbing it, when they were in there already, or somebody else was. Gives
    /// back how many seconds they're worth.
    /// </summary>
    int Case(Job job, IReadOnlyList<long> crew)
    {
        int cased = _casings.SecondsAt([.. crew], job.Lot, job.Owner == null ? null : _houses.OnLot(job.Lot));
        if (cased <= 0) return 0;
        job.CasedBy = _casings.WhoCased([.. crew], job.Lot);
        job.Referee.Job.PoliceTake += cased;
        job.Referee.KnowsTime = true;
        return cased;
    }

    /// <summary>A customer's just done something nobody does in a shop, so from here on it's a robbery, and it's theirs.</summary>
    void NowRobbing(Job job)
    {
        (job.Turned, job.TurnedAt) = (true, DateTime.UtcNow);
        var house = job.Referee.Job;
        var crew = CrewsIn(job, job.Robber);
        bool theirs = crew != null;
        job.Film = crew?.Film ?? new Footage { From = Math.Max(0, house.Time - Referee.KeepsTape), Star = house.Me.Id };
        if (crew == null && CrewOf(job.Robber) is { Count: > 0 } mates) crew = new CrewJob { Number = CrewNumber(job.Robber), Shares = [.. mates.Prepend(job.Robber)], Film = job.Film };
        if (!theirs && house.Burglars == 1 && !house.PoliceKnow) job.Cased = Case(job, crew?.Shares ?? [job.Robber]);
        if (crew != null)
        {
            if (!theirs) crew.Cased = job.Cased;
            (job.Crew, job.Together.Crews[crew.Number], crew.EmptySince) = (crew, crew, null);
        }
        MindVan(job, goingIn: true);
        if ((theirs ? crew!.Cased : job.Cased) is > 0 and var cased) job.Reply += $"cased {cased}\n";
        Terminal.Say("HEIST", $"lot {job.Lot} ► {job.RobberName} came in to shop, and NOW THEY'RE ROBBING IT", Shade.Loud);
    }

    IResult Prove(HttpRequest request, bool shop = false, bool opened = false)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        Drop(who.Id);
        if (_houses.Find(who, Houses.Asked(shop, opened)) is not { House: { } text } row) return Results.BadRequest(shop ? "You don't own a shop." : "You don't have a house yet.");
        if (HouseRules.Problems(HouseFile.Read(text)) is { Count: > 0 } problems) return Results.BadRequest(problems[0]);
        return Begin(who, null, row.Lot, text, true, shop: row.Shop);
    }

    IResult Begin(Account who, Houses.Row? owner, int lot, string house, bool proving, bool disarmed = false, Business? shop = null, bool undercover = false, Hideouts.Place? hideout = null, bool walkIn = false, (Vector3 at, float yaw)? from = null, Coming? customer = null, bool shutOnThem = false)
    {
        shop ??= owner != null ? owner.Shop : Business.On(lot);
        float hour = Town.Hour;
        var layout = HouseFile.Read(house);
        // Only in one of ours: a player's house stays how they built it.
        var next = !proving && owner == null && shop == null && hideout == null ? NextJob.GetValueOrDefault(who.Id) : default;
        if (!proving)
        {
            // Whatever the last burglar took that isn't back yet. (Issue 34)
            _scenes.Strip(lot, layout);
            if (next.dog) Dogs.MoveIn(layout);
            house = HouseFile.Write(layout);
            // Cash isn't kept track of like the rest of what's stolen, so where nobody owns the place, it's back once somebody's
            // fixed the safe or shut the register. Or anybody could empty the same open one over and over. (Issues 73 and 75)
            if (owner == null)
            {
                var left = _scenes.LeftIn(lot);
                foreach (var cash in layout.Loot.Where(l => Catalog.IsCash(l.Id) && l.Inside is LootDef box && Leftovers.IsLeftOpen(box, left))) cash.Id = Catalog.EmptySlot;
            }
        }
        layout.VaultCash = owner != null ? _money.VaultOf(owner.Account) : Shop.StandInCash;
        layout.Settle();
        // In the front door of a shop that's open, like anybody else. (Issue 17)
        if (customer != null || walkIn && !proving && !undercover && layout.Business?.IsOpenAt(hour) == true) layout.WalkIn();
        // Whoever lives here is only out front, and they've left the alarm off. (Errands)
        bool ours = !proving && owner == null && shop == null && hideout == null && Town.Residents;
        disarmed |= ours && Lives.IsOutFront(lot, Town.Clock - ResidentLate(lot));
        disarmed = undercover || disarmed && layout.HasAlarmPanel;
        string? company = undercover ? Outfits.Companies[Random.Shared.Next(Outfits.Companies.Length)] : null;
        string outfit = customer != null ? StreetClothes(who.Id) : Outfits.OnJob(_accounts.OutfitsOf(who.Id).Job);
        string tools = proving ? "" : _money.BeltOf(who.Id);
        // The whole crew's photos of the place count together, so one can finish what another started. (Crews)
        var crew = proving ? [] : CrewOf(who.Id).Prepend(who.Id).ToList();
        int cased = proving || customer != null ? 0 : _casings.SecondsAt(crew, lot, owner);
        var casedBy = proving || customer != null ? [] : _casings.WhoCased(crew, lot);
        float? police = proving ? null : Police.Response(lot, Random.Shared.NextDouble(), shop != null) * _town.Police + cased;
        var job = new Job
        {
            Id = Accounts.NewSecret(), Robber = who.Id, RobberName = Terminal.Name(who), Cased = cased, CasedBy = casedBy, Owner = owner?.Account, Shop = proving ? shop : owner?.Shop, OwnerName = owner == null ? null : $"{owner.Name}#{owner.Account}",
            Lot = lot, House = house, Hour = hour, OnNews = proving ? null : shop?.Name, Outfit = company != null ? Outfits.Uniform(outfit, company) : proving ? outfit : Outfits.Unmasked(outfit, tools), Referee = new Referee(layout, proving, hour, tools, police, cased > 0, disarmed),
            Turned = customer == null, ShutOnThem = shutOnThem,
        };
        if (customer != null) job.Referee.ComeAsCustomer(customer.Barred, customer.Key, customer.OnFoot);
        (job.Referee.Job.StartedAt, job.Referee.Job.CopLuck) = (Town.Began(job.Started), new Random());
        if (IsClerkOnPhone(lot)) job.Referee.Job.ClerkWasOnPhone();
        if (from is { } spot && Referee.CanStartAt(job.Referee.Job, spot.at)) job.Referee.StartAt(spot.at, spot.yaw);
        else from = null;
        // One of ours, with somebody in: they're wherever they'd be at this hour, the same as from the street.
        if (!proving && owner == null && shop == null && (next.home || Town.Residents && (Lives.IsHome(lot, Town.Clock, ResidentLate(lot)) || RanHome(lot)))) job.Referee.Job.MoveIn(Residents.TemperOf(lot));
        if (IsClerkOnPhone(lot)) job.Referee.Job.ResidentWasOnPhone();
        job.TheyreOut = !proving && owner == null && shop == null && hideout == null && Town.Residents && !job.Referee.Job.HasResident;
        if (crew.Count > 1 && customer == null) job.Together.Crews[CrewNumber(who.Id)] = job.Crew = new CrewJob { Number = CrewNumber(who.Id), Shares = crew, Cased = cased, Film = job.Film };
        if (!proving) job.Referee.Job.Me.Crew = CrewNumber(who.Id); // the first one in, so crewmates who follow can help them up
        if (!proving)
        {
            // How the last burglar left it. (Issue 34)
            job.Start = (EntityState[])job.Referee.Job.States.Clone();
            job.LeftOver = Leftovers.Put(job.Referee.Job, _scenes.LeftIn(lot));
            job.Referee.Job.Me.Account = who.Id;
            job.Referee.Job.Me.DrivesAway = _drivesAway && who.Id > 0;
            job.Referee.Job.Me.ToolRoom = _money.ToolRoomOf(who.Id);
            MindVan(job, goingIn: true);
            job.Referee.Job.HearPiles(_scenes.ToolsAt(lot), moved: true);
            job.LeftOver += job.Referee.PilesNow();
        }
        // Somebody else set the alarm off, and the police are still coming. (Issue 34)
        if (!proving && _scenes.HotFor(lot) is { } hot) job.Referee.Job.HearAlarm(0, Math.Max(1, hot.police));
        if (company != null) job.Referee.Job.GoUndercover(company);
        int perSide = _houses.PerSide();
        if (!proving) PutOnStreet(job.Referee.Job, lot, perSide, hour);
        var loot = job.Referee.Job.House.Loot;
        if (owner is { Shop: null }) job.Whose = _houses.WhoseIn(owner.Account, job.Referee.Job.House);
        if (hideout != null)
        {
            job.Hoard = hideout.In(job.Referee.Job.House);
            job.Whose = job.Hoard.ToDictionary(h => h.Key, h => h.Value.Victim);
        }
        foreach (var (item, victim) in job.Whose) item.Yours = victim == who.Id;
        lock (_starting)
        {
            // Two at once would each start with the same tools, and whichever ended last would hand them all back.
            if (_jobs.Values.Any(j => j.Robber == who.Id && !j.Ended)) return Results.BadRequest("You're already in somewhere.");
            // Proving starts from the plan, so finishing it after a burglar got away would put back what they took. And the other way round.
            if (proving && IsBeingRobbed(lot)) return Results.BadRequest("Somebody's in there right now.");
            if (!proving && customer == null && owner != null && _jobs.Values.Any(j => j.Lot == lot && j.Robber == owner.Account && j.Referee.Job.Proving && !j.Ended)) return Results.BadRequest(SomeonesHome);
            job.Referee.Job.Robbers[job.Referee.Robber].Outfit = job.Outfit; // what anybody who comes in after sees them in (Issue 34 gaps)
            (job.Referee.Job.IsKept, job.Referee.Job.InRoadNow) = (_walkers.IsKept, () => _walkers.VansStand);
            _jobs[job.Id] = job;
        }
        Terminal.Say("HEIST", proving ? $"lot {lot} ► {job.RobberName} is proving their own house" : customer != null ? $"lot {lot} ► {job.RobberName} came in to shop at {shop?.Name}"
            : $"lot {lot} ► {job.RobberName} is breaking into {(shop != null ? shop.Name + (owner == null ? "" : $", which is {job.OwnerName}'s") : job.OwnerName == null ? "the house we keep there" : job.OwnerName + "'s house")}. Town clock {TownClock.Show(hour)}. Police take {police:0}s, {cased} of that from casing{(company != null ? $". THEY SAID THEY'RE FROM THE {company.ToUpperInvariant()} COMPANY, AND SOMEBODY'S HOME" : disarmed ? ". THE ALARM WAS LEFT ON HOME" : "")}", Shade.Loud);
        string resident = shop != null ? shop.ClerkOn(lot) : owner == null || owner.Shop != null ? Outfits.Resident(lot) : Outfits.AtHome(_accounts.OutfitsOf(owner.Account).Home, lot);
        return Results.Ok(new { job.Id, hour, tools, cased, disarmed, resident, perSide, company, customer = customer != null, barred = customer?.Barred, key = customer?.Key == true, onfoot = customer?.OnFoot == true, full = false,
            startX = job.Referee.Job.States[job.Referee.Job.Me.Id].Position.X, startY = 0f, startZ = job.Referee.Job.States[job.Referee.Job.Me.Id].Position.Z, insured = owner != null && _money.Insured().Contains(owner.Account), vaultStacks = HouseLayout.StacksFor(layout.VaultCash), house = job.Referee.HouseForBurglar(), scene = job.LeftOver, yours = Enumerable.Range(0, loot.Count).Where(i => loot[i].Yours && loot[i].Inside == null), placed = from != null, drives = _drivesAway && !proving, vanAt = VanAt(job) });
    }

    /// <summary>What the burglar has done since last time. Sending the same number again gets the same answer, in case it was lost.</summary>
    IResult Hear(HttpRequest request, string id, Report given)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (!_jobs.TryGetValue(id, out var job) || job.Robber != who.Id) return Results.BadRequest("That's over.");
        if (given.Text is not { Length: < LongestReport } text) return Results.BadRequest("That's too much at once.");
        lock (job.Gate)
        {
            job.Referee.Use();
            if (given.Number == job.Number) return Results.Ok(new { reply = job.Reply });
            if (given.Number == job.Number + 1) RodeOff(job);
            if (given.Number == job.Number + 1 && job.LastWord is { } last)
            {
                (job.Number, job.Reply, job.LastWord) = (given.Number, last, null);
                return Results.Ok(new { reply = last });
            }
            if (given.Number != job.Number + 1 || job.Ended) return Results.BadRequest(job.Why ?? "That's over.");
            job.Number = given.Number;
            job.Heard = DateTime.UtcNow;
            if (job.OwnerIn && (job.Heard - job.OwnerHeard).TotalSeconds > OwnerGoneQuiet) Out(job, "'s game went quiet, so they're out of the house");
            Pocket(job);
            if (!job.Customer && job.Reports.Length + text.Length > MostReports)
            {
                Terminal.Say("HEIST", $"lot {job.Lot}  {job.RobberName}'s game sent far more than a break-in could, so it's over", Shade.Warn);
                Abandon(job);
                return Results.BadRequest("That's over.");
            }
            if (!job.Customer) job.Reports.Append(text).Append('\n');
            float left = (float)(job.Heard - job.Started).TotalSeconds + ConnectionSlack - job.Referee.Elapsed;
            long began = Stopwatch.GetTimestamp();
            foreach (var robber in job.Referee.Job.Robbers) (robber.Can, robber.OnPhone) = (_walkers.CanOf(robber.Account), _walkers.IsOnPhone(robber.Account)); // so the others see it
            if (job.TheyreOut) SeeWhoComesHome(job);
            MindSeats(job);
            job.Reply = job.Referee.Hear(text, left);
            TakeSeats(job);
            if (!job.Turned && !job.Customer) NowRobbing(job);
            // Whoever robbed it is long gone, so it's an ordinary day in there again, and the next time's another robbery.
            if (job.Customer && !job.Together.Crews.Values.Any(c => c.IsOpen) && job.Referee.Job.TryCalm())
            {
                var next = new Incident();
                foreach (var j in _jobs.Values.Where(j => j.Gate == job.Gate)) j.Together = next;
            }
            // Whoever's seen them will know them. A player who lives there has a tape for that, and a clerk's gone home by tomorrow.
            foreach (var (lot, account) in job.Referee.Job.TakeFaces())
                if (lot >= 0 || job.Owner == null && job.Referee.Job.House.Business == null) RememberFace(lot >= 0 ? lot : job.Lot, account, robbed: lot < 0);
            // Every report gets a line of its own here, in place of the usual one for a request.
            Terminal.NoRequestLine(request.HttpContext);
            Terminal.Say("HEIST", $"lot {job.Lot}  #{given.Number,-5} {job.Referee.Job.Time,7:0.00}s  {Stopwatch.GetElapsedTime(began).TotalMilliseconds,6:0.00} ms  {Terminal.Short(text.TrimEnd('\n').Replace("\n", " | "), 90)}", Shade.Chatter);
            Tell(job);
            // Going through the front door breaks the police tape across it. Not just its being open, since the police often leave it
            // that way: somebody has to walk through. (Issue 34 gaps)
            var inside = job.Referee.Job;
            if (!inside.Proving && inside.Doors.FindIndex(d => d.Kind == EdgeKind.FrontDoor) is int front and >= 0 && inside.IsOpen(front) && ThroughTheTape(inside, front)) _scenes.BreakTape(job.Lot);
            if (job.Referee.Job.Over) EndAll(job);
            return Results.Ok(new { reply = job.Reply });
        }
    }

    /// <summary>What they've bought goes in their pocket in there too.</summary>
    static void Pocket(Job job)
    {
        while (job.Bought.TryDequeue(out var id))
        {
            Toolbelt.Add(job.Referee.Job.Robbers[job.Referee.Robber].Tools, id, 1);
            job.Referee.ToolsChanged();
        }
    }

    /// <summary>The owner comes home to find somebody in there. Nothing tells them so. They open the door, and look.</summary>
    IResult WalkIn(HttpRequest request, float? x = null, float? y = null, float? z = null, float yaw = 0)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (_jobs.Values.FirstOrDefault(j => j.Owner == who.Id && j.Shop == null && !j.Ended && !j.Customer) is not { } job) return Results.BadRequest("There's nobody in there.");
        if (!_atTheDoor.TryGetValue(who.Id, out var came) || DateTime.UtcNow - came > AtTheDoorLasts) return Results.BadRequest("You're not home.");
        lock (job.Gate)
        {
            job.Referee.Use();
            if (job.Ended) return Results.BadRequest("There's nobody in there.");
            _home.TryRemove(who.Id, out _);
            _atTheDoor.TryRemove(who.Id, out _);
            _walkers.WentIn(who.Id);
            (job.OwnerIn, job.OwnerHeard, job.OwnerNumber, job.OwnerReply) = (true, DateTime.UtcNow, 0, "");
            // With a place to start from, they were home the whole time, and it's the burglar who came to them.
            var company = job.Referee.Job.Company;
            Vector3? at = (company != null || job.OwnerWasHome) && x is { } ax && y is { } ay && z is { } az && float.IsFinite(ax + ay + az + yaw) ? new Vector3(ax, ay, az) : null;
            job.Reports.Append(at is { } here ? FormattableString.Invariant($"owner in {here.X} {here.Y} {here.Z} {yaw}\n") : "owner in\n");
            Terminal.Say("HEIST", at != null ? job.OwnerWasHome && company == null ? $"lot {job.Lot} ► {Terminal.Name(who)} WAS HOME when {job.RobberName} broke in" : $"lot {job.Lot} ► {Terminal.Name(who)} let {job.RobberName} in" : $"lot {job.Lot} ► {Terminal.Name(who)} JUST WALKED IN ON {job.RobberName}", Shade.Loud);
            string state = job.Referee.WalkIn(at, yaw);
            return Results.Ok(new { hour = job.Hour, house = job.House, disarmed = job.Referee.Job.Disarmed, state, outfit = job.Outfit, company = job.Referee.Job.Undercover ? company : null });
        }
    }

    IResult HearOwner(HttpRequest request, Report given)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        // Whichever burglar's referee has them now, if they're in. (Step 4)
        if (_jobs.Values.Where(j => j.Owner == who.Id && j.Shop == null && !j.Customer).OrderByDescending(j => j.OwnerIn).ThenByDescending(j => j.Started).FirstOrDefault() is not { } job) return Results.BadRequest("That's over.");
        if (given.Text is not { Length: < LongestReport } text) return Results.BadRequest("That's too much at once.");
        lock (job.Gate)
        {
            job.Referee.Use();
            Terminal.NoRequestLine(request.HttpContext);
            if (given.Number == job.OwnerNumber) return Results.Ok(new { reply = job.OwnerReply });
            if (given.Number != job.OwnerNumber + 1 || !job.OwnerIn && !job.Ended) return Results.BadRequest("That's over.");
            if (job.Reports.Length + text.Length > MostReports)
            {
                if (job.OwnerIn) Out(job, "'s game sent far more than anybody could do, so they're out of the house");
                return Results.BadRequest("That's over.");
            }
            job.OwnerNumber = given.Number;
            float elapsed = (float)(DateTime.UtcNow - job.OwnerHeard).TotalSeconds;
            job.OwnerHeard = DateTime.UtcNow;
            foreach (string line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries)) job.Reports.Append("owner ").Append(line).Append('\n');
            job.OwnerReply = job.Referee.HearOwner(text, elapsed, out string? died);
            Tell(job);
            if (died == null) return Results.Ok(new { reply = job.OwnerReply });
            job.OwnerReply += $"bill {_money.PayOwnHospital(who.Id, Terminal.Name(who))}\n";
            Out(job, $" was got by their own house: {died}. The burglar's still in there");
            return Results.Ok(new { reply = job.OwnerReply });
        }
    }

    IResult WalkOut(HttpRequest request)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        foreach (var job in _jobs.Values.Where(j => j.Owner == who.Id))
            lock (job.Gate)
            {
                job.Referee.Use();
                if (job.OwnerIn)
                {
                    job.Referee.Use();
                    job.Referee.Job.OtherRan(); // a crew in there, and they got out to call the police (crews)
                    Out(job, " went back out");
                }
            }
        return Results.NoContent();
    }

    static void Out(Job job, string how)
    {
        job.OwnerIn = false;
        job.Referee.WalkOut();
        job.Reports.Append("owner out\n");
        Terminal.Say("HEIST", $"lot {job.Lot} ◄ {job.OwnerName}{how}", Shade.Loud);
    }

    IResult Leave(HttpRequest request, string id)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (!_jobs.TryGetValue(id, out var job) || job.Robber != who.Id || job.Ended) return Results.NoContent();
        lock (job.Gate)
        {
            job.Reply = "";
            Abandon(job, !(job.ShutOnThem && NeverStarted(job))); // nobody pays for a job they never asked for, but anybody else could be having a free look around
            return job.Reply == "" ? Results.NoContent() : Results.Ok(new { reply = job.Reply }); // back to the crew's van (crews)
        }
    }

    /// <summary>Ends whatever this account was in the middle of.</summary>
    void Drop(long account)
    {
        foreach (var job in _jobs.Values.Where(j => j.Robber == account)) Abandon(job, !NeverStarted(job));
    }

    /// <summary>The leader drove off and didn't come back. It's over for everybody, as if the server had stopped it, and nobody gets anything. (Crews)</summary>
    void CallOff(IReadOnlyList<long> members)
    {
        var on = _jobs.Values.Where(j => members.Contains(j.Robber) && !j.Ended && !j.Referee.Job.Proving).ToList();
        foreach (var job in on)
        {
            job.Why = "The van left without you.";
            if (job.Crew != null) job.Crew.Over = true;
            Abandon(job, theirDoing: false);
        }
        _money.VoidHaul(on.Select(j => j.Together.Id).Distinct(), members);
    }

    /// <summary>Walking out counts as dying, unless it was the server that stopped, or they were only shopping.</summary>
    void Abandon(Job job, bool theirDoing = true)
    {
        lock (job.Gate)
        {
            job.Referee.Use();
            if (job.Ended) return;
            if (job.Customer || theirDoing && job.Referee.Job.IsOnlyShopping) job.Referee.CallItOff();
            else job.Referee.Abandon();
            End(job, theirDoing);
        }
    }

    /// <summary>Says in the window what's happened in there since last time.</summary>
    static void Tell(Job job)
    {
        var log = job.Referee.Job.Log;
        for (; job.Shown < log.Count; job.Shown++) Terminal.Say("HEIST", $"lot {job.Lot}         {log[job.Shown].Time,7:0.00}s  ► {log[job.Shown].Text}");
        if (job.Referee.Refusals == job.Refused) return;
        job.Refused = job.Referee.Refusals;
        Terminal.Say("HEIST", $"lot {job.Lot}  {job.RobberName}'s game claimed something that can't happen, and was put back. That's {job.Refused} so far", Shade.Warn);
    }

    void End(Job job, bool theirDoing = true)
    {
        // The owner can't move their money or rebuild until what's gone is really gone.
        job.Settling = true;
        try
        {
            bool sat = RobberOf(job).Seat > 0; // which working it out has them get up from
            WorkOut(job, theirDoing);
            KeepSeat(job, sat);
        }
        finally
        {
            job.Settling = false;
        }
        _money.PayCrews();
    }

    /// <summary>On the floor where they died, or at the bottom of whatever they fell down. Nobody's left lying there for giving up. (Bodies)</summary>
    void LeaveBody(Job job)
    {
        if (job.Referee.Job.Body is not { } floor) return;
        var at = job.Referee.Job.States[RobberOf(job).Id];
        _walkers.Fell(job.Robber, job.Lot, floor with { Y = Math.Min(floor.Y, at.Position.Y) }, at.Yaw, job.Outfit);
    }

    void WorkOut(Job job, bool theirDoing)
    {
        job.Referee.Use();
        StillThere(job);
        job.Ended = true;
        if (job.Customer)
        {
            LeaveShop(job);
            return;
        }
        if (!job.Referee.Job.Proving) _lastRobbed[job.Lot] = DateTime.UtcNow;
        bool back = OutOfCrewJob(job, theirDoing);
        int caughtWith = job.Referee.Job.Outcome == Outcome.Busted ? job.Referee.Job.CaughtWith : 0; // before it goes back
        // Or whoever's still in there finds it hanging in the air, with nobody holding it.
        if (!back && !job.Referee.Job.Proving && job.Referee.Job.Outcome is Outcome.Died or Outcome.Busted) job.Referee.Job.LetGo(dropped: theirDoing && job.Referee.Job.Outcome == Outcome.Died);
        // What was on their belt is on the floor for whoever wants it. A new player's is only for them: dying at a friend's isn't a way to hand it over.
        var belt = new Dictionary<string, int>(job.Referee.Job.Tools);
        if (!job.Referee.Job.Proving && !job.IsOurs)
        {
            if (theirDoing && job.Referee.Job.Outcome == Outcome.Died) job.Referee.Job.DropTools(_money.Insured().Contains(job.Robber) ? job.Robber : 0);
            else if (!theirDoing && job.Referee.Job.Outcome == Outcome.Died) job.Referee.Job.PutBackPiles();
            _scenes.KeepTools(job.Lot, ToolPile.Write(job.Referee.Job.Piles));
        }
        if (_bodiesStay) LeaveBody(job);
        job.Referee.Leave();
        // Whoever's still in there keeps the house going. What it's like after is saved when the last one's out. (Issue 34)
        // And last is the last of whoever's robbing it, since somebody can still be in there buying milk.
        bool last = !_jobs.Values.Any(j => j != job && !j.Ended && j.Gate == job.Gate && !j.Customer), empty = !_jobs.Values.Any(j => j != job && !j.Ended && j.Gate == job.Gate);
        // Somebody else is still in there with the owner: they deal with the owner now. (Issue 34, step 4)
        if (job.OwnerIn && !last && _jobs.Values.FirstOrDefault(j => j != job && !j.Ended && j.Gate == job.Gate && !j.Customer) is { } still)
        {
            (still.OwnerIn, still.OwnerHeard, still.OwnerNumber, still.OwnerReply) = (true, job.OwnerHeard, job.OwnerNumber, job.OwnerReply);
            still.Referee.TakeOwner();
            job.OwnerIn = false;
        }
        if (job.OwnerIn && job.Owner is { } inside)
        {
            job.OwnerIn = false; // they've got the place to themselves again
            if (!empty) job.Referee.WalkOut();
            _lots[inside] = job.Lot;
            _home[inside] = DateTime.UtcNow;
        }
        var result = job.Referee.Job;
        Tell(job);
        // Whoever has the van is who they're after. The rest of a crew go in it, or on foot.
        bool pursued = result.Pursued && !job.IsOurs && (LeaderOf(job.Robber) ?? job.Robber) == job.Robber;
        var after = pursued ? result.CarAfterThem() : null;
        if (pursued) result.AllGoAfterThem();
        string took = $"{result.Time:0.0}s inside, put back {job.Referee.Refusals} times";
        if (result.Proving)
        {
            if (result.Outcome == Outcome.Proved) _houses.GoLive(job.Robber, job.House, job.Shop == null ? Houses.Which.House : job.Shop.Opened ? Houses.Which.Opened : Houses.Which.Bought);
            Terminal.Say("HEIST", result.Outcome == Outcome.Proved ? $"lot {job.Lot} ◄ {job.RobberName} PROVED IT. The house is open to burglars ({took})"
                : $"lot {job.Lot} ◄ {job.RobberName} didn't prove it: {result.CauseOfDeath} ({took})", Shade.Loud);
            return;
        }
        if (!theirDoing && NeverStarted(job))
        {
            // Their game never said a thing, so nothing happened in there and there's nothing to tape.
            _noShows[(job.Robber, job.Lot)] = DateTime.UtcNow;
            Terminal.Say("HEIST", $"lot {job.Lot} ◄ {job.RobberName} never went in ({took})");
            return;
        }
        var stolen = result.Stolen.Where(l => l.Id != Catalog.EmptySlot).ToList();
        // Nobody gets more vault cash than there is now, whatever the owner spent while they were in there.
        if (job.Owner is { } holder && stolen.Any(l => l.InVault))
        {
            int there = _money.VaultOf(holder);
            stolen = [.. stolen.Select(l =>
            {
                if (!l.InVault) return l;
                int take = Math.Min(l.Value, there);
                there -= take;
                return new LootDef { Id = l.Id, Name = l.Name, Size = l.Size, InVault = true, Value = take };
            }).Where(l => !l.InVault || l.Value > 0)];
        }
        // Or more out of a shop's register and safe than it's got, if the owner's been by for some of it.
        if (job.Shop != null) stolen = Business.NoMoreCashThan(_shops.CashIn(job.Lot), stolen);
        List<LootDef> insured = [];
        if (stolen.Count > 0 && job.Owner is { } insuredBy)
            (stolen, insured) = _houses.Insure(insuredBy, job.Shop == null ? Houses.Which.House : job.Shop.Opened ? Houses.Which.Opened : Houses.Which.Bought, stolen, job.Whose.Keys);
        if (insured.Count > 0) Terminal.Say("HEIST", $"lot {job.Lot}  ${insured.Sum(l => l.Value)} of that was a new player's, so it's insured and goes back");
        Terminal.Say("HEIST", result.Outcome == Outcome.Busted ? $"lot {job.Lot} ◄ {job.RobberName} GOT BUSTED. {(stolen.Count > 0 ? $"The crew keeps the {stolen.Count} they'd loaded, and the rest" : "Everything")} goes back ({took})"
            : result.Outcome != Outcome.Escaped ? $"lot {job.Lot} ◄ {job.RobberName} DIED: {result.CauseOfDeath}. {(back ? $"What they had is on the floor, {stolen.Count} of theirs are in the crew van, and they can go back in" : "Everything goes back")} ({took})"
            : stolen.Count == 0 ? $"lot {job.Lot} ◄ {job.RobberName} GOT AWAY with nothing ({took})"
            : $"lot {job.Lot} ◄ {job.RobberName} GOT AWAY with ${stolen.Sum(l => l.Value)}: {Terminal.Short(string.Join(", ", stolen.Select(l => l.Name)), 80)} ({took})", Shade.Loud);
        // A shop's cameras catching somebody is news, and so is police bodycam footage from anywhere. Only once, when the last one's out. (Issue 34)
        var bodycams = job.Referee.Tapes.Where(t => t.IsBodycam && t.Frames.Any(f => f.SawRobber)).ToList();
        if (last && job.Together.Aired) { } // a crew that all died and went back in is only news the once
        else if (last && job.OnNews != null && job.Referee.Tapes.Any(t => t.Frames.Any(f => f.SawRobber))) Air(job, result.Outcome, job.Referee.Tapes, job.OnNews);
        else if (last && bodycams.Count > 0) Air(job, result.Outcome, bodycams, BodycamNews);
        // What comes back by itself is gone till then, and the alarm and the police carry on. A player's house only gets back what they buy. (Issue 34)
        bool Restocks(LootDef l) => !Catalog.IsCash(l.Id) && !l.InVault && !job.IsOurs && job.Hoard.Count == 0 && (job.Owner == null || job.Shop is { } sells && (!sells.Opened || l.Id == "cash_register"));
        _scenes.After(job.Lot, job.Began, result, stolen.Where(Restocks));
        if (stolen.Count > 0 || result.HasCalled) _trouble.Add(job.Lot);
        if (empty && job.Start.Length > 0) LeaveIt(job.Lot, Leftovers.Take(result, job.Start), job.Started);
        if (empty && result.Empty && (result.StillGoing || job.Crew is { Waits: true }) && !result.Undercover) _live[job.Lot] = (job, DateTime.UtcNow); // it carries on without them (Step 3.4)
        if (!job.IsOurs) Settle(job, stolen, insured, theirDoing, belt, caughtWith, back);
        if (pursued)
        {
            (Vector2, float, float, int)? car = after is { } a ? (Road.OutOfLot(job.Lot, a.at.X, a.at.Z), (a.yaw + Road.Lot(job.Lot).yaw) % 360, a.wait, a.officer) : null;
            bool alone = job.Shares.Count <= 1;
            DroveOff(job.Robber, job.Lot, car, alone ? stolen.Where(l => l.InVault).Sum(l => l.Value) : 0, (stolen.Count + insured.Count > 0, alone));
        }
        // A crash or a restart isn't anybody stopping them.
        bool stopped = !job.IsOurs && (result.Outcome == Outcome.Busted || theirDoing && result.Outcome != Outcome.Escaped);
        if (job.Owner is not { } owner)
        {
            if (stolen.Count > 0 && !job.IsOurs) TakeFromOurs(job, stolen);
            if (stopped) _money.SettleBounty(job.Robber, null, "", result.Outcome == Outcome.Busted);
            return;
        }

        var returned = stolen.Where(l => l.Yours).ToList();
        foreach (var item in stolen.Where(l => job.Shop == null && StolenGoods.CanTell(l)))
        {
            // It's still whoever's it was first, however many times it gets stolen.
            bool hot = job.Whose.TryGetValue(item, out long victim);
            if (hot) _cards.Unmark(item.Id, victim, owner);
            if (job.IsOurs) Hoard(job, item, hot ? victim : owner);
            else if (!item.Yours) _cards.Mark(item.Id, hot ? victim : owner, job.Robber);
        }
        if (returned.Count > 0) _money.TakeBack(job.Robber, returned, !_money.IsCleanedOut(job.Robber, job.Lot));
        if (stolen.Count > 0 && !job.IsOurs) _money.RaiseBounty(job.Robber, job.Lot, stolen.Where(l => !l.Yours).Sum(l => l.Value), !stopped); // nobody's looking for someone who took their own things
        // After that, so what they'd put in the crew's van before they were stopped is in it.
        if (stopped) _money.SettleBounty(job.Robber, owner, job.Shop == null ? "house" : "shop", result.Outcome == Outcome.Busted);
        // Getting even: robbing somebody you've seen the face of, who robbed you. Half as much again. (0.8)
        int haul = stolen.Where(l => !l.Yours).Sum(l => l.Value);
        if (job.Shop == null) GetEven(job, owner, haul);
        if (job.Shop == null) _houses.Lose(owner, stolen);
        else if (stolen.Count > 0)
        {
            _shops.Lose(job.Lot, stolen);
            _money.CleanOut(job.Robber, job.Lot);
        }
        // Nobody's going to tell them why their front door's open.
        int front = result.Doors.FindIndex(d => d.Kind == EdgeKind.FrontDoor);
        if (front >= 0 && job.Shop == null && result.Outcome != Outcome.Busted) _houses.LeaveDoor(owner, job.Lot, result.IsOpen(front));
        // Only from when they came in, unless their crew was in there already.
        float from = job.Film.From;
        var footage = Starring(job, Tape.Since(job.Referee.Tapes, from, id => result.Entities[id].Kind == EntityKind.Robber));
        var noticed = Grudges.Look(result, footage);
        // Tried the handle and walked off. Unless a camera got them, there's nothing on it to watch. A crew's in it together, so theirs always counts. (0.9)
        if (result.LeftItAlone && !noticed.Seen && job.Shares.Count <= 1 && job.Film.Tape == 0 && !_jobs.Values.Any(j => j != job && !j.Ended && j.Film == job.Film))
        {
            Terminal.Say("TAPE", $"lot {job.Lot}  {job.RobberName} left it alone, so there's no tape");
            return;
        }
        byte[] tapes = Squeeze(Tape.Write(footage)), reports = Squeeze(job.Reports.ToString());
        Terminal.Say("TAPE", $"lot {job.Lot}  a tape is waiting for {job.OwnerName}: {Terminal.Size(tapes.Length)} of what the cameras saw, {Terminal.Size(reports.Length)} of everything");
        int card = noticed.Seen ? _cards.For(owner, job.Robber) : 0;
        Terminal.Say("TAPE", $"lot {job.Lot}  {(card == 0 ? "nobody saw who it was" : $"{job.RobberName} is burglar {card} to {job.OwnerName}{(noticed.InPerson ? ", who saw them in person" : "")}")}");
        // The reports are the complete recording: run them past a Referee again and the same thing happens.
        // The first of a crew out makes the owner's tape. The rest go on it too, and the last one out puts all the footage on it. (Step 3.5)
        long leader = job.Film.Tape;
        long id = _database.Run("""
            INSERT INTO robberies (owner, robber, at, hour, outcome, house, log, stolen, tapes, reports, card, met, tools, entry, outfit, incident, face, crew)
            VALUES ($owner, $robber, $at, $hour, $outcome, $house, $log, $stolen, $tapes, $reports, $card, $met, $tools, $entry, $outfit, $incident, $face, $crew)
            RETURNING id
            """, c => (long)c.ExecuteScalar()!, ("$incident", leader),
            ("$owner", owner), ("$robber", job.Robber), ("$at", new DateTimeOffset(job.Began).ToUnixTimeSeconds()), ("$hour", (job.Hour + from * 24 / TownClock.DaySeconds) % 24),
            ("$outcome", result.Outcome.ToString()), ("$house", job.House + Hiding),
            ("$log", LogOf(result, from)),
            ("$stolen", string.Join("\n", stolen.Select(l => $"{l.Value} {l.Name}").Concat(insured.Select(l => $"0 {l.Name}{Shop.Returned}")))), ("$tapes", tapes), ("$reports", reports),
            ("$crew", job.Shares.Count > 1 ? CrewName(job.Robber) ?? "" : ""), ("$card", card), ("$met", noticed.InPerson), ("$tools", noticed.Tools), ("$entry", noticed.Entry), ("$outfit", job.Outfit), ("$face", noticed.Face));
        if (leader == 0) job.Film.Tape = id;
        else if (!_jobs.Values.Any(j => j != job && !j.Ended && j.Film == job.Film))
        {
            // There's more on it now than there was, so it's a new tape again, even if they've had a look at it already.
            _database.Run("UPDATE robberies SET tapes = $tapes, outcome = $outcome, log = $log, seen = 0 WHERE id = $id", c => c.ExecuteNonQuery(),
                ("$tapes", tapes), ("$outcome", result.Outcome.ToString()), ("$log", LogOf(result, from)), ("$id", leader));
            Terminal.Say("TAPE", $"lot {job.Lot}  that's all of that crew: one tape for the lot of them");
        }
    }

    /// <summary>A shop's cameras caught somebody, so it's on the news. Only the last few are kept.</summary>
    /// <summary>What the news calls footage from a house, which it doesn't name.</summary>
    const string BodycamNews = "Police bodycam";

    /// <summary>A tape's about whoever's first in it, and somebody who came in to shop wasn't.</summary>
    static List<Tape> Starring(Job job, List<Tape> tapes) => job.Film.Star == 0 ? tapes : Tape.Swap(tapes, 0, job.Film.Star);

    /// <summary>
    /// Somebody who was only shopping has gone. Nobody's been robbed by them, so there's no tape, no news, and nobody after them, and they
    /// have whatever's in their pockets. (docs/plan-seamless.md, step 1)
    /// </summary>
    void LeaveShop(Job job)
    {
        var house = job.Referee.Job;
        Pocket(job);
        if (house.Me.Outcome == Outcome.InProgress) house.CallItOff();
        if (job.Number > 0) _money.ComeBack(job.Robber, house.Tools);
        if (job.IsGuest) _stayed[job.Robber] = (job.Lot, DateTime.UtcNow);
        job.Referee.Leave();
        Tell(job);
        Terminal.Say("HEIST", $"lot {job.Lot} ◄ {job.RobberName} {(job.IsGuest ? "isn't in there any more" : "is done shopping")}");
        if (_jobs.Values.Any(j => j != job && !j.Ended && j.Gate == job.Gate)) return;
        // Last one out. If it's been robbed since the first one came in, it's left how that left it.
        if ((house.Robbed || house.TimesCalmed > 0) && job.Start.Length > 0) LeaveIt(job.Lot, Leftovers.Take(house, job.Start), job.Started);
        if (house.StillGoing || job.Together.Crews.Values.Any(c => c.Waits)) _live[job.Lot] = (job, DateTime.UtcNow);
    }

    void Air(Job job, Outcome outcome, List<Tape> tapes, string name)
    {
        job.Together.Aired = true;
        _database.Run("""
            INSERT INTO news_tapes (at, hour, shop, outcome, house, tapes, outfit) VALUES ($at, $hour, $shop, $outcome, $house, $tapes, $outfit);
            DELETE FROM news_tapes WHERE id NOT IN (SELECT id FROM news_tapes ORDER BY id DESC LIMIT 10);
            """, c => c.ExecuteNonQuery(),
            ("$at", new DateTimeOffset(job.Began).ToUnixTimeSeconds()), ("$hour", (job.Hour + job.Film.From * 24 / TownClock.DaySeconds) % 24), ("$shop", name), ("$outcome", outcome.ToString()),
            ("$house", job.House + Hiding), ("$tapes", Squeeze(Tape.Write(Starring(job, Tape.Since(tapes, job.Film.From, id => job.Referee.Job.Entities[id].Kind == EntityKind.Robber))))), ("$outfit", job.Outfit));
        Terminal.Say("TAPE", $"lot {job.Lot}  the {name} tape is on the news");
    }

    /// <summary>The shop robbery on the news. It's anybody's to watch, and it doesn't say who did it.</summary>
    IResult NewsTape(HttpRequest request, long id)
    {
        if (_accounts.WhoIs(request) is null) return Results.Unauthorized();
        var found = _database.Run("SELECT at, hour, shop, outcome, house, tapes, outfit FROM news_tapes WHERE id = $id", command =>
        {
            using var row = command.ExecuteReader();
            return !row.Read() ? null : new { at = row.GetInt64(0), hour = row.GetFloat(1), shop = row.GetString(2), outcome = row.GetString(3), house = row.GetString(4), tapes = Unsqueeze((byte[])row.GetValue(5)), outfit = row.GetString(6) };
        }, ("$id", id));
        return found == null ? Results.BadRequest("That's old news.") : Results.Ok(found);
    }

    static string LogOf(BreakIn job, float from) => string.Join("\n", job.Log.Where(l => l.Time >= from).Select(l => FormattableString.Invariant($"{l.Time - from:0.##} {l.Text}")));

    /// <summary>Robbing somebody who robbed them, whose face they've seen: half as much again, and the mark comes off the door.</summary>
    void GetEven(Job job, long with, int haul)
    {
        if (job.Referee.Job.Outcome != Outcome.Escaped || haul <= 0 || _cards.GotEven(job.Robber, with) is not { } even) return;
        int bonus = haul / 2;
        _money.Bonus(job.Robber, bonus, $"You got even with {even}. ${bonus:n0} on top.");
        Terminal.Say("HEIST", $"lot {job.Lot}  {job.RobberName} got even: ${bonus} bonus");
    }

    /// <summary>They've robbed a house of ours. If one of our burglars lives there, what he stole is gone from it for good.</summary>
    void TakeFromOurs(Job job, List<LootDef> stolen)
    {
        if (_hideouts.On(job.Lot) is { } home) GetEven(job, IdOf(home.Who), stolen.Where(l => !l.Yours).Sum(l => l.Value));
        var hoard = stolen.Where(job.Hoard.ContainsKey).ToList();
        foreach (var item in hoard)
        {
            _hideouts.Take(job.Hoard[item].Id);
            if (!item.Yours) _cards.Mark(item.Id, job.Hoard[item].Victim, job.Robber);
        }
        var returned = hoard.Where(l => l.Yours).ToList();
        if (returned.Count > 0) _money.TakeBack(job.Robber, returned, !_money.IsCleanedOut(job.Robber, job.Lot));
        _money.CleanOut(job.Robber, job.Lot);
        if (hoard.Count > 0)
        {
            _houses.LooksDifferent(job.Lot);
            Terminal.Say("HEIST", $"lot {job.Lot}  {hoard.Count} of those had been stolen by one of ours, and {returned.Count} went back to whoever they were stolen from");
        }
    }

    /// <summary>What it means for the burglar: the loot, the tools, and the bills.</summary>
    void Settle(Job job, List<LootDef> stolen, List<LootDef> insured, bool theirDoing, Dictionary<string, int> belt, int caughtWith, bool back)
    {
        var result = job.Referee.Job;
        if (theirDoing && job.Cased > 0 && !result.NeverRobbed)
            foreach (long cased in job.CasedBy) _casings.UseUp(cased, job.Lot);
        if (result.Company != null && (result.WasMade || theirDoing && result.Outcome != Outcome.Escaped)) _money.LoseDisguise(job.Robber, job.RobberName);
        if (result.Outcome == Outcome.Busted)
        {
            if (job.Shares.Count > 1) _money.ArrestedOn(job.Together.Id, job.Robber);
            _money.Bust(job.Robber, job.RobberName, result.Tools, caughtWith, Records?.Of(job.Robber).Busted == 0, result.Me.ShovedCops > 0);
            Records?.WasBusted(job.Robber);
            if (job.Shares.Count > 1) _money.GainForCrew(job.Robber, LeaderOf(job.Robber) ?? job.Robber, job.Shares, stolen, insured, job.Together.Id); // they'd loaded it before that
            MightTalk(job);
        }
        // It's split among whoever was in on it when it started, whether or not they've left the crew or it's broken up since. With nobody leading, it's theirs to unload.
        else if (result.Outcome == Outcome.Escaped && job.Shares.Count > 1) _money.GainForCrew(job.Robber, LeaderOf(job.Robber) ?? job.Robber, job.Shares, stolen, insured, job.Together.Id);
        else if (result.Outcome == Outcome.Escaped) _money.Gain(job.Robber, stolen, insured);
        else if (theirDoing)
        {
            _money.ChargeForDying(job.Robber, job.RobberName, vanWaits: back);
            if (stolen.Count + insured.Count > 0) _money.GainForCrew(job.Robber, LeaderOf(job.Robber) ?? job.Robber, job.Shares, stolen, insured, job.Together.Id); // they'd loaded it before that
        }
        if (result.Outcome == Outcome.Escaped) _money.ComeBack(job.Robber, result.Tools);
        if (result.Outcome == Outcome.Escaped && stolen.Count + insured.Count > 0) Records?.GotAway(job.Robber, job.Shares.Count <= 1);
        if (result.Outcome == Outcome.Escaped && job.Shop == null)
            Metrics?.Note("job", job.Shares.Count > 1 ? "crew" : "solo", stolen.Sum(l => l.Value), Math.Max(1, job.Shares.Count), (DateTime.UtcNow - job.Started).TotalSeconds);
        // Getting away from somebody's shop is getting away, the same as from a house.
        if (theirDoing && result.Outcome is not (Outcome.Escaped or Outcome.Busted)) _money.Caught(job.Robber, job.Lot, belt);
        else if (theirDoing) _money.WentBack(job.Robber, job.Lot);
    }

    /// <summary>A crewmate got caught. They might talk, likelier the louder it got, and then the rest of the crew has a bounty too. (Crews)</summary>
    void MightTalk(Job job)
    {
        // Whoever was in on it, and not whoever's joined since, or has been stopped already and settled up.
        var mates = job.Shares.Where(m => m != job.Robber && job.Crew?.Arrested.ContainsKey(m) != true && job.Crew?.Died.ContainsKey(m) != true).ToList();
        if (mates.Count == 0) return;
        var result = job.Referee.Job;
        float odds = CrewRules.TalkOdds(result);
        bool talked = Random.Shared.NextDouble() < odds;
        Terminal.Say("HEIST", $"lot {job.Lot}  {job.RobberName} was in a crew. {odds:P0} they talk: {(talked ? "THEY TALKED" : "they kept quiet")}", talked ? Shade.Loud : Shade.Normal);
        if (!talked) return;
        int carried = job.Referee.Job.Robbers[job.Referee.Robber].Took.Sum(i => result.House.Loot[i].Value);
        int bounty = Math.Max(CrewRules.TracedLeast, carried * Shop.BountyPercent / 100);
        foreach (long mate in mates) _money.Traced(mate, bounty);
    }

    /// <summary>Puts the break-ins from before there were cards on cards of their own.</summary>
    void GoThroughOldTapes()
    {
        var old = _database.Run("SELECT id, owner, robber, house, tapes FROM robberies WHERE card < 0 ORDER BY id", command =>
        {
            using var row = command.ExecuteReader();
            var found = new List<(long id, long owner, long robber, string house, byte[] tapes)>();
            while (row.Read()) found.Add((row.GetInt64(0), row.GetInt64(1), row.GetInt64(2), row.GetString(3), (byte[])row.GetValue(4)));
            return found;
        });
        foreach (var (id, owner, robber, text, tapes) in old)
        {
            var noticed = new Grudges.Noticed();
            try
            {
                var house = HouseFile.Read(text);
                house.FillSafes(Catalog.EmptySlot, text.Contains(Hiding));
                noticed = Grudges.Look(new BreakIn(house), Tape.Read(Unsqueeze(tapes)));
            }
            catch (Exception e) when (e is FormatException or OverflowException or InvalidDataException or IndexOutOfRangeException)
            {
                Terminal.Say("TAPE", $"tape {id} is too old to make out", Shade.Warn);
            }
            _database.Run("UPDATE robberies SET card = $card, tools = $tools, entry = $entry WHERE id = $id", c => c.ExecuteNonQuery(),
                ("$card", noticed.Seen ? _cards.For(owner, robber) : 0), ("$tools", noticed.Tools), ("$entry", noticed.Entry), ("$id", id));
        }
        if (old.Count > 0) Terminal.Say("TAPE", $"went through {old.Count} old tapes to see who's on them");
    }

    /// <summary>
    /// For an owner who's come back and found somebody in there: what their cameras are seeing right now. It's the same
    /// as what ends up on the tapes, a little at a time. After is how much of it they've got already.
    /// </summary>
    IResult Watch(HttpRequest request, float after = -1)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        Terminal.NoRequestLine(request.HttpContext); // a few of these every second
        // It's kept for a moment after it's over, so that they see how it ended.
        if (_jobs.Values.Where(j => j.Owner == who.Id && j.Shop == null && !j.Customer).MaxBy(j => j.Started) is not { } job) return Results.BadRequest("There's nobody in there.");
        if (!_watching.ContainsKey(who.Id) || after < 0) Terminal.Say("TAPE", $"lot {job.Lot}  {Terminal.Name(who)} is watching it happen");
        _watching[who.Id] = DateTime.UtcNow;
        lock (job.Gate)
        {
            job.Referee.Use();
            var now = job.Referee.Job;
            return Results.Ok(new
            {
                time = now.Time, over = job.Ended, outcome = now.Outcome.ToString(), hour = job.Hour, house = after < 0 ? job.House : "",
                tapes = Tape.Write(job.Referee.Tapes, after), called = now.HasCalled, police = now.HasCalled ? Math.Max(0, now.PoliceAt - now.Time) : -1,
                log = string.Join("\n", now.Log.Where(l => l.Time > after).Select(l => FormattableString.Invariant($"{l.Time:0.##} {l.Text}"))),
            });
        }
    }

    /// <summary>
    /// For an operator on a server that's set to let them watch: every break-in going on, as it stands this moment. Have
    /// is the ones their game has the house for already. Anybody else is told there's no such thing.
    /// </summary>
    IResult Live(HttpRequest request, string have = "")
    {
        if (_accounts.WhoIs(request) is not { } who || !_houses.SeesAll(who)) return Results.NotFound();
        Terminal.NoRequestLine(request.HttpContext); // several of these every second
        var known = have.Split(',');
        var jobs = new List<object>();
        foreach (var job in _jobs.Values)
        {
            if (job.Ended || job.AtOnce) continue;
            lock (job.Gate)
            {
                job.Referee.Use();
                var now = job.Referee.Job;
                string key = job.Id[..8];
                var states = new StringBuilder();
                foreach (var (kind, index, id) in now.Everything())
                    states.Append((int)kind).Append(' ').Append(index).Append(' ').Append(StateText.Write(now.States[id])).Append('\n');
                jobs.Add(new { job.Lot, key, proving = now.Proving, time = now.Time, hour = job.Hour, outfit = job.Outfit, house = known.Contains(key) ? "" : HouseFile.Write(now.House), states = states.ToString() });
            }
        }
        return Results.Ok(new { jobs });
    }

    /// <summary>Marks a tape from since there were places to hide things, which have numbers of their own.</summary>
    const string Hiding = HouseLayout.Hiding;

    /// <summary>What's on the neighborhood news: the last few break-ins anywhere, and nothing about whose they were.</summary>
    IResult News(HttpRequest request)
    {
        if (_accounts.WhoIs(request) is null) return Results.Unauthorized();
        var found = _database.Run("SELECT at, outcome, stolen, crew FROM robberies WHERE at > $since ORDER BY id DESC LIMIT 5", command =>
        {
            using var row = command.ExecuteReader();
            var lines = new List<(long at, string line)>();
            while (row.Read()) lines.Add((row.GetInt64(0), Newsroom.Report((Database.Now - row.GetInt64(0)) / 3600f, row.GetString(1), row.GetString(2), row.GetString(3))));
            return lines;
        }, ("$since", Database.Now - Newsroom.OldNews));
        long tape = _database.Run("SELECT COALESCE(MAX(id), 0) FROM news_tapes WHERE at > $since", c => Convert.ToInt64(c.ExecuteScalar()), ("$since", Database.Now - Newsroom.OldNews));
        var painted = Painted(4);
        found.AddRange(painted.Select(p => (p.at, p.line)));
        return Results.Ok(new { news = string.Join("\n", found.OrderByDescending(f => f.at).Select(f => f.line)), tape, pieces = painted.Select(p => p.piece + 1) }); // 0 would be none
    }

    IResult List(HttpRequest request)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        var tapes = _database.Run("SELECT id, at, seen, label, hour, kept FROM robberies WHERE owner = $owner AND NOT binned AND (kept OR id IN (SELECT id FROM robberies WHERE owner = $owner AND NOT binned AND incident = 0 ORDER BY id DESC LIMIT 60)) AND incident = 0 ORDER BY id DESC", command =>
        {
            using var row = command.ExecuteReader();
            var found = new List<object>();
            while (row.Read()) found.Add(new { id = row.GetInt64(0), at = row.GetInt64(1), seen = row.GetBoolean(2), label = row.GetString(3), hour = row.GetFloat(4), kept = row.GetBoolean(5) });
            return found;
        }, ("$owner", who.Id));
        var (robbed, stopped) = Tally(who.Id);
        return Results.Ok(new { tapes, robbed, stopped });
    }

    /// <summary>How many times they've been robbed, and how many of those got nothing. Only what they've watched, so a new tape isn't given away.</summary>
    (int robbed, int stopped) Tally(long owner)
    {
        var rows = _database.Run("SELECT id, incident, stolen != '' FROM robberies WHERE owner = $owner AND seen", command =>
        {
            using var row = command.ExecuteReader();
            var found = new List<(long id, long incident, bool took)>();
            while (row.Read()) found.Add((row.GetInt64(0), row.GetInt64(1), row.GetBoolean(2)));
            return found;
        }, ("$owner", owner));
        var lost = rows.Where(r => r.took).Select(r => r.incident == 0 ? r.id : r.incident).ToHashSet(); // the crew's all on the one
        var mine = rows.Where(r => r.incident == 0).ToList();
        return (mine.Count, mine.Count(r => !lost.Contains(r.id)));
    }

    /// <summary>Writes on a tape, keeps it for good, or throws it out. What was on it still counts for the cork board.</summary>
    IResult Label(HttpRequest request, long id, Relabel given)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        string label = Grudges.Tidy(given.Label ?? "");
        int found = _database.Run("UPDATE robberies SET label = $label, binned = $binned, kept = COALESCE($kept, kept) WHERE id = $id AND owner = $owner", c => c.ExecuteNonQuery(),
            ("$label", label), ("$binned", given.Binned), ("$kept", (object?)given.Kept ?? DBNull.Value), ("$id", id), ("$owner", who.Id));
        return found == 0 ? Results.BadRequest("There's no such tape.") : Results.Ok(new { label });
    }

    /// <summary>What's on the alarm panel about a break-in, for an owner with nothing to play the tape on.</summary>
    IResult AlarmLog(HttpRequest request, long id)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        var found = _database.Run("SELECT hour, log FROM robberies WHERE id = $id AND owner = $owner", command =>
        {
            using var row = command.ExecuteReader();
            return !row.Read() ? null : new { hour = row.GetFloat(0), log = row.GetString(1) };
        }, ("$id", id), ("$owner", who.Id));
        return found == null ? Results.BadRequest("There's no such tape.") : Results.Ok(found);
    }

    /// <summary>One break-in, as the owner gets to see it. It never says who it was.</summary>
    IResult Tapes(HttpRequest request, long id)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        var found = _database.Run("UPDATE robberies SET seen = 1 WHERE id = $id AND owner = $owner RETURNING hour, outcome, house, log, stolen, tapes, card, outfit, at, face, robber", command =>
        {
            using var row = command.ExecuteReader();
            return !row.Read() ? null : new
            {
                hour = row.GetFloat(0), outcome = row.GetString(1), house = row.GetString(2), log = row.GetString(3), stolen = row.GetString(4), tapes = Unsqueeze((byte[])row.GetValue(5)), card = row.GetInt32(6), outfit = row.GetString(7), at = row.GetInt64(8), face = row.GetBoolean(9), robber = row.GetInt64(10),
            };
        }, ("$id", id), ("$owner", who.Id));
        if (found != null) Terminal.Say("TAPE", $"{Terminal.Name(who)} is watching tape {id}");
        if (found == null) return Results.BadRequest("There's no such tape.");
        // Anybody else who was in on it: what they took, and who they were if the owner knows them. (Step 3.5)
        var others = _database.Run("UPDATE robberies SET seen = 1 WHERE incident = $id AND owner = $owner RETURNING stolen, card, robber, face", command =>
        {
            using var row = command.ExecuteReader();
            var list = new List<(string stolen, int card, long robber, bool face)>();
            while (row.Read()) list.Add((row.GetString(0), row.GetInt32(1), row.GetInt64(2), row.GetBoolean(3)));
            return list;
        }, ("$id", id), ("$owner", who.Id));
        // Somebody who died and came back is on it once for each time, and still only one of them.
        string stolen = string.Join("\n", others.Select(o => o.stolen).Prepend(found.stolen).Where(s => s != ""));
        var also = others.Where(o => o.card > 0).Select(o => Grudges.NameOf(o.card, _database.Run("SELECT name FROM cards WHERE owner = $owner AND number = $card",
            c => c.ExecuteScalar() as string ?? "", ("$owner", who.Id), ("$card", o.card)))).Distinct().ToArray();
        // The same burglar as before? That's all it ever says about who it was.
        var (name, times) = found.card <= 0 ? ("", 0) : _database.Run("SELECT name, (SELECT COUNT(*) FROM robberies r WHERE r.owner = c.owner AND r.card = c.number AND r.id <= $id AND (r.seen OR r.met)) FROM cards c WHERE owner = $owner AND number = $card", command =>
        {
            using var row = command.ExecuteReader();
            return row.Read() ? (row.GetString(0), row.GetInt32(1)) : ("", 0);
        }, ("$id", id), ("$owner", who.Id), ("$card", found.card));
        // Whether it shows a face, and if it does, whether that's put a red X on a door.
        var faces = others.Where(o => o.face).Select(o => o.robber).Concat(found.face ? [found.robber] : []).ToHashSet();
        bool marked = faces.Count > 0 && _cards.Marked(who.Id).Keys.Any(r => faces.Contains(r) && HasDoor(r));
        var (robbed, stopped) = Tally(who.Id);
        return Results.Ok(new { robbed, stopped, face = faces.Count > 0, marked, found.hour, found.outcome, found.house, found.log, stolen, found.tapes, who = found.card <= 0 ? "" : Grudges.NameOf(found.card, name), times, found.outfit, found.at, also, burglars = others.Select(o => o.robber).Append(found.robber).Distinct().Count() });
    }

    /// <summary>Whether there's a house out there to put an X on. Ours have hideouts, apart from the one who only comes for Christmas.</summary>
    bool HasDoor(long robber) => robber < 0 ? _hideouts.LotOf((int)-robber) != null : _houses.LotOf(robber) is { } lot && _houses.OnLot(lot)?.Live != null;

    static byte[] Squeeze(string text)
    {
        using var bytes = new MemoryStream();
        using (var zip = new GZipStream(bytes, CompressionLevel.Optimal)) zip.Write(Encoding.UTF8.GetBytes(text));
        return bytes.ToArray();
    }

    static string Unsqueeze(byte[] bytes)
    {
        using var zip = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress);
        return new StreamReader(zip, Encoding.UTF8).ReadToEnd();
    }

    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        try
        {
            for (int tick = 1; await timer.WaitForNextTickAsync(stopping); tick++)
            {
                // Whatever goes wrong in here is said and sent, and the next tick goes on. Left to escape, it would stop the whole server.
                try
                {
                    Tick(tick, stopping);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    Terminal.Say("ERROR", $"housekeeping went wrong, and carries on: {e.GetType().Name}: {e.Message}", Shade.Fail);
                    Reports.Own("Housekeeping went wrong", e);
                }
            }
        }
        catch (OperationCanceledException)
        {
            foreach (var job in _jobs.Values) Abandon(job, theirDoing: false);
        }
    }

    void Tick(int tick, CancellationToken stopping)
    {
        Every();
        _money.PayCrews(); // or a crew that nobody came back to
        _walkers.Tidy();
        if (tick % 6 == 0 || _town.BurglarsHurry) SendSomebody(stopping);
        // Once a minute, so a quiet window still shows it's alive.
        if (tick % 12 == 0 && Doors.TakeTurnedAway() is > 0 and var away)
            Terminal.Say("WARN", $"turned away {away} requests that came too fast in the last minute", Shade.Warn);
        if (tick % 12 == 0)
            Terminal.Say("SYS", $"pulse  up {Terminal.Uptime:d\\.hh\\:mm\\:ss}  at home {_home.Keys.Count(IsHome)}  on the street {_walkers.CountOut}  break-ins {_jobs.Values.Count(j => !j.Ended)}  requests {Terminal.TakeAsked()}  " +
                $"memory {GC.GetTotalMemory(false) / 1_000_000} MB  town clock {TownClock.Show(Town.Hour)}", Shade.Chatter);
        foreach (var job in _jobs.Values)
        {
            // One break-in going wrong mustn't stop the others being looked after.
            try
            {
                if (!job.Ended && DateTime.UtcNow - job.Heard > GoneQuiet) Terminal.Say("HEIST", $"lot {job.Lot}  {job.RobberName}'s game went quiet", Shade.Warn);
                if (job.InRealVan && !job.Ended)
                    lock (job.Gate) RodeOff(job);
                // A crewmate gets a minute to come back. After that it's a bail, and what they had drops for the crew. (Crews)
                bool crewed = job.Shares.Count > 1;
                if (crewed && DateTime.UtcNow - job.Heard > CrewGoneQuiet && !job.Ended)
                    lock (job.Gate)
                    {
                        job.Referee.Use();
                        if (!job.Referee.Job.IsOnlyShopping)
                        {
                            job.Referee.Job.Bail();
                            Metrics?.Note("bail");
                        }
                    }
                if (DateTime.UtcNow - job.Heard > (crewed ? CrewGoneQuiet : GoneQuiet) || !job.Customer && DateTime.UtcNow - job.Began > Longest) Abandon(job, !NeverStarted(job));
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                job.Ended = true; // so it isn't tried again every tick
                Terminal.Say("ERROR", $"lot {job.Lot}  ending a break-in went wrong: {e.GetType().Name}: {e.Message}", Shade.Fail);
                Reports.Own("Ending a break-in went wrong", e);
            }
            // Kept a little after it's over, in case the last answer got lost.
            if (job.Ended && DateTime.UtcNow - job.Heard > GoneQuiet) _jobs.TryRemove(job.Id, out _);
        }
    }

    /// <summary>
    /// The burglar's game never said a word, so it most likely never heard that the break-in had begun: the answer got
    /// lost on the way. That isn't walking out on it, and it isn't charged like it.
    /// </summary>
    static bool NeverStarted(Job job) => !job.IsOurs && job.Number == 0 && !job.Referee.Job.Proving;
}

/// <summary>One of the owner's tapes: somebody on their own, or a crew.</summary>
sealed class Footage
{
    /// <summary>Its number, once the first one out has made it.</summary>
    public long Tape;

    /// <summary>How far into the break-in it starts, in seconds. 0 for whoever was in there first.</summary>
    public float From;

    /// <summary>Which body on it is the one it's about, for somebody who came in to shop. 0 is whoever was first.</summary>
    public int Star;
}

/// <summary>One break-in, however many were in on it. (Issue 34, step 3.5)</summary>
sealed class Incident
{
    public readonly string Id = Guid.NewGuid().ToString("N");

    public bool Aired;

    /// <summary>How long each officer who was going by has been held up, as far as the street's been told.</summary>
    public readonly Dictionary<int, float> Held = [];

    /// <summary>Each crew that's been in on it, by its number.</summary>
    public readonly System.Collections.Concurrent.ConcurrentDictionary<int, CrewJob> Crews = new();
}
