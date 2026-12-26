using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Your house on the server, and the street it's on. Changes are sent as you make them. Anything the
    /// server hasn't got yet is also kept on this computer, so losing the connection can't lose work.
    /// </summary>
    public sealed class OnlineHouse : IDisposable, IPaintServer
    {
        /// <summary>Somebody else's lot: their house as it looks from outside, or an empty lot if they haven't proved one.</summary>
        public sealed class Neighbor
        {
            public int Rich; // 0 to 3: how well off it looks from the street (0.8)
            public int Even; // the card on your grudge board of whoever lives here, if you saw their face robbing you, or 0 (0.8)
            public int Lot, Number, Look; // number is 0 if it goes by where the lot is. Look goes up whenever it starts looking different
            public string Name; // whose it is, which only operators are told
            public bool Insured; // they've only just moved in, so there's not much in it for a burglar
            public bool IsOurs; // nobody lives there but us, and it opens again as soon as the rest of ours
            public bool CanRob, Taped, IsMyShop, IsOpened; // opened is for a shop of yours that you built yourself
            public HouseLayout House;
        }

        public sealed class StreetPlan
        {
            public int MyLot, MyNumber, MyLook, MyUnit = -1; // the last is your storage unit
            public int[] Floors; // of storage units, in each square
            public bool MyTaped;
            public ClosedText[] Closed = Array.Empty<ClosedText>();
            public int YardLot = -1; // who has the sign, if anyone does
            public readonly List<Neighbor> Neighbors = new List<Neighbor>();
        }

        readonly Online _online;

        /// <summary>Whether you run this server.</summary>
        public bool IsOperator => _online.IsOperator;

        /// <summary>You run this server, and it's set to let you see into every house.</summary>
        public bool CanWatch => _online.CanWatch;

        /// <summary>You're looking, so houses come whole, and not as they show from the street.</summary>
        public bool SeesAll { get; set; }

        public (string home, string job, string van, string voice) Outfits => (_online.HomeOutfit, _online.JobOutfit, _online.Van, _online.Voice);
        public Task PickOutfits(string home, string job, string van, string voice) => _online.PickOutfits(home, job, van, voice);

        /// <summary>How long the police take here, next to the usual.</summary>
        public float Police => _online.Police;

        /// <summary>A day's pay on this server, before anything for your nice things.</summary>
        public int Paycheck { get; private set; } = Shop.Paycheck;
        string _unsentPath;
        readonly CancellationTokenSource _closing = new CancellationTokenSource();
        Change _unsent;
        long _robbed; // how often the server said it had been, when we last got the house
        long _version = -1; // the server's newest that we know of, or -1 if we don't
        string _writer = NewWriter(); // says which saves came from here, since we last got the house
        string _stale; // a file that's no use any more, and that Windows wouldn't let us get rid of
        int _round; // goes up when what's waiting is given up on, so whatever was sending it stops
        bool _hurry;
        Task _sending = Task.CompletedTask;

        public HouseLayout House { get; private set; }

        /// <summary>Your money and storage. Build mode spends from it at once, and the server's answer settles it.</summary>
        public Purse Purse { get; } = new Purse();
        public int ShiftsLeft { get; private set; }

        /// <summary>The alarm panel's set to home.</summary>
        public bool Disarmed { get; private set; }

        /// <summary>What your nice things add to a day's pay, and how long it's been since a robbery.</summary>
        public int NicePay { get; private set; }

        /// <summary>What the graffiti on your place takes off that, every day. (0.8.10)</summary>
        public int PaintCosts { get; private set; }
        public int CleanDays { get; private set; }

        /// <summary>The price on your head.</summary>
        public int Bounty { get; private set; }

        /// <summary>What happened to your money since you last looked, or empty.</summary>
        public string News { get; private set; } = "";

        /// <summary>Why the latest changes aren't on the server, or null if all is well.</summary>
        public string Trouble { get; private set; }

        /// <summary>Said once, after Load, if changes that weren't sent had to be given up.</summary>
        public string Lost { get; set; }
        /// <summary>The house was robbed, or changed from another PC, while changes were being made here, so the changes had to go.</summary>
        public bool Overtaken { get; private set; }

        /// <summary>A house to send, and what it was made from. Kept means it's on disk too.</summary>
        sealed class Change
        {
            public string House, Writer;
            public long Robbed, Version;
            public bool Kept;
        }

        static string NewWriter() => Guid.NewGuid().ToString("N");

        bool HasFile => File.Exists(_unsentPath) && _stale != _unsentPath;

        public bool Saving => _unsent != null || !_sending.IsCompleted;

        /// <summary>How far ahead the server's clock is.</summary>
        public TimeSpan Ahead => _off + _shift;
        TimeSpan _off, _shift; // how far off this computer's clock is, and how far an operator's moved the town's

        void HearShift(long ms) => _shift = TimeSpan.FromMilliseconds(ms);

        public OnlineHouse(Online online)
        {
            _online = online;
            _unsentPath = PathOf(false, false);
        }

        string PathOf(bool shop, bool opened) => Path.Combine(Servers.Folder, $"unsent-{(opened ? "opened-" : shop ? "shop-" : "")}{_online.At.Prefix}{_online.Id}.txt");

        /// <summary>You're at your shop, so everything here that's about your house is about that.</summary>
        public bool AtShop { get; private set; }
        bool _atOpened;
        string ForShop => !AtShop ? "" : _atOpened ? "?shop=true&opened=true" : "?shop=true";

        /// <summary>Puts away the house and gets out the shop, or the other way around.</summary>
        async Task GoTo(bool shop, bool opened = false)
        {
            await Flush();
            if (Saving) throw new HttpRequestException("Nothing's getting through"); // or these changes would go to the wrong one
            (AtShop, _atOpened, _unsentPath, House, Trouble, Overtaken) = (shop, opened, PathOf(shop, opened), null, null, false);
            await Load();
        }

        /// <summary>Goes into your shop, and picks up whatever it's taken in. Returns how much that was.</summary>
        public async Task<int> GoInShop(bool opened)
        {
            int took = JsonUtility.FromJson<TookText>(await _online.Ask(HttpMethod.Post, opened ? "/shops/in?opened=true" : "/shops/in")).took;
            await GoTo(true, opened);
            await RefreshPurse();
            return took;
        }

        /// <summary>Back to your own house, with nothing about the shop left loaded.</summary>
        public Task LeaveShop() => AtShop ? GoTo(false) : Task.CompletedTask;

        /// <summary>Says you're walking around in your shop, or that you've left. Gives what's broken in there. (Issue 72)</summary>
        public async Task<Dictionary<string, EntityState>> MindShop(bool there, bool opened)
        {
            var answer = JsonUtility.FromJson<HomeText>(await _online.Ask(HttpMethod.Post, opened ? "/home?shop=true&opened=true" : "/home?shop=true", JsonUtility.ToJson(new AtHome { home = there })));
            return Leftovers.ReadLines(answer.damage ?? "");
        }

        /// <summary>The lot your shop's on, or -1, and what's in there. If you haven't got one, the lots of the ones the bank's selling.</summary>
        public int MyShop { get; private set; } = -1;
        public int Takings { get; private set; }
        public int[] ShopsForSale { get; private set; } = Array.Empty<int>();

        /// <summary>The lot of the one you opened yourself, or -1, what kind it is, whether it's been proved yet, and what's in there.</summary>
        public int Opened { get; private set; } = -1;
        public Business OpenedKind { get; private set; }
        public bool OpenedIsOpen { get; private set; }
        public int OpenedTakings { get; private set; }

        void Read(ShopsText shops)
        {
            (MyShop, Takings, ShopsForSale) = (shops.mine, shops.takings, shops.sale ?? Array.Empty<int>());
            (Opened, OpenedKind, OpenedIsOpen, OpenedTakings) = (shops.opened, Business.Find(shops.kind, true), shops.built, shops.openedTakings);
            if (OpenedKind == null) Opened = -1;
        }

        public async Task OpenShop(string kind)
        {
            await Flush();
            Read(JsonUtility.FromJson<ShopsText>(await _online.Ask(HttpMethod.Post, "/shops/open", JsonUtility.ToJson(new PlanText { kind = kind }))));
            await RefreshPurse();
        }

        public async Task FindShops() => Read(JsonUtility.FromJson<ShopsText>(await _online.Ask(HttpMethod.Get, "/shops")));

        public async Task BuyShop(int lot)
        {
            await Flush();
            Read(JsonUtility.FromJson<ShopsText>(await _online.Ask(HttpMethod.Post, "/shops/buy", JsonUtility.ToJson(new DealText { lot = lot }))));
            await RefreshPurse();
        }

        public void Dispose()
        {
            _closing.Cancel();
            _online.Dispose();
        }

        /// <summary>There's one that's been proved, for burglars to rob. It isn't always this one.</summary>
        public bool HasLive { get; private set; }

        /// <summary>Somebody's taken something, some time.</summary>
        public bool BeenRobbed => _robbed > 0;

        /// <summary>Gets your house. The first time, it's an empty lot.</summary>
        public async Task Load()
        {
            if (HasFile)
            {
                try
                {
                    // The first line is how often it had been robbed, the version it was made from, and who by. Older games only wrote the first of those, or none.
                    var lines = File.ReadAllText(_unsentPath).Split(new[] { '\n' }, 2);
                    var from = lines[0].Split(' ');
                    bool counted = long.TryParse(from[0], out _robbed) && lines.Length > 1;
                    (_version, _writer) = counted && from.Length == 3 && long.TryParse(from[1], out long version) ? (version, from[2]) : (-1, NewWriter());
                    var kept = HouseFile.Read(counted ? lines[1] : string.Join("\n", lines));
                    // The server would only turn it down again, and by now there's no undoing whatever did it.
                    if (HouseRules.Refusal(kept, kept.Business) != null) HouseRules.Tidy(kept);
                    Save(kept);
                    return;
                }
                catch (Exception e) when (!(e is OperationCanceledException))
                {
                    // Anything at all, or it's the same every time the game starts, and the house never opens.
                    Debug.LogWarning("Couldn't read the changes that weren't sent: " + e.Message);
                    Lost = "Some changes to your house hadn't been sent, and couldn't be read back. This is how the server last had it.";
                    Discard(".broken");
                }
            }
            Take(await Fetch());
        }

        async Task<HouseText> Fetch() => JsonUtility.FromJson<HouseText>(await _online.Ask(HttpMethod.Get, "/house" + ForShop));

        void Take(HouseText found)
        {
            (_robbed, Disarmed, _version, _writer, HasLive) = (found.robbed, found.disarmed, found.version, NewWriter(), found.live);
            if (string.IsNullOrEmpty(found.house)) Save(new HouseLayout());
            else House = HouseFile.Read(found.house);
        }

        public void Save(HouseLayout house)
        {
            House = house;
            _unsent = new Change { House = HouseFile.Write(house), Robbed = _robbed, Version = _version, Writer = _writer };
            try
            {
                AtomicFile.Write(_unsentPath, $"{_robbed} {_version} {_writer}\n{_unsent.House}");
                (_unsent.Kept, _stale) = (true, null);
            }
            catch (Exception e) when (IsDiskTrouble(e))
            {
                // It still gets sent, and what's in the file is older than this.
                Debug.LogWarning("Couldn't keep the changes to the house: " + e.Message);
                _stale = _unsentPath;
            }
            if (_sending.IsCompleted) _sending = Send(_round);
        }

        static bool IsDiskTrouble(Exception e) => e is IOException || e is UnauthorizedAccessException;

        /// <summary>The file's done with. It can be kept under another name, for whoever comes asking.</summary>
        void Discard(string keepAs = null)
        {
            try
            {
                if (!File.Exists(_unsentPath)) return;
                if (keepAs != null && _stale != _unsentPath) File.Copy(_unsentPath, _unsentPath + keepAs, true);
                File.Delete(_unsentPath);
            }
            catch (Exception e) when (IsDiskTrouble(e))
            {
                Debug.LogWarning("Couldn't clear away the changes to the house: " + e.Message);
                _stale = _unsentPath;
            }
        }

        async Task Send(int round)
        {
            int failures = 0;
            while (_unsent != null && round == _round && !_closing.IsCancellationRequested)
            {
                try
                {
                    // Waits a moment, so a burst of changes goes as one.
                    for (int i = 0; i < 10 && !_hurry; i++) await Task.Delay(100, _closing.Token);
                    if (round != _round) return;
                    var change = _unsent;
                    _unsent = null;
                    try
                    {
                        string answer = await _online.Ask(HttpMethod.Put, "/house" + ForShop, JsonUtility.ToJson(new HouseText { house = change.House, robbed = change.Robbed, version = change.Version, writer = change.Writer }));
                        if (round != _round) return;
                        Trouble = null;
                        failures = 0;
                        // Only the server can say a house has been proved.
                        var saved = JsonUtility.FromJson<SavedText>(answer);
                        (_version, HasLive) = (saved.version, saved.live);
                        if (_unsent == null) House.Proved = saved.proved;
                        if (_unsent == null) Read(saved.money);
                        if (_unsent == null) Discard();
                    }
                    catch (Online.OutOfDate)
                    {
                        if (round != _round) return;
                        _unsent = null;
                        Discard(".overtaken");
                        Overtaken = true;
                    }
                    catch (Online.Refused e)
                    {
                        if (round != _round) return;
                        Trouble = "Your last changes aren't saved. " + e.Message; // the same house would only be refused again, so wait for a change
                    }
                    catch (Exception e) when (Online.Unreachable(e))
                    {
                        if (round != _round) return;
                        _unsent ??= change;
                        Trouble = !_unsent.Kept ? "Your changes aren't saved anywhere yet: the server can't be reached, and Windows won't let the game write to the disk. Leave the game open."
                            : e is ServerError ? "The server's having trouble. Your changes are safe here, and will be sent when it's better."
                            : "Can't reach the server. Your changes are safe here, and will be sent when it's back.";
                        _hurry = false;
                        await Task.Delay(ServerError.Wait(e, ++failures), _closing.Token);
                    }
                }
                catch (OperationCanceledException)
                {
                    return; // the game is closing, and the changes are on disk
                }
            }
        }

        const double LongestFlush = 5; // seconds

        /// <summary>
        /// Sends whatever's waiting, and gives up if the server can't be reached. If it's only slow, this throws StillSaving, so that whatever
        /// wanted the house saved first doesn't get to the server ahead of it. The save carries on, and trying again finds it done.
        /// </summary>
        async Task Flush()
        {
            if (!Saving || Trouble != null || Overtaken) return;
            _hurry = true;
            using var note = SavingNote.Waiting();
            var waited = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                while (Saving && Trouble == null && !Overtaken)
                {
                    if (waited.Elapsed.TotalSeconds > LongestFlush) throw new SavingNote.StillSaving();
                    await Task.Delay(30, _closing.Token);
                }
            }
            finally
            {
                _hurry = false;
            }
        }

        void Read(MoneyText money)
        {
            if (money == null) return;
            (Purse.Vault, Purse.Bank, Purse.Change, Purse.Debt) = (money.vault, money.bank, money.change, money.debt);
            (Purse.HasDrone, Purse.HasDisguise, Purse.HasPearl, Purse.HasRack) = (money.drone, money.disguise, money.pearl, money.rack);
            Purse.ReadStorage(money.storage);
            Purse.ReadVan(money.van);
            CrewHaul = money.crewVan;
            VaultAtRisk = money.vault - money.covered;
            Purse.ReadBought(money.bought);
            Toolbelt.Read(money.bench, Purse.Bench);
            Toolbelt.Read(money.belt, Purse.Belt);
            (ShiftsLeft, NicePay, CleanDays, Bounty, PaintCosts) = (money.shifts, money.nice, money.cleanDays, money.bounty, money.paint);
            News = money.news ?? "";
            if (money.pay > 0) Paycheck = money.pay;
        }

        /// <summary>What's in the vault that a new player's insurance wouldn't put back.</summary>
        public int VaultAtRisk { get; private set; }

        /// <summary>Gets your money as it is now, with any news about it. Changes to the house that haven't been paid for yet go first.</summary>
        public async Task RefreshPurse()
        {
            if (House != null) await Flush();
            Read(JsonUtility.FromJson<MoneyText>(await _online.Ask(HttpMethod.Get, "/money")));
        }

        /// <summary>A new player got this far. The server only counts how many did, not who, and nobody waits for it or hears if it didn't work.</summary>
        public async void Reached(string step)
        {
            try
            {
                await _online.Ask(HttpMethod.Post, "/step", JsonUtility.ToJson(new StepText { step = step }));
            }
            catch (Exception)
            {
                // An older server doesn't count these, and one that's gone will say so some other way.
            }
        }

        /// <summary>What is deposit, withdraw, repay, unload or sell. Only selling needs an id.</summary>
        public async Task MoveMoney(string what, string id, int amount, int lot = -1)
        {
            await Flush();
            Read(JsonUtility.FromJson<MoneyText>(await _online.Ask(HttpMethod.Post, "/money", JsonUtility.ToJson(new MoveText { what = what, id = id, amount = amount, lot = lot }))));
        }

        /// <summary>Clocks in, and returns the number the shift's questions come from.</summary>
        public async Task<int> StartShift(DayJobKind kind) =>
            JsonUtility.FromJson<ShiftText>(await _online.Ask(HttpMethod.Post, "/work/start", JsonUtility.ToJson(new StartText { kind = (int)kind }))).seed;

        public async Task FinishShift(string[] answers) =>
            Read(JsonUtility.FromJson<MoneyText>(await _online.Ask(HttpMethod.Post, "/work/finish", JsonUtility.ToJson(new FinishText { answers = answers }))));

        const int MostLots = 4000;

        /// <summary>Who lives where, as of now. Loads your own house first if it hasn't been.</summary>
        public async Task<StreetPlan> FindStreet()
        {
            if (AtShop) await GoTo(false);
            await Refresh();
            var found = JsonUtility.FromJson<StreetText>(await _online.Ask(HttpMethod.Get, SeesAll ? "/street?full=true" : "/street"));
            if (found.policePercent > 0) _online.Police = found.policePercent / 100f;
            HearShift(found.shift);
            _off = DateTimeOffset.FromUnixTimeMilliseconds(found.time) - DateTimeOffset.UtcNow - _shift;
            return ReadPlan(found);
        }

        /// <summary>
        /// Your house and the street as the server has them, for the start screen. Changes nothing, here or there. Unreachable for somebody
        /// who hasn't got a lot yet: asking about the street would move them in, so the house is asked about first.
        /// </summary>
        public static async Task<(HouseLayout mine, StreetPlan plan, TimeSpan ahead)> Peek(Online online)
        {
            var house = JsonUtility.FromJson<HouseText>(await online.Ask(HttpMethod.Get, "/house"));
            var found = JsonUtility.FromJson<StreetText>(await online.Ask(HttpMethod.Get, "/street"));
            return (string.IsNullOrEmpty(house.house) ? new HouseLayout() : HouseFile.Read(house.house), ReadPlan(found),
                DateTimeOffset.FromUnixTimeMilliseconds(found.time) - DateTimeOffset.UtcNow);
        }

        /// <summary>Who's going by your house, for the menu. It doesn't put you on the street. (0.8.11)</summary>
        public static async Task<Passersby.Spot[]> Passing(Online online) =>
            JsonUtility.FromJson<OthersText>(await online.Ask(HttpMethod.Get, "/street/passing"))?.others ?? Array.Empty<Passersby.Spot>();

        static StreetPlan ReadPlan(StreetText found)
        {
            var plan = new StreetPlan { Closed = found.closed ?? Array.Empty<ClosedText>(), MyUnit = found.unit - 1, Floors = found.floors };
            foreach (var lot in found.lots)
            {
                // A street that long would take all day to build. Somebody else's server could say so anyway.
                if (lot.lot < 0 || lot.lot >= MostLots) continue;
                if (lot.yard) plan.YardLot = lot.lot;
                if (lot.mine) (plan.MyLot, plan.MyNumber, plan.MyLook, plan.MyTaped) = (lot.lot, lot.number, lot.look, lot.taped);
                else
                {
                    bool built = !string.IsNullOrEmpty(lot.house);
                    plan.Neighbors.Add(new Neighbor { Lot = lot.lot, Number = lot.number, Look = lot.look, Name = lot.name, CanRob = built && !lot.taped && !lot.shop, IsMyShop = lot.shop, IsOpened = lot.opened, Taped = lot.taped, Insured = lot.insured, IsOurs = lot.ours, Rich = lot.rich, Even = lot.even, House = built ? Claim(HouseFile.Read(lot.house), lot.yours) : new HouseLayout() });
                }
            }
            return plan;
        }

        /// <summary>Points out the things in a house that were stolen from you.</summary>
        static HouseLayout Claim(HouseLayout house, int[] yours)
        {
            foreach (int i in yours ?? Array.Empty<int>())
                if (i >= 0 && i < house.Loot.Count) house.Loot[i].Yours = true;
            return house;
        }

        /// <summary>Sends any changes, then gets the house as it is now.</summary>
        public async Task Refresh(bool robbed = false)
        {
            if (House != null || HasFile)
            {
                if (House == null) await Load();
                await Flush();
            }
            // Changes the server won't take are kept, so there's a chance to fix them. Unless somebody's been in since,
            // and then the house they were made to isn't there any more.
            // It's fetched first: if that fails, nothing's been given up yet.
            var house = robbed && Trouble != null && !Overtaken ? await Fetch() : null;
            if (Trouble == null || Overtaken)
            {
                var (times, version, overtaken) = (_robbed, _version, Overtaken);
                await Load();
                if (overtaken && times == _robbed && version != _version) Lost = "Your house was changed from another PC, so what this one hadn't sent yet was left out.";
            }
            else if (house != null)
            {
                _round++;
                (_unsent, _sending, Trouble) = (null, Task.CompletedTask, null);
                Discard(".refused");
                Take(house);
            }
            Overtaken = false;
            await Flush();
        }

        /// <summary>Says whether you're in. Nobody can break in while you are, and you can't go in while somebody is.</summary>
        public async Task<(bool burglar, bool robbed)> SayHome(bool home)
        {
            var answer = JsonUtility.FromJson<HomeText>(await _online.Ask(HttpMethod.Post, "/home" + ForShop, JsonUtility.ToJson(new AtHome { home = home })));
            Outside = answer.outside;
            Caller = string.IsNullOrEmpty(answer.company) ? null : answer.company;
            BrokeIn = answer.inside; // somebody broke in while you were home (Issue 34, step 4)
            if ((answer.damage ?? "") != _damageText) (_damageText, Damage) = (answer.damage ?? "", Leftovers.ReadLines(answer.damage));
            Piles = answer.piles ?? "";
            if (home && !AtShop)
            {
                CutLine = System.Linq.Enumerable.FirstOrDefault(Damage.Keys, k => Leftovers.KindOf(k) == EntityKind.PhoneLine);
                CutWire = System.Linq.Enumerable.FirstOrDefault(Damage.Keys, k => Leftovers.KindOf(k) == EntityKind.AlarmWire);
            }
            return (answer.burglar, answer.robbed != _robbed);
        }

        /// <summary>Says where you are on the street, and gets everyone near you.</summary>
        public async Task<OthersText> SayHere(Passersby.Spot spot)
        {
            var heard = JsonUtility.FromJson<OthersText>(await _online.Ask(HttpMethod.Post, "/street/here", JsonUtility.ToJson(spot))) ?? new OthersText();
            heard.others ??= Array.Empty<Passersby.Spot>();
            heard.fronts ??= Array.Empty<FrontText>();
            heard.crew ??= Array.Empty<MateText>();
            HearShift(heard.shift);
            return heard;
        }

        /// <summary>What's in somebody's storage unit, for anybody by it while the door's up.</summary>
        public async Task<ShelvesText> ShelvesOf(int key) => JsonUtility.FromJson<ShelvesText>(await _online.Ask(HttpMethod.Get, "/storage/" + key));
        [Serializable] public sealed class ShelvesText { public string best; public int number; }

        /// <summary>Pays the whole fine, and they let you out of the cell. (docs/plan-station.md)</summary>
        public Task PayStation() => _online.Ask(HttpMethod.Post, "/station/pay");

        /// <summary>The side door, with a set of picks from your belt, or the window.</summary>
        public Task OpenStation(string what) => _online.Ask(HttpMethod.Post, "/station/open", JsonUtility.ToJson(new WayText { what = what }));

        /// <summary>Opens a cell from the hall, for whoever from your crew's in it.</summary>
        public Task FreeCell(int cell) => _online.Ask(HttpMethod.Post, "/station/free", JsonUtility.ToJson(new CellAsked { cell = cell }));

        /// <summary>Into a cart of laundry at the jail, or out again with -1.</summary>
        public Task HideInLaundry(int cart) => _online.Ask(HttpMethod.Post, "/station/hide", JsonUtility.ToJson(new CartAsked { cart = cart }));

        [Serializable] sealed class CellAsked { public int cell; }
        [Serializable] sealed class CartAsked { public int cart; }

        // Crewmates' houses

        /// <summary>In a crewmate's front door. Gives their house as it is, and what's broken in it.</summary>
        public async Task<(HouseLayout house, Dictionary<string, EntityState> damage)> GoVisiting(int lot)
        {
            var theirs = JsonUtility.FromJson<VisitedText>(await _online.Ask(HttpMethod.Post, "/visit", JsonUtility.ToJson(new VisitAsked { lot = lot })));
            return (HouseFile.Read(theirs.house), Leftovers.ReadLines(theirs.damage));
        }

        public Task StopVisiting() => _online.Ask(HttpMethod.Delete, "/visit");

        /// <summary>You opened a door, or turned something on or off, and there's somebody else in there to see it. Returns the number the change goes by.</summary>
        public async Task<int> ShareThing(string key, int state) =>
            JsonUtility.FromJson<ThingText>(await _online.Ask(HttpMethod.Post, "/visit/thing", JsonUtility.ToJson(new ThingText { key = key, state = state }))).n;

        /// <summary>What you got back out of the evidence room, and whether there's more that didn't fit.</summary>
        public async Task<(string took, bool more)> TakeEvidence()
        {
            var answer = JsonUtility.FromJson<EvidenceText>(await _online.Ask(HttpMethod.Post, "/station/take"));
            return (answer.took, answer.more);
        }

        [Serializable] sealed class WayText { public string what; }
        [Serializable] sealed class EvidenceText { public string took; public bool more; }

        // Phone calls (0.8.11)

        public async Task<ListingText[]> ReadPhoneBook() => JsonUtility.FromJson<BookText>(await _online.Ask(HttpMethod.Get, "/phone/book"))?.listings ?? Array.Empty<ListingText>();

        /// <summary>The call's number, or 0 if nothing came of it, and "ringing", "busy", "dead", or "talking". Talking with no number's for the game to do.</summary>
        public async Task<(int id, string state)> Dial(int to)
        {
            var call = JsonUtility.FromJson<CallText>(await _online.Ask(HttpMethod.Post, "/phone/call", JsonUtility.ToJson(new DialText { to = to })));
            return (call.id, call.state);
        }

        public async Task<int> AnswerPhone(int place) => JsonUtility.FromJson<CallText>(await _online.Ask(HttpMethod.Post, "/phone/answer", JsonUtility.ToJson(new DialText { to = place }))).id;
        public Task SayOnPhone(string what) => _online.Ask(HttpMethod.Post, "/phone/say", JsonUtility.ToJson(new SpokenText { what = what }));
        public Task InviteByPhone() => _online.Ask(HttpMethod.Post, "/phone/invite");
        public Task HangUpPhone() => _online.Ask(HttpMethod.Post, "/phone/hangup");

        [Serializable] sealed class BookText { public ListingText[] listings; }
        [Serializable] sealed class DialText { public int to; }
        /// <summary>A number in the book. To is the lot it's on, or one of the special ones in Phones.</summary>
        [Serializable] public sealed class ListingText { public int to; public string number, name; }
        /// <summary>What's ringing near you, and the call you're on, if its id isn't 0.</summary>
        [Serializable] public sealed class PhoneText { public int[] rings, clerks; public DogText[] dogs; public CallText call; }
        /// <summary>A dog that's barking at one of them.</summary>
        [Serializable] public sealed class DogText { public int place; public string coat; }
        [Serializable] public sealed class CallText { public int id, to; public string state, why; public bool person, calling; public SpokenText[] said; }
        [Serializable] public sealed class SpokenText { public int n; public string what, voice; public bool mine; }

        // Graffiti (0.8.10)

        /// <summary>Everything on every wall you could see from where you are.</summary>
        public async Task<(int version, List<Tag> tags)> ReadGraffiti()
        {
            var found = JsonUtility.FromJson<TagsText>(await _online.Ask(HttpMethod.Get, "/graffiti")) ?? new TagsText();
            return (found.version, new List<Tag>(Array.FindAll(Array.ConvertAll(found.tags ?? Array.Empty<TagText>(), t => t.Read()), t => t != null)));
        }

        /// <summary>The can's going. Returns the piece as the server has it, and how many seconds it takes.</summary>
        public async Task<(Tag tag, float takes)> StartGraffiti(Tag want)
        {
            var asked = new PaintAsked { lot = want.Lot, piece = want.Piece, x = want.At.X, y = want.At.Y, z = want.At.Z, yaw = want.Yaw };
            var started = JsonUtility.FromJson<PaintStarted>(await _online.Ask(HttpMethod.Post, "/graffiti/start", JsonUtility.ToJson(asked)));
            return (started.tag.Read() ?? want, started.takes);
        }

        /// <summary>Picks up the ball on a court. Both of these give back the number for what's just happened to it.</summary>
        public async Task<int> TakeBall(int court) =>
            JsonUtility.FromJson<BallNumber>(await _online.Ask(HttpMethod.Post, "/street/ball/take", JsonUtility.ToJson(new BallText { court = court }))).n;

        public async Task<int> ThrowBall(int court, System.Numerics.Vector3 from, System.Numerics.Vector3 way) =>
            JsonUtility.FromJson<BallNumber>(await _online.Ask(HttpMethod.Post, "/street/ball/throw",
                JsonUtility.ToJson(new BallText { court = court, x = from.X, y = from.Y, z = from.Z, wayX = way.X, wayY = way.Y, wayZ = way.Z }))).n;

        /// <summary>Does something to a trash can. Person is one of the neighbors and key's another player, for dumping it on.</summary>
        public async Task<int> UseCan(int can, string what, System.Numerics.Vector2 at, float way, int person = 0, int key = 0) =>
            JsonUtility.FromJson<BallNumber>(await _online.Ask(HttpMethod.Post, "/street/can",
                JsonUtility.ToJson(new CanUse { can = can, what = what, x = at.X, z = at.Y, way = way, person = person, key = key }))).n;

        public Task StopGraffiti() => _online.Ask(HttpMethod.Post, "/graffiti/stop");

        public async Task<(Tag tag, long[] covered)> FinishGraffiti()
        {
            var done = JsonUtility.FromJson<PaintDone>(await _online.Ask(HttpMethod.Post, "/graffiti/done"));
            return (done.tag.Read(), done.covered ?? Array.Empty<long>());
        }

        public Task CleanGraffiti(long id) => _online.Ask(HttpMethod.Post, "/graffiti/clean", JsonUtility.ToJson(new CleanAsked { id = id }));

        // Crews

        public async Task<CrewsText> ReadCrew() => JsonUtility.FromJson<CrewsText>(await _online.Ask(HttpMethod.Get, "/crew")) ?? new CrewsText();

        Task TellCrew(string what, object given) => _online.Ask(HttpMethod.Post, "/crew/" + what, given == null ? null : JsonUtility.ToJson(given));

        /// <summary>Asks somebody on the street, by the number they're known by out there.</summary>
        public Task InviteToCrew(int key) => TellCrew("invite", new KeyText { key = key });
        public Task AnswerInvite(bool yes) => TellCrew("answer", new YesText { yes = yes });
        /// <summary>The crew board at storage: who's looking.</summary>
        public async Task<BoardText> ReadCrewBoard()
        {
            var board = JsonUtility.FromJson<BoardText>(await _online.Ask(HttpMethod.Get, "/crew/board")) ?? new BoardText();
            board.cards ??= Array.Empty<CardText>();
            return board;
        }
        public Task PostOnBoard(bool up) => TellCrew("board", new UpText { up = up });
        public Task AskFromBoard(int card) => TellCrew("ask", new CardAsked { card = card });
        public Task JoinCrew(string code) => TellCrew("join", new CodeText { code = code });
        /// <summary>Gets in the crew van, up front (1) or in the back (2), or out of it (0). Returns the seat they got.</summary>
        public async Task<int> Ride(int seat) =>
            JsonUtility.FromJson<RideText>(await _online.Ask(HttpMethod.Post, "/crew/ride", JsonUtility.ToJson(new RideText { seat = seat }))).seat;
        [Serializable] sealed class RideText { public int seat; }

        /// <summary>How many of the crew's things are in your van, to be fenced and split when it's unloaded.</summary>
        public int CrewHaul { get; private set; }

        /// <summary>Something off the wheel, for whoever's near.</summary>
        public Task Say(string what) => _online.Ask(HttpMethod.Post, "/street/say", JsonUtility.ToJson(new SayAsked { what = what }));

        public Task PointOut(int lot) => TellCrew("ping", new PingAsked { lot = lot });
        public Task LeaveCrew() => TellCrew("leave", null);
        public Task EndCrewJob() => TellCrew("end", null);
        public Task KickFromCrew(int slot, string name) => TellCrew("kick", new KickText { slot = slot, name = name });
        public Task NameCrew(string name) => TellCrew("name", new CrewNameText { name = name });
        public Task ColorCrew(int color) => TellCrew("color", new ColorText { color = color });

        /// <summary>What is blinds, with the name of the window, or sprinklers. Returns how many seconds until the sprinklers can go again.</summary>
        public async Task<float> ChangeFront(string what, bool on, string id = null, int value = 0)
        {
            if (what != "panel" && what != "sprinklers") await Flush(); // or the changes before it would pull them back again
            return JsonUtility.FromJson<FrontAnswer>(await _online.Ask(HttpMethod.Post, "/front", JsonUtility.ToJson(new FrontChange { what = what, on = on, id = id, value = value }))).rest;
        }

        /// <summary>A lamp, a TV or a tap, and how you left it.</summary>
        public Task LeaveOn(string appliance, int state) => ChangeFront("appliance", false, appliance, state);

        /// <summary>Whether the front door's standing open.</summary>
        public Task LeaveDoor(bool open) => ChangeFront("door", open);

        /// <summary>The last few break-ins in the neighborhood, all on one line.</summary>
        /// <summary>The headlines, and which shop robbery's tape is on.</summary>
        public async Task<(string headlines, long tape, int[] pieces)> ReadNeighborhoodNews()
        {
            var news = JsonUtility.FromJson<NewsText>(await _online.Ask(HttpMethod.Get, "/news"));
            return ((news.news ?? "").Replace("\n", "   ---   "), news.tape, Pictured(news));
        }

        /// <summary>The same news, a line for each story.</summary>
        public async Task<(string[] lines, int[] pieces)> ReadPaper()
        {
            var news = JsonUtility.FromJson<NewsText>(await _online.Ask(HttpMethod.Get, "/news"));
            return ((news.news ?? "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries), Pictured(news));
        }

        /// <summary>The latest graffiti, by where each piece is in the list. The server counts from one.</summary>
        static int[] Pictured(NewsText news) => Array.FindAll(Array.ConvertAll(news.pieces ?? Array.Empty<int>(), p => p - 1), p => p >= 0 && p < Graffiti.Pieces.Length);

        /// <summary>The tape on the news. It's only ever a shop's, and never says who it was.</summary>
        public async Task<Recorded> WatchNews(long id)
        {
            var found = JsonUtility.FromJson<NewsTapeText>(await _online.Ask(HttpMethod.Get, "/news/" + id));
            var recorded = new Recorded { House = HouseFile.Read(found.house), Hour = found.hour, Outfit = found.outfit, At = DateTimeOffset.FromUnixTimeSeconds(found.at).UtcDateTime, Tapes = Tape.Read(found.tapes) };
            recorded.House.FillSafes(Catalog.EmptySlot, found.house.Contains(HouseLayout.Hiding));
            string shop = found.shop.ToUpperInvariant();
            recorded.Headline = found.outcome == nameof(Outcome.Busted) ? $"CAUGHT ON TAPE AT {shop}. POLICE MAKE AN ARREST"
                : found.outcome == nameof(Outcome.Died) ? $"CAUGHT ON TAPE AT {shop}. IT DID NOT END WELL"
                : $"CAUGHT ON TAPE AT {shop}. POLICE ARE STILL LOOKING";
            return recorded;
        }

        /// <summary>A neighbor's house as it looks from outside now, or null if there's nothing to see. Look is which version it is.</summary>
        public async Task<(int look, HouseLayout house, bool taped, bool insured)> LookAgain(int lot)
        {
            var found = JsonUtility.FromJson<LotText>(await _online.Ask(HttpMethod.Get, $"/street/{lot}/look" + (SeesAll ? "?full=true" : "")));
            return (found.look, string.IsNullOrEmpty(found.house) ? null : Claim(HouseFile.Read(found.house), found.yours), found.taped, found.insured);
        }

        /// <summary>The doors and windows somebody's left broken or open on a lot, and the number that goes with them.</summary>
        public async Task<(int marks, Dictionary<string, EntityState> left)> ReadMarks(int lot)
        {
            var found = JsonUtility.FromJson<MarksText>(await _online.Ask(HttpMethod.Get, $"/street/{lot}/marks"));
            return (found.marks, Leftovers.ReadLines(found.left));
        }

        /// <summary>Turns the alarm panel to home or away. It stays like that when you go out.</summary>
        public async Task SetPanel(bool home)
        {
            await ChangeFront("panel", home);
            Disarmed = home;
        }

        string _damageText = "";

        /// <summary>The tools dead burglars dropped in here, as ToolPile writes them. Up to date as of the last time you said you were home.</summary>
        public string Piles { get; private set; } = "";

        /// <summary>Puts one lot of them on your bench. Throws Refused if you can't have them.</summary>
        public async Task TakeTools(int pile)
        {
            await _online.Ask(HttpMethod.Post, "/home/tools" + ForShop, JsonUtility.ToJson(new ToolsText { id = pile }));
            var left = ToolPile.Read(Piles);
            left.RemoveAll(p => p.Id == pile);
            Piles = ToolPile.Write(left);
            await RefreshPurse();
        }

        /// <summary>What a burglar broke here and nobody's fixed, by where it was. Up to date as of the last time you said you were home.</summary>
        public IReadOnlyDictionary<string, EntityState> Damage { get; private set; } = new Dictionary<string, EntityState>();

        /// <summary>Your phone line, if somebody's cut it, for /repair. As of the last time you were home, and it still counts once you're out in the yard. (0.8.11)</summary>
        public string CutLine { get; private set; }

        /// <summary>The same, for your alarm's wire.</summary>
        public string CutWire { get; private set; }

        /// <summary>Fixes one broken thing, and pays for the materials. Throws Refused if there isn't the cash, or it isn't broken.</summary>
        public async Task Repair(string key)
        {
            await _online.Ask(HttpMethod.Post, "/repair" + ForShop, JsonUtility.ToJson(new RepairText { key = key }));
            var left = new Dictionary<string, EntityState>(Damage);
            left.Remove(key);
            if (key == CutLine) CutLine = null;
            if (key == CutWire) CutWire = null;
            (Damage, _damageText) = (left, Leftovers.Write(left));
            await RefreshPurse();
        }

        /// <summary>Your own house got you. Returns the bill.</summary>
        public async Task<int> PayHospital()
        {
            int paid = JsonUtility.FromJson<HospitalText>(await _online.Ask(HttpMethod.Post, "/hospital")).paid;
            await RefreshPurse();
            return paid;
        }

        /// <summary>How many people were hanging around outside, last time you said you were home.</summary>
        public int Outside { get; private set; }

        /// <summary>What the cameras have seen since a moment ago, while somebody's in there.</summary>
        public sealed class Live
        {
            public float Time, Hour, Police; // Police is how long they'll be, or less than 0 if nobody's called them
            public bool Over;
            public string Outcome;
            public HouseLayout House; // only the first time
            public List<Tape> Tapes;
            public List<LogLine> Log;
        }

        public async Task<Live> WatchLive(float after)
        {
            var found = JsonUtility.FromJson<LiveText>(await _online.Ask(HttpMethod.Get, FormattableString.Invariant($"/watch?after={after:R}")));
            var live = new Live { Time = found.time, Hour = found.hour, Police = found.called ? found.police : -1, Over = found.over, Outcome = found.outcome, Tapes = Tape.Read(found.tapes), Log = ReadLog(found.log) };
            if (string.IsNullOrEmpty(found.house)) return live;
            live.House = HouseFile.Read(found.house);
            live.House.FillSafes(Catalog.EmptySlot); // numbered the way the server numbers things
            return live;
        }

        static List<LogLine> ReadLog(string text)
        {
            var log = new List<LogLine>();
            foreach (string line in text.Split('\n'))
            {
                var words = line.Split(new[] { ' ' }, 2);
                if (words.Length == 2) log.Add(new LogLine(float.Parse(words[0], System.Globalization.CultureInfo.InvariantCulture), words[1]));
            }
            return log;
        }

        /// <summary>Whoever you robbed last had only just moved in.</summary>
        public bool RobbedNewcomer { get; private set; }

        /// <summary>The server has them get in the van and drive it off the lot. An older one's done with the job as soon as they touch it.</summary>
        public bool DrivesAway { get; private set; }

        /// <summary>Where it's parked outside the house you've just started on, in the house's terms, or null in the usual spot.</summary>
        public JobVan VanAt { get; private set; }

        /// <summary>What it means to be in somewhere as a customer: why you couldn't rob it, whether it's yours, whether you've no van outside, and whether four others are at it. (docs/plan-seamless.md, step 1)</summary>
        public sealed class Coming
        {
            public string Barred;
            public bool Key, OnFoot, Full;
        }

        /// <summary>Starts robbing somebody, or goes in a shop that's open as a customer. What's in their safes isn't known until it's seen.</summary>
        public async Task<(string id, float hour, HouseLayout house, string tools, bool cased, bool disarmed, string resident, int perSide, string company, string scene, float time, bool placed, Coming customer)> Rob(int lot, bool undercover = false, bool walkIn = false, (Vector3 at, float yaw)? from = null, bool guest = false)
        {
            var job = JsonUtility.FromJson<JobText>(await _online.Ask(HttpMethod.Post, $"/street/{lot}/rob?undercover={(undercover ? "true" : "false")}&walkin={(walkIn ? "true" : "false")}" + (guest ? "&guest=true" : "") +
                (from is { } here ? FormattableString.Invariant($"&x={here.at.x:0.###}&y={here.at.y:0.###}&z={here.at.z:0.###}&yaw={here.yaw:0.#}") : "")));
            var house = Foresight.AsTold(job.house, job.vaultStacks); // from a server that doesn't say, a full vault as before
            if (job.startX != 0 || job.startZ != 0) house.Start = new System.Numerics.Vector3(job.startX, job.startY, job.startZ);
            Claim(house, job.yours);
            (RobbedNewcomer, DrivesAway) = (job.insured, job.drives);
            VanAt = job.drives && job.vanAt != null && job.vanAt.z != 0 ? new JobVan(new System.Numerics.Vector3(job.vanAt.x, 0, job.vanAt.z), job.vanAt.yaw, 0) : null; // it's never at 0, which is the lawn
            return (job.id, job.hour, house, job.tools, job.cased > 0, job.disarmed, job.resident, job.perSide, string.IsNullOrEmpty(job.company) ? null : job.company, job.scene, job.time, job.placed,
                job.customer ? new Coming { Barred = string.IsNullOrEmpty(job.barred) ? null : job.barred, Key = job.key, OnFoot = job.onfoot, Full = job.full } : null);
        }

        /// <summary>They let go of a shop's door before they were in. It's fine if the shop shut on them just then. Anywhere else, it's giving up on a job.</summary>
        public Task NeverWentIn(string id) => _online.Ask(HttpMethod.Delete, "/robbery/" + id);

        /// <summary>Who's just come to the door, as of the last time the server was told you're home. It's a company, or null.</summary>
        public string Caller { get; private set; }

        /// <summary>Somebody broke in while you were home, and you're in it with them. (Issue 34, step 4)</summary>
        public bool BrokeIn { get; private set; }

        /// <summary>Walks in on whoever's robbing you. If you were in there already, it needs to know where.</summary>
        public async Task<(HouseLayout house, float hour, bool disarmed, string state, string outfit, string company)> WalkIn((Vector3 at, float yaw)? from = null)
        {
            string where = from is { } here ? FormattableString.Invariant($"?x={here.at.x:0.###}&y={here.at.y:0.###}&z={here.at.z:0.###}&yaw={here.yaw:0.#}") : "";
            var found = JsonUtility.FromJson<WalkInText>(await _online.Ask(HttpMethod.Post, "/walkin" + where));
            var house = HouseFile.Read(found.house);
            house.VaultCash = 0;
            house.Settle();
            house.FillSafes(Catalog.EmptySlot); // numbered the way the server numbers things
            return (house, found.hour, found.disarmed, found.state, found.outfit, string.IsNullOrEmpty(found.company) ? null : found.company);
        }

        public Visit Follow(BreakIn job, string state, string since = null) => new Visit(_online, job, state, since);

        /// <summary>Starts proving your own house, as the server has it.</summary>
        public async Task<(string id, HouseLayout house)> Prove()
        {
            await Flush();
            var job = JsonUtility.FromJson<JobText>(await _online.Ask(HttpMethod.Post, "/prove" + ForShop));
            return (job.id, HouseFile.Read(job.house));
        }

        /// <summary>What you've got on film of each house you've cased, by lot.</summary>
        public async Task<Dictionary<int, string[]>> FindCased()
        {
            var found = new Dictionary<int, string[]>();
            foreach (var lot in JsonUtility.FromJson<CasedList>(await _online.Ask(HttpMethod.Get, "/cased")).lots) found[lot.lot] = lot.things;
            return found;
        }

        /// <summary>Tells the server where a photo was taken from, and gets everything you've got on that house.</summary>
        /// <summary>Only the plain clothes and the first van, until they've got premium.</summary>
        public bool Locked => _online.Locked;

        /// <summary>This server can unlock premium for people who bought the game on itch.io.</summary>
        public bool CanBuy => _online.CanBuy;

        /// <summary>A link for the browser that checks itch.io and unlocks premium. Works once, for ten minutes.</summary>
        public async System.Threading.Tasks.Task<string> PremiumLink() => JsonUtility.FromJson<Link>(await _online.Ask(System.Net.Http.HttpMethod.Post, "/premium/itch")).url;

        [Serializable] sealed class Link { public string url; }

        /// <summary>Asks the server again whether they've got premium.</summary>
        public System.Threading.Tasks.Task CheckPremium() => _online.Check();

        [Serializable] sealed class HungText { public int photo; }

        /// <summary>Puts a photo up in a frame in your house, while you're home. Says its number.</summary>
        public async Task<int> HangPhoto(string frame, string shot) =>
            JsonUtility.FromJson<HungText>(System.Text.Encoding.UTF8.GetString(await _online.AskBytes(HttpMethod.Post, "/frame?frame=" + Uri.EscapeDataString(frame), System.Text.Encoding.UTF8.GetBytes(shot)))).photo;

        /// <summary>What was in a photo that's hung up in somebody's frame, or null if it's gone. (Darkroom)</summary>
        public async Task<string> FramedPhoto(int photo) => await _online.AskBytes(HttpMethod.Get, "/frame/" + photo) is { } shot ? System.Text.Encoding.UTF8.GetString(shot) : null;

        /// <summary>Has the server write down and sign what's in front of the camera.</summary>
        public Task<string> TakeShot(ShotText from) => _online.Ask(HttpMethod.Post, "/shot", JsonUtility.ToJson(from));

        /// <summary>Where the camera is on the street, like Passersby.Spot.</summary>
        [Serializable] public sealed class ShotText { public float x, y, z, yaw, pitch; public bool flash; }

        public async Task<string[]> Photograph(int lot, System.Numerics.Vector3 from, float yaw, float pitch) =>
            JsonUtility.FromJson<CasedText>(await _online.Ask(HttpMethod.Post, $"/street/{lot}/photo", JsonUtility.ToJson(new PhotoText { x = from.X, y = from.Y, z = from.Z, yaw = yaw, pitch = pitch }))).things;

        /// <summary>Keeps one account's things on this computer apart from another's.</summary>
        public string Id => _online.At.Prefix + _online.Id;

        /// <summary>A break-in as an operator who's watching gets it: where everything in the house is, this moment.</summary>
        [Serializable]
        public sealed class LiveJob
        {
            public int lot;
            public string key, house, states, outfit;
            public bool proving;
            public float time, hour;
        }

        /// <summary>Every break-in on the server, right now. Have is the ones whose houses we've got already.</summary>
        public async Task<LiveJob[]> WatchAll(IEnumerable<string> have) =>
            JsonUtility.FromJson<LiveJobs>(await _online.Ask(HttpMethod.Get, "/operator/live?have=" + string.Join(",", have))).jobs ?? Array.Empty<LiveJob>();

        /// <summary>Somebody with an account, as whoever runs the server sees them.</summary>
        [Serializable]
        public sealed class Somebody
        {
            public long id, joined;
            public string name;
            public bool banned, gifted, on;
        }

        [Serializable]
        public sealed class Crowd
        {
            public Somebody[] people = Array.Empty<Somebody>();
            public int count, most;
        }

        [Serializable] sealed class BanText { public long id; public bool banned; }
        [Serializable] sealed class GiftText { public long id; public bool given; }

        /// <summary>Everybody with an account here. Only for whoever runs the server.</summary>
        public async Task<Crowd> People() => JsonUtility.FromJson<Crowd>(await _online.Ask(HttpMethod.Get, "/operator/people"));

        public Task Ban(long id, bool banned) => _online.Ask(HttpMethod.Post, "/operator/ban", JsonUtility.ToJson(new BanText { id = id, banned = banned }));

        /// <summary>Who a report's about, by one of these, and what for.</summary>
        [Serializable] public sealed class ComplaintText { public string why; public int key, lot = -1, card; public long tape; }

        /// <summary>Tells whoever runs the server about somebody.</summary>
        public Task Complain(ComplaintText about) => _online.Ask(HttpMethod.Post, "/complain", JsonUtility.ToJson(about));

        /// <summary>The last tape they watched, or 0.</summary>
        public long LastTape { get; private set; }

        /// <summary>Premium, for nothing.</summary>
        public Task Gift(long id, bool given) => _online.Ask(HttpMethod.Post, "/operator/gift", JsonUtility.ToJson(new GiftText { id = id, given = given }));

        /// <summary>What an operator wants tried, and how it left things.</summary>
        [Serializable] public sealed class TestOrder { public string what, kind; public float n; public bool on; }
        [Serializable] public sealed class TestText { public string said, belt; public long shift; public int extras; public bool job, home, dog; }

        public async Task<TestText> Test(TestOrder order)
        {
            var heard = JsonUtility.FromJson<TestText>(await _online.Ask(HttpMethod.Post, "/operator/test", JsonUtility.ToJson(order)));
            HearShift(heard.shift);
            return heard;
        }

        public OnlineJob Follow(string id, BreakIn job) => new OnlineJob(_online, id, job);

        /// <summary>One break-in at your house, as far as your cameras and your alarm can tell.</summary>
        public sealed class Recorded
        {
            public HouseLayout House;
            public float Hour;
            public DateTime At;
            public string Headline, Outfit, Who = "Nobody saw who it was.", Face = "", Tally = "";
            public List<Tape> Tapes;
            public readonly List<LogLine> Log = new List<LogLine>();
            public readonly List<LootDef> Stolen = new List<LootDef>();
        }

        static string Nth(int n) => n + (n % 100 is >= 11 and <= 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });

        /// <summary>Break-ins at your house, newest first.</summary>
        public async Task<List<Taped>> ListTapes()
        {
            var found = JsonUtility.FromJson<TapeList>(await _online.Ask(HttpMethod.Get, "/tapes"));
            Tally = Grudges.Tally(found.robbed, found.stopped);
            return new List<Taped>(found.tapes ?? Array.Empty<Taped>());
        }

        /// <summary>How many times you've been robbed, and how many of those got nothing, going by the tapes you've watched.</summary>
        public string Tally { get; private set; } = "";

        /// <summary>Writes on a tape, or throws it out.</summary>
        public Task LabelTape(long id, string label, bool binned) => _online.Ask(HttpMethod.Put, "/tapes/" + id, JsonUtility.ToJson(new LabelText { label = label, binned = binned }));

        /// <summary>A tape you've kept stays on the shelf, however many come after it.</summary>
        public Task KeepTape(long id, string label, bool kept) => _online.Ask(HttpMethod.Put, "/tapes/" + id, JsonUtility.ToJson(new KeepText { label = label, kept = kept }));

        /// <summary>Everyone you've seen robbing you.</summary>
        public async Task<Board> ReadBoard()
        {
            var board = JsonUtility.FromJson<Board>(await _online.Ask(HttpMethod.Get, "/grudges"));
            board.cards ??= Array.Empty<Card>();
            return board;
        }

        public Task NameGrudge(int number, string name) => _online.Ask(HttpMethod.Put, "/grudges/" + number, JsonUtility.ToJson(new NameText { name = name }));

        /// <summary>Only what the alarm wrote down, a line for each thing. The tape still counts as one you haven't seen.</summary>
        public async Task<List<string>> ReadLogOf(long id)
        {
            var found = JsonUtility.FromJson<TapeText>(await _online.Ask(HttpMethod.Get, $"/tapes/{id}/log"));
            var clock = new BreakIn(new HouseLayout()) { StartHour = found.hour };
            return ReadLog(found.log).ConvertAll(l => clock.ClockAt(l.Time) + "   " + l.Text);
        }

        public async Task<Recorded> Watch(long id)
        {
            var found = JsonUtility.FromJson<TapeText>(await _online.Ask(HttpMethod.Get, "/tapes/" + id));
            LastTape = id;
            var recorded = new Recorded { House = HouseFile.Read(found.house), Hour = found.hour, Outfit = found.outfit, At = DateTimeOffset.FromUnixTimeSeconds(found.at).UtcDateTime, Tapes = Tape.Read(found.tapes) };
            recorded.House.FillSafes(Catalog.EmptySlot, found.house.Contains(HouseLayout.Hiding)); // numbered the way the server numbers things
            recorded.Log.AddRange(ReadLog(found.log));
            foreach (string line in found.stolen.Split('\n'))
            {
                var words = line.Split(new[] { ' ' }, 2);
                if (words.Length == 2) recorded.Stolen.Add(new LootDef { Value = int.Parse(words[0]), Name = words[1] });
            }
            bool died = found.outcome == nameof(Outcome.Died) && !found.log.Contains(BreakIn.JustLeft);
            recorded.Headline = found.outcome == nameof(Outcome.Busted) ? "The police got one." : died ? recorded.House.Business != null ? "Your shop got one." : "Your house got one." : recorded.Stolen.Count > 0 ? "Someone's been here." : TrapLog.WhySoSoon(recorded.Log);
            recorded.Face = !found.face ? "" : found.marked ? "You saw their face. Their door's marked." : "You saw their face.";
            recorded.Tally = Grudges.Tally(found.robbed, found.stopped);
            if (found.times > 0) recorded.Who = found.times == 1 ? $"Somebody new. That's {found.who}." : $"That's {found.who}, for the {Nth(found.times)} time.";
            // More than one of them at once. (Issue 34, step 3.5)
            if (found.burglars > 1)
            {
                string also = found.also is { Length: > 0 } ? $" With {string.Join(", ", found.also)}." : "";
                recorded.Who = $"{found.burglars} of them.{also}" + (recorded.Who is { Length: > 0 } ? " " + recorded.Who : "");
            }
            return recorded;
        }

#pragma warning disable 0649 // filled in by JsonUtility
        /// <summary>A tape on the shelf.</summary>
        [Serializable] public sealed class Taped { public long id, at; public bool seen, kept; public string label; public float hour; }
        [Serializable] public sealed class Board { public Card[] cards; public int unknown, unwatched; }
        [Serializable] public sealed class Card { public int number; public string name; public Sighting[] visits; }
        [Serializable] public sealed class Sighting { public long at; public float hour; public string outcome, stolen, tools, entry; public bool met; }
        [Serializable] sealed class LabelText { public string label; public bool binned; }
        [Serializable] sealed class KeepText { public string label; public bool binned, kept; }
        [Serializable] sealed class NameText { public string name; }
        [Serializable] sealed class HouseText { public string house, writer; public long robbed, version; public bool disarmed, live; }
        [Serializable] sealed class TookText { public int took; }
        [Serializable] sealed class DealText { public int lot; }
        [Serializable] sealed class ShopsText { public int mine = -1, takings, opened = -1, openedTakings; public string kind = ""; public bool built; public int[] sale; }
        [Serializable] sealed class StepText { public string step; }
        [Serializable] sealed class PlanText { public string kind; }
        [Serializable] sealed class HospitalText { public int paid; }
        [Serializable] sealed class SavedText { public bool proved, live; public long version; public MoneyText money; }
        [Serializable] sealed class LiveJobs { public LiveJob[] jobs; }
        [Serializable] sealed class MoneyText { public int vault, covered, bank, change, debt, shifts, nice, paint, cleanDays, bounty, pay, crewVan; public bool drone, disguise, pearl, rack; public string storage, van, bench, belt, news, bought = "?"; }
        [Serializable] sealed class MoveText { public string what, id; public int amount, lot; }
        [Serializable] sealed class StartText { public int kind; }
        [Serializable] sealed class ShiftText { public int seed; }
        [Serializable] sealed class FinishText { public string[] answers; }
        [Serializable] sealed class AtHome { public bool home; }
        [Serializable] sealed class HomeText { public string company, damage, piles; public bool burglar, inside; public long robbed; public int outside; }
        [Serializable] sealed class ToolsText { public int id; }
        [Serializable] sealed class RepairText { public string key; }
        [Serializable] sealed class VanAtText { public float x, z, yaw; }
        [Serializable] sealed class JobText { public VanAtText vanAt; public string id, house, tools, resident, company, scene; public float hour, time; public int cased, perSide; public int[] yours; public bool disarmed, insured, placed, drives, customer, key, onfoot, full; public string barred; public float startX, startY, startZ; public int vaultStacks = HouseLayout.MostStacks; }
        [Serializable] sealed class WalkInText { public string house, state, outfit, company; public float hour; public bool disarmed; }
        [Serializable] sealed class CasedText { public int lot; public string[] things; }
        [Serializable] sealed class CasedList { public CasedText[] lots; }
        [Serializable] sealed class PhotoText { public float x, y, z, yaw, pitch; }
        [Serializable] sealed class TapeList { public Taped[] tapes; public int robbed, stopped; }
        [Serializable] sealed class TapeText { public string house, outcome, log, stolen, tapes, who, outfit; public string[] also; public long at; public float hour; public int times, burglars, robbed, stopped; public bool face, marked; }
        [Serializable] public sealed class OthersText { public long clock; public WalkText[] walks; public int unit; public int[] floors; public HidingText hiding; public Passersby.Spot[] others; public FrontText[] fronts; public PoliceText[] police; public ResidentText[] residents; public DogOutText[] dogs; public MateText[] crew; public VisitText visit; public int crewColor; public InviteText invite; public string yes, soon; public bool loner; public PingText[] pings; public int seat, leash, paid; public string myVan; public PutText put; public SaidText[] said; public int paint, fined, heat; public int[] parked, looking, called; public string[] trouble; public SprayText[] sprays; public ChaseText[] cops; public PhoneText phone; public CarText[] cars; public TrafficText traffic; public WantedText chase; public CellText cell; public StationText station; public BallText[] balls; public CanText[] cans; public int dumped; public ExtraText[] extras; public long shift; public InCarText ride; public BodyText[] bodies; }

        /// <summary>A basketball: who has it, or how it was last thrown, from the middle of its court. By is whoever that was, and age is how long ago. (Issue 80)</summary>
        [Serializable] public sealed class BallText { public int court, n, holder, by; public float age, x, y, z, wayX, wayY, wayZ; }
        [Serializable] sealed class BallNumber { public int n; }

        /// <summary>A trash can somebody's touched. X and Z are on the map, and did is the last thing done to it, by whoever has that key. (Issue 59)</summary>
        [Serializable] public sealed class CanText { public int can, n, holder, by, kicks; public string did; public float x, z, way, spillX, spillZ, spillWay; public bool down, full; }
        [Serializable] sealed class CanUse { public int can, person, key; public string what; public float x, z, way; }

        /// <summary>Somebody an operator's put out on the street.</summary>
        [Serializable] public sealed class ExtraText { public int id, kind; public string what, skin; public bool dog, walks; public float x, z, yaw; }
        /// <summary>A piece on a wall, as the server sends it. (0.8.10)</summary>
        [Serializable] public sealed class TagText
        {
            public long id;
            public int lot, piece;
            public float x, y, z, yaw, scale;
            public bool inside;

            /// <summary>Null for one this version of the game hasn't got.</summary>
            public Tag Read() => piece < 0 || piece >= Graffiti.Pieces.Length || scale <= 0 ? null
                : new Tag { Id = id, Lot = lot, Piece = piece, At = new System.Numerics.Vector3(x, y, z), Yaw = yaw, Scale = scale, Inside = inside };
        }
        [Serializable] sealed class TagsText { public int version; public TagText[] tags; }
        [Serializable] sealed class PaintAsked { public int lot, piece; public float x, y, z, yaw; }
        [Serializable] sealed class PaintStarted { public float takes; public TagText tag; }
        [Serializable] sealed class PaintDone { public TagText tag; public long[] covered; }
        [Serializable] sealed class CleanAsked { public long id; }
        /// <summary>Somebody near you with a can going, and how far along they are.</summary>
        [Serializable] public sealed class SprayText { public int key; public TagText tag; public float so, takes; }
        /// <summary>An officer who's running behind on their round, or off after somebody. After is who, by the same number as on the street. Calm is only following somebody, and watching is looking at that spot.</summary>
        [Serializable] public sealed class ChaseText { public int id, after; public float late, x, y, z, yaw, speed, leftX, leftZ, heading, lookX, lookZ; public bool chasing, caught, watching, calm; }
        /// <summary>A police car after somebody's van. After is the number that somebody goes by, or 0 once it's over. One with a lot of -1 is taking them to the jail, and has where it set off from and how many seconds ago.</summary>
        [Serializable] public sealed class CarText { public int id, lot, after; public float x, z, yaw, speed, copX, copY, copZ, copYaw, copSpeed; public bool siren, isOut, holds, isParked, isSecond, comes; public float fromX, fromZ, so, facing, side, leans, rate = 1; public int parkedAt, was; }
        /// <summary>The police car you're in the back of, or 0.</summary>
        [Serializable] public sealed class InCarText { public int id; public float comes, x, y, z; } // the rest is for one that's still on its way, and where you wait for it

        /// <summary>Whoever died on a job, where they are on the street, and how many seconds ago it was. Job is the lot, and one more.</summary>
        [Serializable] public sealed class BodyText { public int key, job; public float x, y, z, yaw, so; public string outfit; }
        /// <summary>A cop walking somebody to their cell, or out of it: who, where from, and how many seconds ago.</summary>
        [Serializable] public sealed class WalkText { public int id, key, cell, spot; public bool mine, isOut; public float fromX, fromZ, so; }
        /// <summary>The neighbors near you, driving and on foot, and everybody else who drives through. (Issue 22)</summary>
        [Serializable] public sealed class TrafficText { public double time; public DriverText[] cars; public WalkerText[] people; }
        /// <summary>Kind is a TripKind and one more. Late is how long it's been held up, and honks and bumps go up by one each time.</summary>
        [Serializable] public sealed class DriverText { public int kind, id, honks, bumps; public float late, x, z, yaw, speed; }
        /// <summary>Doing is one of Bystanders.Does.</summary>
        [Serializable] public sealed class WalkerText { public int id, doing, yells; public float late, x, z, yaw, speed; }
        /// <summary>Whether they're after you, and the last thing that came of it: "lost", "van" or "busted". N is different for every one.</summary>
        [Serializable] public sealed class WantedText { public bool on, seen; public int n; public string how; }
        /// <summary>Your cell at the jail: the seconds you've got left, what it costs to leave now, and what it costs once they're up. On is false if you're free.</summary>
        [Serializable] public sealed class CellText { public bool on, first, open; public int cell, spot, seconds, fine, less, n, tries; public float picked, dug, under, changed, tied; public bool vent, rope, known; public string by; } // open once you've picked the lock, and until they've lost you or got you
        /// <summary>The back of the jail, for somebody near it: what's open, the last noise and where the cop in the hall was, and whether there's a box of yours.</summary>
        [Serializable] public sealed class StationText { public bool on, window, box; public long noise; public float fromX, fromZ; public int hours, gates, cells, mates, holes, last, next; public long trip; public bool alarm, rope, all, lever; public float dark, fuse; }
        /// <summary>Which cart of laundry you're in, and whether it's in the back of the truck.</summary>
        [Serializable] public sealed class HidingText { public bool on, truck; public int cart; }
        /// <summary>Something off the wheel, and where whoever said it is. N is different for every one.</summary>
        [Serializable] public sealed class SaidText { public int key, n; public string what, voice; public bool mate; public float x, y, z; }
        [Serializable] sealed class SayAsked { public string what; }
        /// <summary>Where the server's put your van, and the number it goes by.</summary>
        [Serializable] public sealed class PutText { public int moves; public float x, z, yaw; public bool crews; }
        /// <summary>For anybody with crewmates in the same house: what's been opened or turned on. Why is for somebody who can't stay in there.</summary>
        [Serializable] public sealed class VisitText
        {
            public bool on, lead; // lead is for whoever's game runs the dog
            public bool robbed; // somebody's broken in, and you're in there with them
            public string why, dog; // dog is what it's doing there, for everybody else
            public ThingText[] things;
            public InsideText[] others;
        }
        /// <summary>Somebody else in there, by the number they came in as: how often they've petted the dog, and where they are in the house.</summary>
        [Serializable] public sealed class InsideText { public int id, pets; public float x, y, z; }
        /// <summary>A door by where it is, or a lamp, TV, or radio by its name. N goes up with every change to anything.</summary>
        [Serializable] public sealed class ThingText { public string key; public int state, n; }
        [Serializable] sealed class VisitAsked { public int lot; }
        [Serializable] sealed class VisitedText { public string house, damage; }
        /// <summary>A crewmate, wherever they are. How is null while they're away.</summary>
        [Serializable] public sealed class MateText { public int key, job, taken; public bool leads, locked; public string name, how, van; public float x, y, z, vanX, vanZ; public int home, lives; } // lives is the lot their house is on, and one more
        /// <summary>A house somebody in your crew has pointed out.</summary>
        [Serializable] public sealed class PingText { public string name; public int lot; public bool mine; }
        [Serializable] sealed class PingAsked { public int lot; }
        /// <summary>Somebody wants you in their crew. From is empty when nobody does. Crew is empty if you'd be the first in it. Joining is the other way around: they want into yours.</summary>
        [Serializable] public sealed class InviteText { public string from, crew; public int seconds; public bool joining; }
        [Serializable] public sealed class MemberText { public string name; public bool you, leader, on; }
        [Serializable] public sealed class CrewText { public string name; public int color, most; public bool leading, job; public MemberText[] members; }
        /// <summary>The crew you're in, or one with no members, and the code that gets a friend into it, or starts one.</summary>
        [Serializable] public sealed class CrewsText { public CrewText crew; public string code; public InviteText invite; public string yes, soon; }
        /// <summary>Somebody's card on the crew board. Crew is empty if they're alone.</summary>
        [Serializable] public sealed class CardText { public int card, jobs, busted, color, members, most; public string name, outfit, crew; public bool mine, asked; }
        [Serializable] public sealed class BoardText { public CardText[] cards; public bool posted, inCrew, leading; }
        [Serializable] sealed class UpText { public bool up; }
        [Serializable] sealed class CardAsked { public int card; }
        [Serializable] sealed class KeyText { public int key; }
        [Serializable] sealed class YesText { public bool yes; }
        [Serializable] sealed class CodeText { public string code; }
        [Serializable] sealed class KickText { public int slot; public string name; }
        [Serializable] sealed class ColorText { public int color; }
        [Serializable] sealed class CrewNameText { public string name; }
        [Serializable] public sealed class PoliceText { public int lot, round, taken; public float time, sirens; public bool beeping, quiet, otherWay; public CopText[] cops; public int[] who; public float[] spots; public BurglarText[] burglars; }
        [Serializable] public sealed class BurglarText { public float x, y, z, yaw; public int state, can, key; public string outfit; }
        [Serializable] public sealed class ResidentText { public int lot, state; public float time, x, y, z, yaw; public string skin; }
        /// <summary>A dog somebody's stopped, or that's with whoever lives there. Hidden is somewhere that can't be seen from outside.</summary>
        [Serializable] public sealed class DogOutText { public int lot, state; public bool hidden; public float x, y, z, yaw; }
        [Serializable] public sealed class CopText { public float x, y, z, yaw; public int state; }
        [Serializable] public sealed class FrontText { public int lot, look; public float sprinklers; public bool taped; public int marks; }
        [Serializable] sealed class MarksText { public int marks; public string left; }
        [Serializable] sealed class FrontChange { public string what, id; public bool on; public int value; }
        [Serializable] sealed class NewsText { public string news; public long tape; public int[] pieces; }
        [Serializable] sealed class NewsTapeText { public string house, tapes, outfit, shop, outcome; public long at; public float hour; }
        [Serializable] sealed class FrontAnswer { public float rest; }
        [Serializable] sealed class LiveText { public float time, hour, police; public bool over, called; public string outcome, house, tapes, log; }
        /// <summary>A house that's no use for now, and for how many seconds. 0 is until tomorrow.</summary>
        [Serializable] public sealed class ClosedText { public int lot, left; public bool died; }
        [Serializable] sealed class LotText { public int lot, number, look, rich, even; public string name, house; public bool mine, yard, taped, shop, opened, insured, ours; public int[] yours; }
        [Serializable] sealed class StreetText { public long time, shift; public int policePercent, unit; public int[] floors; public LotText[] lots; public ClosedText[] closed; }
#pragma warning restore 0649
    }
}
