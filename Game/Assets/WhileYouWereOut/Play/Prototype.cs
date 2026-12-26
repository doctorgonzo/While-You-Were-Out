using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>Runs the game: walk the neighborhood, build and prove your house, rob the others, watch the tapes.</summary>
    public sealed class Prototype : MonoBehaviour
    {
        /// <summary>
        /// The end of a break-in, in seconds, all in one place so the dark, the words and the music land together. They count from when
        /// it goes dark: after a moment to look at whoever caught you, or to feel what killed you.
        /// </summary>
        static class EndBeats
        {
            public const float Look = 2.2f; // at the cop or the dog that caught you
            public const float Feel = 0.6f; // a trap, before the dark: let the fall and the noise land
            public const float DarkDied = 0.8f, DarkAway = 1.2f; // to 92% black
            public const float Title = 0.5f, Detail = 0.8f, Rise = 0.4f; // fade in, sliding up as they do
            public const float Music = 1.0f, Count = 1.0f; // the van's total counts up over this, from Detail
            public const float Done = 2.8f; // after this it moves on
            public const int Ticks = 20;
        }

        /// <summary>How long it's been dark, which is less than how long it's been over. Negative before then.</summary>
        float EndDark => _ended - (BreakIn.CaughtBy != null || BreakIn.CauseOfDeath == BreakIn.Cuffed ? EndBeats.Look : BreakIn.Outcome is Outcome.Died or Outcome.Busted ? EndBeats.Feel : 0);

        /// <summary>From 0 to 1, starting at.</summary>
        float Beat(float at) => Mathf.Clamp01((EndDark - at) / EndBeats.Rise);

        int _ticked; // of the van's total

        /// <summary>How long you can do nothing at home before the house counts as empty.</summary>
        const float IdleLimit = 180;
        const float SayHomeEvery = 2; // quick enough that someone breaking in finds you where you are (Issue 34 gaps)

        sealed class Lived
        {
            public bool Home, Asking;
            public float Idle, Next;
        }

        EntityState[] _before;
        AudioSource[] _buzz;
        float _ended = -1, _help = 14;
        bool _paused, _sure, _serverGone;
        SettingsScreen _settings;
        ReportScreen _report;
        BugScreen _bug;
        OutfitScreen _outfits;
        AdminOptions _admin; // null unless you run the server
        Watcher _watcher; // goes when the street does
        ScreenWall _wall;
        int _logged;
        int[] _heard; // what state everything was in last frame
        Light _moon;
        HouseLayout _house;
        StartScreen _start;
        string _resident; // what the neighbor wears at home
        int _perSide; // houses, when the job started. The street could have grown since it was put up here
        Neighborhood.Lot _robbing; // the neighbor being robbed, or null
        OnlineHouse _home; // your house on the server, or null offline
        Homebody _atHome; // while you're just in your own house
        (Vector3 at, float yaw)? _backTo; // where you were standing in there, while you're building or watching something
        (int lot, StreetPlayer.Pose van)? _fromShop; // the shop of yours you're building in, and where the van was left
        StreetPlayer.Pose? _parked; // where the van was left, on the map. Null is outside your house
        bool _hasBeenIn, _offlineDisarmed;
        string _who, _waitingFor, _notice;
        float _noticeLeft;
        System.Action _retry;
        Visit _visit; // you walked in on somebody, or null
        Score _score;
        BreakIn _scored; // the job the stings below were about
        bool _scoreSpotted;
        Outcome _wasOutcome;
        Score.Mood _mood;
        EntityState _seenOther; // them, moving smoothly
        AudioSource _struggle;
        bool _wasHeld, _otherWasDown;
        float _gaspAt;
        bool _wasDown;
        float _shoving; // how much longer they'll be at it
        float _otherStride, _spottedFor;
        bool _wasSpotted, _clerkKnew, _clerkDialed;
        string _clerkSaid;
        float _clerkTalksTill;
        OnlineJob _job; // the server's side of this break-in, or null offline
        HouseLayout _outside; // how the house being robbed looks to everyone else
        Lived _living = new Lived();
        List<OnlineHouse.Taped> _tapes = new List<OnlineHouse.Taped>();
        GameObject _waitingEyes;
        string _afterWaiting; // said once the waiting's over
        PhotoAlbum _album;
        PoliceCar _police;
        bool _cased, _wasCalled; // whether you know how long you've got, and whether the alarm's done counting
        float _nextBeep;

        public BreakIn BreakIn { get; private set; }
        public HouseView View { get; private set; }
        public RobberPlayer Player
        {
            get => _player;
            private set => (_player, _crossing) = (value, ReferenceEquals(value, _player) ? _crossing : _crossing + 1);
        }
        RobberPlayer _player;
        public Surveillance Surveillance { get; private set; }
        public TapeScreen Tapes { get; private set; }
        public Lookout Lookout { get; private set; }
        public Builder Builder { get; private set; }
        public Neighborhood Street { get; private set; }
        public StreetPlayer Walker
        {
            get => _walker;
            private set => (_walker, _crossing) = (value, ReferenceEquals(value, _walker) ? _crossing : _crossing + 1);
        }
        StreetPlayer _walker;

        You _you; // one for as long as there's a street, whatever you're doing on it
        You Yourself => _you ? _you : _you = You.Create(Vector3.zero);

        int _crossing; // how many times you've gone in or out of anywhere

        /// <summary>
        /// Whether you've gone in or out of anywhere since _crossing was this. Ask after every wait: an answer about the door you were at
        /// is no good once you're somewhere else. (docs/plan-one-body.md, step 3c)
        /// </summary>
        bool Moved(int since) => !this || !Street || _crossing != since;

        /// <summary>The other people on the street, or null offline.</summary>
        public Passersby Passersby { get; private set; }

        /// <summary>The hour in the neighborhood. Tests can set it.</summary>
        public float? FixedHour
        {
            get => _fixedHour;
            set
            {
                _fixedHour = value;
                _streetAhead = value is { } hour ? System.TimeSpan.FromSeconds((hour - TownClock.HourAt(TownTime)) * Lives.Hour) : System.TimeSpan.Zero;
            }
        }

        float? _fixedHour;
        System.TimeSpan _streetAhead; // with the clock stopped, the people who live here still come and go, from that hour on
        float Hour => FixedHour ?? TownClock.HourAt(TownTime);

        /// <summary>For the admin panel's slider.</summary>
        public float TownHour => Hour;

        /// <summary>The server's idea of what time it really is.</summary>
        System.DateTime TownTime => System.DateTime.UtcNow + (_home?.Ahead ?? System.TimeSpan.Zero);

        /// <summary>Weather that stays how it is, for looking at.</summary>
        public float? FixedRain { get; set; }
        Rain _rain;

        /// <summary>Set before Start to drive the burglar with something other than a person.</summary>
        public IRobberControls Controls;

        void Start()
        {
            _score = Score.Open(transform);
            StartCoroutine(Sounds.LoadAhead());
            SetMood();
            ToolPictures.Take();
            Controls ??= Autopilot.FromEditor(this);
            if (SmokeTest.Wanted)
            {
                _house = SmokeTest.House();
                BeginBreakIn(false);
                return;
            }
            if (Controls == null)
            {
                _start = StartScreen.Open(_moon);
                return;
            }
            _house = DemoHouse.Create();
            BeginBreakIn(false);
        }

        FirstNight _first; // null once you know your way around

        /// <summary>The first job's a house of ours that the server's never heard of. After that it's all real, whatever he's still saying.</summary>
        bool OnFirstJob => _first?.At == FirstNight.Stage.Job;

        /// <summary>The lot they're robbing, or -1.</summary>
        int LotInside => _robbing?.Neighbor?.Lot ?? -1;

        /// <summary>Out to the street, unless you've never been here before.</summary>
        async void Begin()
        {
            if (_home != null)
            {
                Wait("Finding your street...");
                try
                {
                    await _home.RefreshPurse();
                    if (_home.House == null) await _home.Load();
                    if (!this || !_waitingEyes) return;
                    (_afterWaiting, _home.Lost) = (_home.Lost, null);
                }
                catch (System.Exception e)
                {
                    StopShort(e, Begin);
                    return;
                }
                StopWaiting();
            }
            _first = FirstNight.For(_home);
            if (OnFirstJob) _told = _home?.News; // it's about the empty lot, and he'll get to that
            _pick = FirstPick.For(_home);
            _tips = new Tips(_home); // once the first night's over, he keeps teaching (the tutorial, 0.8)
            if (_first?.At == FirstNight.Stage.Job) BeginFirstJob(false);
            else if (_first?.At == FirstNight.Stage.Build || _first?.At == FirstNight.Stage.Note && NeedsStarter) GoBuild(); // the note's no reason to keep whoever skipped indoors
            else GoOutside();
        }

        /// <summary>A house of ours at the end of a street of ours. The server's got nothing to do with it.</summary>
        void BeginFirstJob(bool again)
        {
            (FixedHour, FixedRain) = (FirstNight.Hour, 0);
            Street = Neighborhood.Open(new HouseLayout());
            var lot = Street.Lots.Last(l => !l.IsMine);
            lot.Becomes(StandIns.FirstJob(), 0);
            Street.Rebuild(lot);
            _robbing = lot;
            _house = lot.House;
            _help = again ? 0 : 14;
            Street.Enter(lot);
            BreakIn = lot.Job;
            BreakIn.StartHour = FirstNight.Hour;
            View = lot.View;
            ParkVan();
            BeginPlaying();
            BreakIn.Tools.Clear(); // a crowbar's plenty
            _cased = false;
            Sounds.PlayFlat("van_door");
            _first.StartJob(again);
        }

        void EndFirstJob()
        {
            bool done = _first.FinishJob(BreakIn);
            string took = string.Join(",", BreakIn.Stolen.Select(l => l.Id));
            ClearAway();
            (FixedHour, FixedRain) = (null, null);
            if (!done) BeginFirstJob(true);
            else if (_home != null) KeepFirstLoot(took);
            else GoBuild();
        }

        /// <summary>What they took really is theirs: the TV's for their own house, and he teaches them to sell the rest once they've seen their tape. (Issue 53)</summary>
        async void KeepFirstLoot(string took)
        {
            Wait("Driving back...");
            try
            {
                await _home.MoveMoney("firstjob", took, 1);
                if (!this || !_waitingEyes) return;
            }
            catch (System.Exception e)
            {
                // Without it there's just nothing to sell yet, which isn't worth stopping anybody for.
                if (!IsOnlineTrouble(e)) Debug.LogException(e);
                if (!this || !_waitingEyes) return;
            }
            StopWaiting();
            GoBuild();
        }

        /// <summary>They skipped, and quit before they were given their house.</summary>
        bool NeedsStarter => _home == null ? Builder.NothingSaved : (_home.House?.Floors.Count ?? 0) == 0;

        /// <summary>It's only the lessons that go. Whoever's still on the practice job goes straight to their new house, and anybody else stays where they are.</summary>
        void SkipFirstNight()
        {
            bool needsHouse = _first.Skip();
            _pick = FirstPick.For(_home);
            (FixedHour, FixedRain) = (null, null);
            if (_atHome) _atHome.IsTapeIn = false; // that was only for the lesson
            if (needsHouse) GoBuild();
            else SetPaused(false);
        }

        /// <summary>The tape of the one who came by while you were out. He's one of ours, so it was never on the server.</summary>
        void WatchFirstTape()
        {
            var came = _first.WhoCame(_house, Hour);
            var house = _house;
            LeaveStreet();
            SetDaylight(false);
            var job = new BreakIn(house) { StartHour = came.Job.StartHour };
            View = HouseView.Build(job, burglar: Outfits.OnJob(null));
            View.Show(job.States);
            Tapes = TapeScreen.Open(View, house, (EntityState[])job.States.Clone(), came.Tapes, came.Job.Log, new List<LootDef>(), came.Caught ? "Your house got one." : "Someone's been here.", job.ClockAt, true);
            Tapes.Address = (Street ? Street : _kept)?.Mine?.Address;
            SetPaused(false);
        }

        void OpenBuilder()
        {
            try
            {
                Builder = Builder.Open(_home);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e); // which sends it in
                Notify(Explain(e), Tone.Bad);
                GoOutside();
                return;
            }
            if (_first?.HasNote == true)
            {
                Builder.GiveStarter();
                _first.StartBuilding(_home);
            }
            SetDaylight(true);
            SetPaused(false);
        }

        void CloseBuilder()
        {
            var wants = Builder.Wants;
            _house = Builder.House;
            Destroy(Builder.gameObject);
            Builder = null;
            _help = 14;
            if (wants == Builder.Wish.Outside)
            {
                GoOutside();
                return;
            }
            if (wants == Builder.Wish.Inside)
            {
                GoOutside(true);
                return;
            }
            if (_home != null && wants == Builder.Wish.Prove)
            {
                ProveOnline();
                return;
            }
            SetDaylight(false);
            BeginBreakIn(wants == Builder.Wish.Prove);
        }

        /// <summary>A house only goes live if the server saw its owner get out of it.</summary>
        async void ProveOnline()
        {
            Wait("Locking up...");
            try
            {
                var (id, house) = await _home.Prove();
                if (!this || !_waitingEyes) return;
                StopWaiting();
                _house = house;
                SetDaylight(false);
                BeginBreakIn(true, id);
            }
            catch (System.Exception e)
            {
                if (!IsOnlineTrouble(e)) Debug.LogException(e);
                if (!this || !_waitingEyes) return;
                StopWaiting();
                Notify(Explain(e), Tone.Bad);
                OpenBuilder();
            }
        }

        static bool IsOnlineTrouble(System.Exception e) => Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate || e is System.FormatException;
        static string Explain(System.Exception e) => IsOnlineTrouble(e) ? Online.Explain(e) : "Something went wrong.";

        /// <summary>
        /// Sees somebody through a door. If something goes wrong that nobody planned for, they're left standing outside it to try again.
        /// Left wanting to go in, they'd be sent through the same trouble every frame.
        /// </summary>
        async void AtDoor(System.Func<System.Threading.Tasks.Task> go)
        {
            var (walker, at) = (Walker, _crossing);
            try
            {
                await go();
            }
            catch (System.Exception e)
            {
                if (!this) return;
                Debug.LogException(e);
                (_goingHome, _askingToRob) = (false, false);
                if (Moved(at)) return;
                Notify(Explain(e), Tone.Bad);
                walker.NeverMind();
            }
        }

        /// <summary>
        /// The house is ready, so the door opens once its handle's turned. False if they've let go of it, or something's come up. With no
        /// door in the way, there's nothing to wait for.
        /// </summary>
        async System.Threading.Tasks.Task<bool> Opens(StreetPlayer walker, int at)
        {
            if (Moved(at)) return false; // whatever they've got hold of now, it isn't this
            var door = walker.Door;
            door?.Answer(true);
            while (!Moved(at) && walker.Door == door && door?.IsOver == false) await Awaitable.NextFrameAsync();
            return !Moved(at) && walker.Wants != StreetPlayer.Wish.None;
        }

        /// <summary>How long a door took, and what of, for making it quicker.</summary>
        static void TimeDoor(string what, float asked, float told, float ready) =>
            Debug.Log($"door: {what}, {(told - asked) * 1000:0} ms for the server and {(ready - told) * 1000:0} ms for the house");

        /// <summary>Goes in. Online, that means making sure nobody's in there, and finding out what's gone.</summary>
        async System.Threading.Tasks.Task GoHome()
        {
            var walker = Walker;
            // They said they were home, and then they weren't.
            void NotIn()
            {
                _goingHome = false;
                if (this && _home != null && Walker) SayHome(false);
            }
            if (_home != null)
            {
                int at = _crossing;
                try
                {
                    var (burglar, robbed) = await _home.SayHome(true);
                    if (Moved(at))
                    {
                        NotIn();
                        return;
                    }
                    if (burglar)
                    {
                        // Nothing says so. You open the door, and either you notice or you don't.
                        walker.Commit();
                        var found = await _home.WalkIn();
                        if (Moved(at)) return;
                        bool up = await Street.GetReady(Street.Mine, found.house, living: true);
                        if (Moved(at) || !await Opens(walker, at)) return;
                        BeginLiving(found, up);
                        return;
                    }
                    // Whatever's missing is missing. It's up to you to notice.
                    if (robbed) await _home.Refresh(robbed: true);
                    _tapes = await _home.ListTapes();
                    if (Moved(at))
                    {
                        NotIn();
                        return;
                    }
                }
                catch (System.Exception e) when (IsOnlineTrouble(e))
                {
                    // With no server there are no burglars either, so there's no harm in going in.
                    if (Moved(at)) return;
                }
                finally
                {
                    _goingHome = false;
                }
            }
            if (!Homebody.CanLive(_home?.House ?? Street.Mine.House))
            {
                GoBuild();
                return;
            }
            int crossing = _crossing;
            _goingHome = true; // still, until the inside's ready
            Bring(Walker.InArms);
            var inside = _bringing?.into ?? _home?.House ?? Street.Mine.House;
            bool ready = await Street.GetReady(Street.Mine, inside, living: true);
            if (Moved(crossing) || !await Opens(walker, crossing))
            {
                if (this && Street) Street.NeverMind(Street.Mine, inside);
                NotIn();
                return;
            }
            BeginLiving(ready: ready);
        }

        // Something out of the van that's on its way into the house: a copy of the house with it in, until it's really been put somewhere.
        (string id, LootDef thing, HouseLayout into, HouseLayout from)? _bringing;

        void Bring(string id)
        {
            _bringing = null;
            if (id == null || _home?.House is not { } house || Catalog.Find(id) is not { IsLoot: true } kind || !house.TryGetFrontDoor(out var door, out var outward)) return;
            var into = HouseFile.Read(HouseFile.Write(house));
            kind.Place(into, door.Center - outward * 0.5f, 0);
            _bringing = (id, into.Loot[into.Loot.Count - 1], into, house);
        }

        /// <summary>It's only out of the van for good once it's put down.</summary>
        async System.Threading.Tasks.Task<bool> TakeOutOfVan(string id)
        {
            try
            {
                await _home.MoveMoney("carry", id, 1);
                if (_bringing?.id == id) _bringing = null;
                return this;
            }
            catch (System.Exception e) when (IsOnlineTrouble(e))
            {
                if (this) Notify(Explain(e), Tone.Bad);
                return false;
            }
        }

        /// <summary>Into your own shop. You empty the register and the safe first, and then you can look around, or rewire it.</summary>
        async System.Threading.Tasks.Task GoToShop()
        {
            var (walker, at) = (Walker, _crossing);
            walker.Commit(); // the register's as good as empty
            bool opened = walker.Nearby?.Neighbor?.IsOpened == true;
            var lot = walker.Nearby;
            var from = lot != null ? (Street.NumberOf(lot), walker.Parked) : ((int, StreetPlayer.Pose)?)null;
            try
            {
                int took = await _home.GoInShop(opened);
                if (Moved(at)) return;
                bool built = lot != null && (!opened || _home.House.Proved) && Homebody.CanLive(_home.House);
                if (!built || !await BeginMinding(lot, opened))
                {
                    if (Moved(at)) return;
                    if (!_home.AtShop) await _home.GoInShop(opened); // it never went up, so there's only the plan to look at
                    if (Moved(at)) return;
                    _fromShop = from;
                    GoBuild();
                }
                Sounds.PlayFlat(took > 0 ? "coins" : "door_open");
                Notify(took > 0 ? $"You emptied the register and the safe. That's ${took:n0} for your vault." : opened && !built ? "Build it, then prove it, and it opens." : "Nothing in the register yet.", took > 0 ? Tone.Good : Tone.Info);
            }
            catch (System.Exception e) when (IsOnlineTrouble(e))
            {
                if (Moved(at)) return;
                Notify(Explain(e), Tone.Bad);
                if (_home.AtShop)
                {
                    _fromShop = from;
                    GoOutside(); // it got as far as the door
                }
                else walker.NeverMind();
            }
            finally
            {
                _goingHome = false;
            }
        }

        /// <summary>
        /// Puts you in your own house, with the street still going on outside. It's done the way a robbery is.
        /// Ready is when it's been put up to live in already.
        /// </summary>
        void BeginLiving((HouseLayout house, float hour, bool disarmed, string state, string outfit, string company)? walkedIn = null, bool ready = false, string since = null)
        {
            var (cameFrom, lit) = (_goingHome ? Walker.Standing : (StreetPlayer.Pose?)null, Walker.LightOn);
            _goingHome = false;
            var (van, steps) = (Walker.Parked, Walker.Steps);
            _parked = van;
            Walker = null;
            var mine = Street.Mine;
            if (_bringing is { } coming && (walkedIn != null || coming.from != _home?.House)) _bringing = null; // it's still in the van
            var house = _bringing?.into ?? (_home != null ? walkedIn?.house ?? _home.House : mine.House);
            if (ready) Street.FinishSwap(mine);
            if (!ready || mine.House != house) // it can change while it's going up
            {
                mine.House = house;
                Street.Rebuild(mine, living: true);
            }
            Street.Enter(mine);
            _house = mine.House;
            BreakIn = mine.Job;
            BreakIn.StartHour = walkedIn?.hour ?? Hour;
            BreakIn.StartedAt = TownTime;
            if (walkedIn == null && mine.Dog is { IsHere: true } dog) BreakIn.DogComesFrom(dog.State); // a server says where it is if there's a burglar
            BreakIn.Disarmed = _house.HasAlarmPanel && (walkedIn?.disarmed ?? _home?.Disarmed ?? _offlineDisarmed);
            View = mine.View;
            var built = (EntityState[])BreakIn.States.Clone(); // before hearing what a burglar's done
            if (walkedIn is { } going)
            {
                if (going.company != null) BreakIn.GoUndercover(going.company);
                else if (since == null) _backTo = null; // unless they were in here the whole time
                View.OtherIsBurglar = true;
                View.OtherSkin = Outfits.OnJob(going.outfit);
                _visit = _home.Follow(BreakIn, going.state, since);
                _visit.Ended += () => FinishVisit(mine);
                _visit.Crowded += many => Notify($"There's {many} of them. Get outside, and the police come faster.", Tone.Bad); // you can't take on that many (Issue 34)
            }
            BeginPlaying(walksIn: cameFrom != null || _backTo != null);
            if (_visit != null)
                _visit.PutBack += at =>
                {
                    Player.PutBack(View.Frame.InWorld(at.ToRules()));
                    _hasBeenIn = _house.IsInside(at.ToRules()); // being put back on the porch isn't walking out
                };
            _atHome = Homebody.Open(Street, _home, Player, van, built);
            _first?.BackHome(_house);
            _atHome.IsTapeIn = _first?.HasTape == true;
            Player.Home = _atHome;
            CountTapes();
            _atHome.Tell = text => Notify(text);
            if (_home != null && _visit == null) Company.Open(Street, _home, BreakIn, Player, built, _atHome.transform); // for when the crew come round
            _atHome.Arranging.Done = KeepArrangement;
            if (Passersby) Passersby.Resident = _atHome;
            _help = 8;
            Physics.SyncTransforms();

            _hasBeenIn = _backTo is { } back && _house.IsInside(back.at.ToRules()) && !BreakIn.TryGetHole(Tile.At(back.at.ToRules()), out _, out _) && HasRoom(View.Frame.InWorld(back.at.ToRules()));
            if (_hasBeenIn)
            {
                var stood = View.Frame.InWorld(_backTo.Value.at.ToRules());
                if (!_you.IsAt(stood)) Player.PutBack(stood);
                Player.Face(View.Frame.WorldYaw(_backTo.Value.yaw));
            }
            else if (_house.TryGetFrontDoor(out var door, out var outward))
            {
                var at = door.Center + outward * 1.2f;
                // From wherever by the door they were standing, looking the way they were.
                if (cameFrom is { } stood && mine.FromStreet(stood.At) is var here && Vector3.ProjectOnPlane(here - door.Center.ToUnity(), Vector3.up).magnitude < Doorway.LetsGo + 0.2f && !_house.IsInside(here.ToRules()))
                    Player.CarryOn(stood.At, stood.Yaw, stood.Pitch, lit, false, _visit != null ? (at, steps) : ((System.Numerics.Vector3, Footsteps)?)null); // the server has them on the step
                else
                {
                    Player.PutBack(View.Frame.InWorld(at));
                    Player.Face(View.Frame.WorldYaw(Mathf.Atan2(-outward.X, -outward.Z) * Mathf.Rad2Deg));
                    BreakIn.States[BreakIn.Me.Id].Position = at;
                }
                int index = Enumerable.Range(0, BreakIn.Doors.Count).First(i => BreakIn.Doors[i].Kind == EdgeKind.FrontDoor && BreakIn.Doors[i].Center == door.Center);
                _letIn = !BreakIn.IsOpen(index) && BreakIn.TryUseDoor(index);
                if (_letIn) Sounds.Play("door_open", View.Frame.InWorld(door.Center));
            }
            else Player.PutBack(View.Frame.InWorld(_house.Start));
            if (_bringing is { } brought) _atHome.Arranging.BroughtIn(_house.Loot.IndexOf(brought.thing), () => TakeOutOfVan(brought.id));
            _backTo = null;
            _lastAt = Player.transform.position;
            if (_home != null) ReadNews();
        }

        async void ReadNews()
        {
            try
            {
                var (headlines, tape, pieces) = await _home.ReadNeighborhoodNews();
                (TvScreen.Headlines, TvScreen.Painted) = (headlines, pieces);
                if (tape != NewsReel.Showing) NewsReel.Put(tape, tape == 0 ? null : await _home.WatchNews(tape));
            }
            catch (System.Exception e) when (IsOnlineTrouble(e))
            {
                // No news is good news.
            }
        }

        bool _letIn; // the door only opened to let you in, so it'll shut behind you
        float _doorFor;
        Vector3 _lastAt;

        /// <summary>The front door shuts behind you, unless you're in too much of a hurry. Whoever goes by can see if it's open.</summary>
        void MindTheDoor(Edge door, bool running, bool leaving)
        {
            int index = BreakIn.Doors.FindIndex(d => d.Kind == EdgeKind.FrontDoor && d.Center == door.Center);
            bool open = BreakIn.IsOpen(index);
            if (_visit != null || BreakIn.HandsOff) return;
            _letIn &= open;
            if (_letIn && !leaving && _hasBeenIn && Vector3.ProjectOnPlane(Player.transform.position - View.Frame.InWorld(door.Center), Vector3.up).magnitude > 1.3f)
            {
                _letIn = false;
                if (!running && BreakIn.TryUseDoor(index))
                {
                    Sounds.Play("door_close", View.Frame.InWorld(door.Center));
                    open = false;
                }
            }
            if (leaving && !running) open = false;
            _doorFor = open == _house.FrontOpen ? 0 : _doorFor + Time.deltaTime;
            if (open == _house.FrontOpen || _doorFor < 1.5f && !leaving) return;
            _house.FrontOpen = open;
            if (_home == null) return;
            _home.House.FrontOpen = open;
            SayDoor(open);
        }

        async void SayDoor(bool open)
        {
            try
            {
                await _home.LeaveDoor(open);
            }
            catch (System.Exception e) when (IsOnlineTrouble(e))
            {
                // Then nobody else knows either.
            }
        }

        // The phone on the wall

        DeskScreen _close; // a phone, the cork board, the tape shelf, or your crew
        bool Busy => _close || _counter;

        /// <summary>The same, if it needs the pointer. On a call, you're walking around.</summary>
        bool UpClose => _counter || _close && !OnCall;
        bool OnCall => _close is PhoneBook { InView: true };
        bool _wasOnCall;

        /// <summary>Steps up to the cork board or the tape shelf.</summary>
        void StepUp()
        {
            bool board = _atHome.WantsBoard;
            _atHome.WantsBoard = _atHome.WantsShelf = false;
            if (_home == null)
            {
                Notify("Nobody robs you while you're offline.");
                return;
            }
            var home = _atHome;
            _close = board ? GrudgeBoard.Open(_home) : (DeskScreen)TapeShelf.Open(_home, _tapes, tapes =>
            {
                _tapes = tapes;
                if (_atHome == home) CountTapes();
            });
            Player.enabled = false;
            SetPaused(false);
        }

        void OpenCrewAtHome()
        {
            _close = CrewScreen.Open(_home);
            Player.enabled = false;
            SetPaused(false);
        }

        void PickUp()
        {
            if (_atHome) _atHome.WantsPhone = false;
            Player.WantsPhone = false;
            if (_home == null || !Street)
            {
                Sounds.PlayFlat("phone_pickup");
                Notify("There's no dial tone. You're offline.");
                return;
            }
            _close = PhoneBook.Open(_home, Street, Street.NumberOf(_robbing ?? Street.Mine), see: SeeCall);
            _wasOnCall = OnCall;
            Player.enabled = OnCall;
            SetPaused(false);
        }

        /// <summary>From the book to a call or back: whether you're reading or walking.</summary>
        void MindTheCall()
        {
            if (OnCall == _wasOnCall) return;
            _wasOnCall = OnCall;
            if (!_close) return;
            Player.enabled = OnCall;
            SetPaused(_paused);
        }

        /// <summary>You, from behind, with whichever phone in here is nearest.</summary>
        PhoneView SeeCall()
        {
            if (!Player) return null; // it's just ended
            var feet = Player.transform.position;
            Transform phone = null;
            string handset = PhoneCord.Wall;
            for (int id = 1; id < BreakIn.States.Length; id++)
            {
                if (BreakIn.Entities[id].Kind != EntityKind.Loot || BreakIn.States[id].State != LootState.Loose) continue;
                string what = BreakIn.House.Loot[BreakIn.Entities[id].Index].Id;
                if (!Catalog.IsPhone(what) || !(View.BodyOf(id) is { } body) || !body) continue;
                if (phone && (body.position - feet).sqrMagnitude > (phone.position - feet).sqrMagnitude) continue;
                (phone, handset) = (body, PhoneCord.HandsetFor(what));
            }
            // Behind a counter, it's somewhere in front of you.
            var at = phone ? phone.position + Vector3.down * 0.1f : feet + Quaternion.Euler(0, Player.Yaw, 0) * new Vector3(0, 1, 0.6f);
            var you = Player;
            you.OnPhone = true;
            bool working = !BreakIn.Living && !BreakIn.Proving;
            return PhoneView.Open(you.Eyes, you.Motor, () => you.Frame.World(BreakIn.States[BreakIn.Me.Id]), !working ? Skins.AtHome : BreakIn.Company != null ? Outfits.Uniform(Skins.OnJob, BreakIn.Company) : Skins.OnJob,
                working, phone, at, handset, () =>
                {
                    if (you) you.OnPhone = false;
                });
        }

        void HangUp()
        {
            if (!Busy) return;
            if (_close is PhoneBook call) call.Leave();
            if (_close) Destroy(_close.gameObject);
            if (_atHome && _close is TapeShelf { Taken: { } tape })
            {
                _atHome.Carry(tape);
                Sounds.PlayFlat("tape_take");
            }
            _close = null;
            if (Player) Player.enabled = true;
            SetPaused(false);
        }

        /// <summary>Whoever it was has gone. Finds out what that did to your house, without saying so.</summary>
        async void FinishVisit(Neighborhood.Lot mine)
        {
            var visit = _visit;
            try
            {
                await _home.Refresh();
                _tapes = await _home.ListTapes();
            }
            catch (System.Exception e) when (IsOnlineTrouble(e))
            {
                // It gets asked for again on the way back in.
            }
            if (!this || _visit != visit) return;
            visit.Dispose();
            _visit = null;
            BreakIn.StopVisiting();
            BreakIn.Disarmed = _house.HasAlarmPanel && _home.Disarmed;
            BreakIn.HearAlarm(-1, null);
            _living.Home = false;
            if (_atHome) CountTapes();
        }

        void CountTapes() => (_atHome.HasTapes, _atHome.HasNewTape) = (_tapes.Count > 0 || _atHome.IsTapeIn, _atHome.IsTapeIn || _tapes.Any(t => !t.seen));

        internal static bool HasRoom(Vector3 feet) => !Physics.CheckCapsule(feet + Vector3.up * 0.45f, feet + Vector3.up * 1.5f, 0.22f, 1 << Layers.Solid | 1 << Layers.Glass);

        /// <summary>The house you were in stays up a moment after you've left it, without the noises that were only for you.</summary>
        void HushHouse()
        {
            foreach (var buzz in _buzz) buzz.Stop();
            _struggle.Stop();
            if (_police) Destroy(_police.gameObject);
            _police = null;
        }

        /// <summary>Out of the house and back on the street, at the same spot unless there's another. Staying is when you're going straight back in.</summary>
        void EndLiving(StreetPlayer.Pose? at = null, bool staying = false)
        {
            HangUp();
            if (Lookout) Destroy(Lookout.gameObject); // they were at the peephole or a window when somebody broke in
            Lookout = null;
            _visit?.Dispose();
            _visit = null;
            if (_home != null) Street.Mine.House = _home.House;
            _offlineDisarmed = BreakIn.Disarmed;
            if (BreakIn.HasDog && BreakIn.IsDogHere) Street.LeaveDog(Street.Mine, BreakIn.Dog);
            var here = at ?? new StreetPlayer.Pose { At = Street.transform.InverseTransformPoint(Player.transform.position), Yaw = Player.Yaw - Street.Turn, Pitch = Player.Pitch };
            Destroy(_atHome.gameObject);
            (Player, _atHome, View, _alarmLog) = (null, null, null, null);
            HushHouse();
            Street.Enter(null);
            if (!staying) Street.SwapBehind(Street.Mine);
            GoWalking(null, here);
            if (_bringing is { } still) Walker.TakeUp(still.id); // back out with it
            _bringing = null;
        }

        /// <summary>Something's been put somewhere else.</summary>
        void KeepArrangement()
        {
            var was = _home != null ? null : Builder.Current();
            if (_home == null)
            {
                _house.Proved = was.Proved && Rearranged.StillProved(was, _house);
                Builder.Keep(_house);
            }
            else _home.Save(_house); // and the server says whether it's still proved
        }

        List<string> _alarmLog; // what you're reading at the panel
        Vector3 _readingAt;

        async void ReadAlarmLog()
        {
            _atHome.WantsLog = false;
            _readingAt = Player.transform.position;
            if (_alarmLog != null)
            {
                _alarmLog = null;
                return;
            }
            if (_first?.HasTape == true)
            {
                var job = _first.WhoCame(_house, Hour).Job;
                _alarmLog = job.Log.Select(l => job.ClockAt(l.Time) + "  " + l.Text).ToList();
                return;
            }
            var home = _atHome;
            try
            {
                var lines = await _home.ReadLogOf(_tapes[0].id);
                if (this && _atHome == home) _alarmLog = lines.Count > 0 ? lines : new List<string> { "Nothing." };
            }
            catch (System.Exception e) when (IsOnlineTrouble(e))
            {
                if (this && _atHome == home) Notify(Explain(e), Tone.Bad);
            }
        }

        /// <summary>Whatever you're up to in there. True if you've stopped being there.</summary>
        bool RunHome()
        {
            if (Busy)
            {
                if (_close.Done)
                {
                    var reel = (_close as TapeShelf)?.ForReel;
                    HangUp();
                    if (reel != null) MakeReel(reel);
                }
                return false;
            }
            if (_atHome.WantsBoard || _atHome.WantsShelf)
            {
                StepUp();
                return false;
            }
            if (_atHome.WantsPhone)
            {
                PickUp();
                return false;
            }
            if (_visit == null && _home != null && Keys.Down(Act.Crew) && Controls == null)
            {
                OpenCrewAtHome();
                return false;
            }
            if (_visit == null && Keys.Down(Act.Build) && Controls == null)
            {
                GoBuild();
                return true;
            }
            if (_atHome.WantsTapes)
            {
                WatchTapes();
                return true;
            }
            if (_atHome.WantsLog) ReadAlarmLog();
            if (_alarmLog != null && (Player.transform.position - _readingAt).magnitude > 0.6f) _alarmLog = null;
            if (_atHome.WantsLook is { } opening)
            {
                _atHome.WantsLook = null;
                Player.gameObject.SetActive(false);
                Lookout = Lookout.Open(Street, _home, _atHome, opening);
                return true;
            }
            // Step out of the door, and you're out.
            var at = Player.transform.position;
            bool inside = _house.IsInside(Player.Spot);
            _hasBeenIn |= inside;
            bool running = Vector3.ProjectOnPlane(at - _lastAt, Vector3.up).magnitude > 3.2f * Time.deltaTime;
            _lastAt = at;
            if (!_house.TryGetFrontDoor(out var door, out _)) return false;
            MindTheDoor(door, running, false);
            if (inside || at.y > 0.5f || !Player.Motor.Grounded) return false;
            if (Vector3.ProjectOnPlane(at - View.Frame.InWorld(door.Center), Vector3.up).magnitude < (_hasBeenIn ? 0.9f : 3.5f)) return false;
            MindTheDoor(door, running, true);
            if (!running || _visit != null) Sounds.Play("door_close", View.Frame.InWorld(door.Center));
            EndLiving();
            return true;
        }

        /// <summary>Your own traps got you.</summary>
        void WakeUpOutside()
        {
            var mine = Street.Mine;
            _house.TryGetFrontDoor(out var door, out var outward);
            var (middle, ahead) = (door.Center.ToUnity(), outward.ToUnity());
            var aside = Vector3.Cross(Vector3.up, ahead);
            var lawn = mine.Doorstep;
            foreach (var spot in new[] { ahead * 2.6f + aside * 2, ahead * 2.6f - aside * 2, ahead * 2.6f, ahead * 1.6f + aside * 1.5f })
            {
                if (!HasRoom(mine.ToStreet(middle + spot))) continue;
                lawn = mine.ToStreet(middle + spot);
                break;
            }
            var visit = _visit;
            EndLiving(new StreetPlayer.Pose { At = lawn, Yaw = mine.Yaw + 20, Pitch = -60 });
            Notify("You came to on your own lawn." + (visit?.Bill > 0 ? $" The hospital sent a bill for ${visit.Bill:n0}." : ""), Tone.Bad);
            if (visit == null) PayHospital();
            else CountMoney();
        }

        async void PayHospital()
        {
            if (_home == null) return;
            try
            {
                int paid = await _home.PayHospital();
                if (this && paid > 0) Notify($"You came to on your own lawn. The hospital sent a bill for ${paid:n0}.", Tone.Bad);
            }
            catch (System.Exception e) when (IsOnlineTrouble(e))
            {
                // This one's on them.
            }
        }

        /// <summary>Tells the server you're in, for as long as you're doing something there.</summary>
        void KeepHouse()
        {
            if (_home == null || _waitingEyes || _visit != null || _lettingIn) return;
            bool home = !Walker && _robbing == null && (Builder || Player || Tapes && (Surveillance || _backTo != null)); // testing counts
            _living.Idle = Keys.Busy || home && !_living.Home ? 0 : _living.Idle + Time.unscaledDeltaTime;
            if (_minding && !_toBuild && (_mindNext -= Time.unscaledDeltaTime) <= 0)
            {
                _mindNext = MindEvery;
                SayMinding(true);
            }
            if (home && !_living.Home) _living.Next = 0;
            if (home && (Builder || _atHome || Tapes) && _living.Idle >= IdleLimit)
            {
                WanderOff();
                return;
            }
            bool left = _living.Home && !home;
            _living.Home = home;
            _living.Next -= Time.unscaledDeltaTime;
            if (_living.Asking || !left && (!home || _living.Next > 0)) return;
            _living.Next = SayHomeEvery;
            SayHome(home && _living.Idle < IdleLimit);
        }

        /// <summary>It's the same whether anybody's been in or not. That's for you to find out.</summary>
        void WanderOff()
        {
            _living.Idle = 0;
            if (_atHome && Player && !Builder && !Tapes)
            {
                // The street's right outside, so it's only your eyes closing for a moment.
                Jolt.Flash(Color.black, 0.8f);
                Notify("You nodded off, so you went out for some air.");
                EndLiving(new StreetPlayer.Pose { At = Street.Mine.Doorstep, Yaw = Street.Mine.Yaw + 180 });
                return;
            }
            LeaveStreet();
            if (Builder) Destroy(Builder.gameObject);
            Builder = null;
            Notify("You nodded off, so you went out for some air.");
            GoOutside();
        }

        /// <summary>Where you are in the house, and which way you're facing in it.</summary>
        (Vector3 at, float yaw) InTheHouse() => (Player.Spot.ToUnity(), Player.Frame.HouseYaw(Player.Yaw));

        bool _lettingIn;

        /// <summary>
        /// Somebody's at the door, and they look all right. The house becomes a break-in with you already in it. It's put up out of sight
        /// while you carry on, because a hitch would give a quiet burglar away.
        /// </summary>
        async void LetThemIn()
        {
            string company = _home.Caller;
            var (street, living, job) = (Street, _atHome, BreakIn);
            var steps = new Visit.Footsteps(job);
            _lettingIn = true;
            var here = InTheHouse();
            bool inside = _house.IsInside(here.at.ToRules());
            try
            {
                var found = await _home.WalkIn(inside ? here : ((Vector3, float)?)null);
                bool StillHere() => this && living && _atHome == living && Street == street && !Builder && _visit == null;
                if (!StillHere()) return;
                bool ready = await street.GetReady(street.Mine, found.house, living: true);
                if (!StillHere())
                {
                    if (street) street.NeverMind(street.Mine, found.house);
                    return;
                }
                string since = steps.Stop();
                here = InTheHouse();
                var (pitch, light) = (Player.Pitch, Player.LightOn);
                EndLiving(staying: ready);
                if (inside) _backTo = here;
                BeginLiving(found, ready, inside ? since : null);
                if (inside)
                {
                    Player.CarryOn(View.Frame.InWorld(here.at.ToRules()), View.Frame.WorldYaw(here.yaw), pitch, light, false);
                    (_hasBeenIn, _lastAt) = (true, Player.transform.position);
                }
                // Broken in on: nothing says so, not even the phone. You find out the way anybody would. (Step 4)
                if (company == null) return;
                Sounds.PlayFlat("someone_outside");
                Notify($"Somebody from the {company} company is here to {Undercover.Excuse(company)}. The work order says {Undercover.WorkOrder(found.house, company)}.");
            }
            catch (System.Exception e) when (IsOnlineTrouble(e))
            {
                // They've gone again already, or the server has.
            }
            finally
            {
                _lettingIn = false;
                if (_visit == null) steps.Stop();
            }
        }

        async void SayHome(bool home)
        {
            _living.Asking = true;
            try
            {
                var (burglar, robbed) = await _home.SayHome(home);
                if (!this) return;
                if (_home.Outside > _wereOutside && (Builder || _atHome)) Sounds.PlayFlat("someone_outside");
                _wereOutside = _home.Outside;
                // Planning the place out when somebody broke in: back in the house, which has a burglar in it now. (Issue 34 gaps)
                if (home && burglar && _home.BrokeIn && Builder && _visit == null && !_waitingEyes)
                {
                    _house = Builder.House;
                    Destroy(Builder.gameObject);
                    Builder = null;
                    GoOutside(true);
                    return;
                }
                if (home && burglar && (_home.Caller != null || _home.BrokeIn) && _atHome && !Builder && _visit == null && !_waitingEyes)
                {
                    LetThemIn();
                    return;
                }
                // You lost touch for a while, and somebody took their chance.
                if (home && !_waitingEyes && (Builder || _atHome) && (burglar || robbed || _home.Overtaken)) WanderOff();
            }
            catch (System.Exception e) when (IsOnlineTrouble(e))
            {
                // The builder already says so if changes aren't getting through.
            }
            finally
            {
                _living.Asking = false;
            }
        }

        /// <summary>Opens the newest tapes you haven't seen, or the last ones again.</summary>
        void WatchTapes()
        {
            if (_first?.HasTape == true && !(_atHome && _atHome.Carried != null))
            {
                WatchFirstTape();
                return;
            }
            PlayTape((_atHome ? _atHome.Carried : null) ?? _tapes.Find(t => !t.seen) ?? _tapes[0]);
        }

        /// <summary>One of your tapes, and from there you can go to the one before it or after it.</summary>
        async void PlayTape(OnlineHouse.Taped next)
        {
            LeaveStreet();
            Wait("Rewinding the tapes...");
            try
            {
                var found = await _home.Watch(next.id);
                if (!this || !_waitingEyes) return;
                StopWaiting();
                next.seen = true;
                PutInTape(found);
                (Tapes.Which, Tapes.OutOf) = (_tapes.FindIndex(t => t.id == next.id), _tapes.Count);
                SetPaused(false);
            }
            catch (System.Exception e)
            {
                StopShort(e, () => GoOutside(true));
            }
        }

        void PutInTape(OnlineHouse.Recorded found)
        {
            SetDaylight(false);
            var job = new BreakIn(found.House) { StartHour = found.Hour };
            View = HouseView.Build(job, burglar: found.Outfit);
            // Anybody else on it is you, or whoever was working in your shop.
            View.OtherSkin = found.House.Business is Business shop ? shop.ClerkOn(Mathf.Max(0, shop.Opened ? _home.Opened : _home.MyShop)) : Skins.AtHome;
            View.Show(job.States);
            Tapes = TapeScreen.Open(View, found.House, (EntityState[])job.States.Clone(), found.Tapes, found.Log, found.Stolen, found.Headline, job.ClockAt, true);
            (Tapes.Who, Tapes.FilmedAt, Tapes.Face, Tapes.Tally) = (found.Who, found.At, found.Face, found.Tally);
            var street = Street ? Street : _kept;
            Tapes.Address = (found.House.Business != null ? street?.Lots.FirstOrDefault(l => l.IsMyShop) : street?.Mine)?.Address;
        }

        // A best-of, from more than one tape

        const int ReelClips = 10, ClipsFromOne = 3;
        readonly Queue<(OnlineHouse.Recorded found, List<BestBits.Shot> take)> _reel = new Queue<(OnlineHouse.Recorded, List<BestBits.Shot>)>();
        int _reelPictures;

        /// <summary>Goes through the tapes they've kept, picks the best of all of it, and makes a video. The best one's saved for last.</summary>
        async void MakeReel(List<OnlineHouse.Taped> tapes)
        {
            LeaveStreet();
            Wait("Going through your tapes...");
            try
            {
                var found = new List<(OnlineHouse.Recorded tape, BestBits.Moment moment)>();
                foreach (var tape in tapes)
                {
                    var one = await _home.Watch(tape.id);
                    if (!this || !_waitingEyes) return;
                    var job = new BreakIn(one.House) { StartHour = one.Hour };
                    found.AddRange(BestBits.ForReel(job, (EntityState[])job.States.Clone(), one.Tapes, ClipsFromOne).Select(m => (one, m)));
                }
                _reel.Clear();
                foreach (var part in found.OrderByDescending(f => f.moment.Worth).Take(ReelClips).GroupBy(f => f.tape).OrderBy(g => g.Max(f => f.moment.Worth)))
                    _reel.Enqueue((part.Key, BestBits.Cut(part.Select(f => f.moment).OrderBy(m => m.Time).ToList(), part.Key.Tapes)));
                if (_reel.Count == 0)
                {
                    Notify("There's nobody on any of them.");
                    GoOutside(true);
                    return;
                }
                _reelPictures = _reel.Sum(p => TapeScreen.PicturesIn(p.take));
                StopWaiting();
                NextInReel(null);
                SetPaused(false);
            }
            catch (System.Exception e)
            {
                StopShort(e, () => GoOutside(true));
            }
        }

        void NextInReel(TapeScreen.Making soFar)
        {
            foreach (var old in new[] { Tapes ? Tapes.gameObject : null, View ? View.gameObject : null })
            {
                if (!old) continue;
                old.SetActive(false); // it's gone by the next picture, but this one's drawn before that
                Destroy(old);
            }
            var (found, take) = _reel.Dequeue();
            PutInTape(found);
            Tapes.SavePart(take, soFar, _reelPictures, _reel.Count == 0);
        }

        /// <summary>Opens the street, after asking the server who lives on it. You can start off inside your house.</summary>
        async void GoOutside(bool inside = false)
        {
            if (!inside) _backTo = null;
            if (_home == null)
            {
                if (_waitingEyes) StopWaiting();
                var mine = Builder.Current();
                bool in_ = inside && Homebody.CanLive(mine);
                ReturnToStreet(mine, null, in_);
                if (in_) BeginLiving();
                return;
            }
            Wait(inside ? "Going back in..." : "Finding your street...");
            try
            {
                var plan = await _home.FindStreet();
                // The rest don't depend on each other.
                var (purse, tapes, filmed) = (_home.RefreshPurse(), _home.ListTapes(), _home.FindCased());
                await System.Threading.Tasks.Task.WhenAll(purse, tapes, filmed);
                _tapes = await tapes;
                var cased = await filmed;
                if (!this || !_waitingEyes) return;
                StopWaiting();
                bool living = inside && Homebody.CanLive(_home.House);
                ReturnToStreet(_home.House, plan, living);
                foreach (var lot in Street.Lots)
                    if (cased.TryGetValue(Street.NumberOf(lot), out var things)) lot.Filmed.UnionWith(things);
                if (living) BeginLiving();
            }
            catch (System.Exception e)
            {
                StopShort(e, () => GoOutside(inside));
            }
        }

        void Wait(string forWhat)
        {
            _waitingFor = forWhat;
            _retry = null;
            if (_waitingEyes) return;
            _quietTill = _kept ? Time.unscaledTime + 1 : 0;
            _waitingEyes = new GameObject("Waiting");
            var eyes = _waitingEyes.AddComponent<Camera>();
            eyes.clearFlags = CameraClearFlags.SolidColor;
            eyes.backgroundColor = new Color(0.03f, 0.035f, 0.055f);
            eyes.cullingMask = 0;
            _waitingEyes.AddComponent<AudioListener>();
        }

        /// <summary>What was being waited for isn't coming. Whatever went wrong, there have to be buttons, or the only way out is to quit.</summary>
        void StopShort(System.Exception e, System.Action again)
        {
            if (!IsOnlineTrouble(e)) Debug.LogException(e);
            if (!this || !_waitingEyes) return;
            _waitingFor = Explain(e);
            _retry = again;
        }

        /// <summary>How long it takes to come up out of the dark, wherever you've just been put.</summary>
        const float CurtainTakes = 0.35f;
        float _curtain; // 1 is black

        void DrawCurtain(float w)
        {
            if (_curtain > 0) Gui.Fill(new Rect(0, 0, w, 720), new Color(0, 0, 0, Mathf.SmoothStep(0, 1, _curtain)));
        }

        void StopWaiting()
        {
            _curtain = 1;
            if (_home?.Lost != null) (_afterWaiting, _home.Lost) = (_home.Lost, null);
            if (_afterWaiting != null) Notify(_afterWaiting, Tone.Bad);
            _afterWaiting = null;
            DestroyImmediate(_waitingEyes);
            _waitingEyes = null;
            _retry = null;
        }

        void GoOffline()
        {
            _home?.Dispose();
            _home = null;
            _tapes = new List<OnlineHouse.Taped>(); // the server has them
            PictureFrame.Source = null;
            _who = null;
            ForgetStreet(); // it was the server's
            StopWaiting();
            GoOutside();
        }

        // The street, while you're building or at the tapes. Street's null then, the same as if there wasn't one. (docs/plan-seamless.md, step 5)
        Neighborhood _kept;
        Passersby _keptPassersby;
        bool _keptWhole; // whether it had the houses whole, for an operator
        float _quietTill; // nothing's said about waiting for a street that's only being caught up

        void ForgetStreet()
        {
            if (_kept) Destroy(_kept.gameObject);
            (_kept, _keptPassersby) = (null, null);
        }

        /// <summary>False if there isn't one, or it's not the same street any more.</summary>
        bool ReopenStreet(HouseLayout mine, OnlineHouse.StreetPlan plan, bool goingIn)
        {
            if (!_kept) return false;
            _kept.Show();
            if (!_kept.CatchUp(mine, plan, goingIn, _home != null && _home.SeesAll != _keptWhole))
            {
                _kept.gameObject.SetActive(false); // Destroy waits for the end of the frame, and there's another going up
                ForgetStreet();
                return false;
            }
            (Street, Passersby, _kept, _keptPassersby) = (_kept, _keptPassersby, null, null);
            return true;
        }

        void OpenStreet(HouseLayout mine, OnlineHouse.StreetPlan plan = null) => ReturnToStreet(mine, plan, false);

        /// <summary>Out on the street, the one that was there before if it can be. GoingIn is when they'll be put inside their house right after.</summary>
        void ReturnToStreet(HouseLayout mine, OnlineHouse.StreetPlan plan, bool goingIn)
        {
            if (!ReopenStreet(mine, plan, goingIn)) BuildStreet(mine, plan);
            // Out of your own shop is outside your shop, with the van where you left it. (Issue 71)
            StreetPlayer.Pose? at = null;
            if (_fromShop is { } shop && plan != null && Street.Lots.FirstOrDefault(l => Street.NumberOf(l) == shop.lot && l.IsMyShop) is { } mineToo)
                (at, _parked) = (new StreetPlayer.Pose { At = mineToo.Doorstep, Yaw = mineToo.Yaw + 180 }, shop.van);
            _fromShop = null;
            GoWalking(null, at);
        }

        void BuildStreet(HouseLayout mine, OnlineHouse.StreetPlan plan)
        {
            Street = Neighborhood.Open(mine, plan);
            Street.Stays = true;
            Passersby = _home == null ? null : Passersby.Open(Street, _home); // it goes when the street does
            if (_home != null) Street.Murals = Murals.Open(Street, _home);
            Street.Balls = BallCourts.Open(Street, _home);
            Street.Cans.Home = _home;
            if (Passersby) Passersby.Busted = () =>
            {
                Sounds.PlayFlat("handcuffs");
                Jolt.Flash(new Color(0.1f, 0.2f, 0.9f, 0.3f));
                CountMoney(); // which says what it cost them
            };
            if (Passersby) Passersby.Chased = HearChase;
            if (Passersby) (Passersby.VanPut, Passersby.Emoted) = (PutVan, (what, at) => { if (View && View.RivalAt(at) is { } body) body.Emote(what); });
            // The lot you're in, or the one whose police are still on their way after you, are already shown here. (Issue 34, step 4)
            if (_home != null) SharedPolice.For(Street).ShownElsewhere = lot => lot == _robbing && (!_shopping || _job != null) || lot.View && lot.View.GetComponentInChildren<PoliceCar>();
        }

        /// <summary>How it's going with the police who came after your van. (docs/plan-cops.md)</summary>
        void HearChase(string how)
        {
            switch (how)
            {
                case "on":
                    Notify("Lose them.", Tone.Bad);
                    break;
                case "lost":
                    Notify("You lost them.", Tone.Good);
                    Score.Sting("music_sirens_gone");
                    break;
                case "van":
                    Notify("They've got your van.", Tone.Bad);
                    CountMoney();
                    break;
                case "busted":
                    if (Walker) Walker.DragOut();
                    Sounds.PlayFlat("handcuffs", 1.4f);
                    Sounds.PlayFlat("busted");
                    Score.Sting("music_busted");
                    Jolt.Flash(new Color(0.1f, 0.2f, 0.9f, 0.3f));
                    CountMoney(); // which says what it cost them
                    break;
            }
        }

        /// <summary>It ends with no fade and no screen: they drive on, or it's off to the jail. The first night keeps its own. (docs/plan-seamless.md, step 4)</summary>
        bool GoesOn => _robbing != null && !OnFirstJob && (BreakIn.WalkedOff || DrivesOn || BreakIn.Me.DrivesAway && (BreakIn.Outcome == Outcome.Escaped || GoesDowntown));

        /// <summary>The cuffs are on, and there's a cell waiting.</summary>
        bool GoesDowntown => BreakIn.Outcome == Outcome.Busted && _job is { WasCut: false } && Passersby;

        /// <summary>The van outside the job, or null where nobody drives away.</summary>
        VanOnJob _jobVan;

        /// <summary>They drove off with the police right there, and it's not over. Only the server can send anybody after them, and only after whoever has the van.</summary>
        bool DrivesOn => BreakIn.Pursued && _home != null && !OnFirstJob && _robbing != null && !(Passersby && Passersby.Leader != null);

        /// <summary>Out on the street: in the van outside a house, or on foot, at your own door if nowhere else.</summary>
        void GoWalking(Neighborhood.Lot drivingFrom, StreetPlayer.Pose? at = null) => GoOut(drivingFrom, at, null);

        /// <summary>The same, or already in a van that's on its way, in one of its seats.</summary>
        void GoOut(Neighborhood.Lot drivingFrom, StreetPlayer.Pose? at, int? inSeat)
        {
            StreetPlayer.Pose? van = null;
            if (drivingFrom == null && _parked is { } left) van = left;
            _parked = null;
            Walker = StreetPlayer.Open(Yourself, Street, drivingFrom, at, van, inSeat);
            if (Passersby) Passersby.You = Walker;
            Walker.Home = _home;
            Walker.Tell = text => Notify(text);
            Walker.WalkedAway = () => (_crossing, _bringing) = (_crossing + 1, null); // whatever was waiting on that door gives up
            Walker.Freed = CountMoney; // which says what it cost them
            if (!_album) _album = gameObject.AddComponent<PhotoAlbum>();
            Walker.Album = _album;
            TellNews();
            _ended = -1;
            _help = at == null ? Settings.Get("told.street") == "yes" ? 4 : 14 : 0; // once you've robbed somewhere, a reminder is enough
            SetPaused(false);
        }

        /// <summary>From outside, only the outside of a neighbor's house is known. The rest comes once you're robbing it.</summary>
        async System.Threading.Tasks.Task BeginRobbing(Neighborhood.Lot lot)
        {
            var (walker, at) = (Walker, _crossing);
            if (walker.WalkingIn && lot.House.Business?.IsOpenAt(Hour) == true)
            {
                if (_home != null) await GoInShop(lot);
                else await BeginShopping(lot);
                return;
            }
            _outside = lot.House;
            Vector3? asked = null;
            string id = _resident = null;
            // On foot, it starts right where they're standing.
            var stand = walker.Standing;
            StreetPlayer.Pose? from = new StreetPlayer.Pose { At = lot.FromStreet(stand.At), Yaw = Mathf.Repeat(stand.Yaw - lot.Yaw, 360) };
            int bought = _home == null ? lot.Casing.Seconds(lot.Filmed) : 0;
            _cased = bought > 0;
            if (_home != null)
            {
                _askingToRob = true;
                walker.Commit();
                try
                {
                    float sent = Time.realtimeSinceStartup;
                    var job = await _home.Rob(Street.NumberOf(lot), walker.Knocking == lot, walker.WalkingIn, (from.Value.At, from.Value.Yaw));
                    if (Moved(at)) return;
                    id = job.id;
                    float told = Time.realtimeSinceStartup;
                    // If the house changes out there while this is going up, that one takes its place. This is the one they're robbing, so it goes up again.
                    do
                    {
                        while (!await Street.GetReady(lot, job.house))
                            if (Moved(at)) return;
                        TimeDoor("a job", sent, told, Time.realtimeSinceStartup);
                        if (!await Opens(walker, at)) return;
                    }
                    while (!Street.GoIn(lot, job.house));
                    // Wherever they've got to by now, unless it's an older server, which starts everybody at the curb.
                    asked = from.Value.At;
                    from = job.placed ? new StreetPlayer.Pose { At = lot.FromStreet(walker.Feet) } : (StreetPlayer.Pose?)null;
                    lot.Job.StartHour = job.hour;
                    HearJob(lot, job.tools, job.cased, job.resident, job.perSide, job.disarmed);
                    if (job.company != null) lot.Job.GoUndercover(job.company);
                    HearScene(lot, job.scene, job.time);
                }
                catch (System.Exception e) when (IsOnlineTrouble(e))
                {
                    if (Moved(at)) return;
                    Notify(Explain(e), Tone.Bad);
                    walker.NeverMind();
                    return;
                }
                finally
                {
                    _askingToRob = false;
                }
            }
            else
            {
                _askingToRob = true;
                bool opens = await Opens(walker, at);
                _askingToRob = false;
                if (!opens) return;
                from = new StreetPlayer.Pose { At = lot.FromStreet(walker.Feet) };
                _perSide = Street.Life.Patrols.PerSide;
                Street.FinishSwap(lot); // straight back to the one you've just left
                if (walker.WalkingIn && lot.House.Business?.IsOpenAt(Hour) == true)
                {
                    lot.House.WalkIn();
                    Street.Rebuild(lot);
                }
            }
            if (id == null) lot.Job.PoliceTake = Police.Response(Street.NumberOf(lot), Random.value) + bought;
            BeginRobbery(lot, id, from, asked);
        }

        /// <summary>What goes with being in somewhere the server's running.</summary>
        void HearJob(Neighborhood.Lot lot, string tools, bool cased, string resident, int perSide, bool disarmed)
        {
            Toolbelt.Read(tools, lot.Job.Tools);
            lot.Job.Me.ToolRoom = _home.Purse.ToolRoom;
            (_cased, _resident) = (cased, resident);
            _perSide = Mathf.Clamp(perSide, 1, 2000); // patrols walk the whole street, and somebody else's server could say anything
            lot.Job.Disarmed = disarmed;
        }

        /// <summary>How the last burglar left it, or how it is right now if somebody's in there. (Issue 34)</summary>
        void HearScene(Neighborhood.Lot lot, string scene, float time)
        {
            Leftovers.Read(lot.Job, scene);
            lot.View.ShowAfresh(lot.Job.States); // so nothing that was broken before they came breaks in front of them
            if (time > 0) lot.Job.SyncClock(time); // you came in partway through somebody else's
        }

        /// <summary>
        /// In the door of a shop that's open, or your own. There's only the one of it, so whoever else is in there is in there with you:
        /// other customers, somebody robbing it, and the police. You're a customer till you do something about it. As a guest, it's a
        /// crewmate's house that somebody's broken into while you were in it. False if it couldn't be done. (docs/plan-seamless.md, step 1)
        /// </summary>
        async System.Threading.Tasks.Task<bool> GoInShop(Neighborhood.Lot lot, bool mine = false, bool guest = false)
        {
            var (walker, you, at, before) = (Walker, Player, _crossing, guest ? _outside : lot.House);
            bool Still() => !Moved(at);
            var stand = guest ? InStreet(you) : walker.Standing;
            var van = guest ? _parked ?? default : walker.Parked;
            var from = guest ? new StreetPlayer.Pose { At = you.Spot.ToUnity(), Yaw = you.Frame.HouseYaw(you.Yaw) } : new StreetPlayer.Pose { At = lot.FromStreet(stand.At), Yaw = Mathf.Repeat(stand.Yaw - lot.Yaw, 360) };
            Vector3? asked = null;
            string id;
            OnlineHouse.Coming customer;
            _askingToRob = true;
            try
            {
                float sent = Time.realtimeSinceStartup;
                var job = await _home.Rob(Street.NumberOf(lot), false, !guest, (from.At, from.Yaw), guest);
                float told = Time.realtimeSinceStartup;
                if (!guest && job.customer == null) walker.Commit(); // they've shut, so it's a job
                bool ready = false;
                while (Still() && !ready)
                {
                    if (!await Street.GetReady(lot, job.house)) continue;
                    TimeDoor("a shop", sent, told, Time.realtimeSinceStartup);
                    ready = Still() && (guest || await Opens(walker, at)) && Street.GoIn(lot, job.house);
                    if (!guest && walker && walker.Wants == StreetPlayer.Wish.None) break;
                }
                if (!Still() || !ready)
                {
                    if (this && Street) Street.NeverMind(lot, job.house);
                    if (!guest) await _home.NeverWentIn(job.id);
                    return false;
                }
                if (!guest) (asked, from.At) = (from.At, lot.FromStreet(walker.Feet));
                (id, customer) = (job.id, job.customer);
                lot.Job.StartHour = job.hour;
                HearJob(lot, job.tools, job.cased, job.resident, job.perSide, job.disarmed);
                HearScene(lot, job.scene, job.time);
                if (!job.placed) (from.At, asked) = (job.house.Start.ToUnity(), null);
            }
            catch (System.Exception e) when (IsOnlineTrouble(e))
            {
                if (!Still()) return false;
                if (!guest && !mine)
                {
                    Notify(Explain(e), Tone.Bad);
                    walker.NeverMind();
                }
                return false;
            }
            finally
            {
                _askingToRob = false;
            }
            if (guest) LeaveQuietly();
            _outside = before;
            // They shut while you had your hand on the door, so that was breaking in.
            (_shopping, _shopIn) = (customer != null, guest);
            if (customer != null)
            {
                lot.Job.ComeAsCustomer(customer.Barred, customer.Key, customer.OnFoot);
                lot.Job.ToldFull = customer.Full;
            }
            BeginRobbery(lot, id, from, asked);
            if (customer != null) LookAround(van);
            return true;
        }

        /// <summary>Your van's still wherever you left it while you're in there, and everybody else can see you through the glass.</summary>
        void LookAround(StreetPlayer.Pose van)
        {
            (_parked, _help) = (van, 0);
            Street.ParkVan(van);
            if (Passersby) (Passersby.Shopper, Passersby.ShopperVan) = (Player, van);
            Physics.SyncTransforms();
            _lastAt = Player.transform.position;
        }

        /// <summary>Where you are in a house, in the street's terms.</summary>
        StreetPlayer.Pose InStreet(RobberPlayer you) => new StreetPlayer.Pose { At = Street.transform.InverseTransformPoint(you.transform.position), Yaw = you.Yaw - Street.Turn, Pitch = you.Pitch };

        /// <summary>From visiting a crewmate to being in there with a burglar, or back again. Nothing's said to the server, which knows.</summary>
        void LeaveQuietly()
        {
            if (_guest) Destroy(_guest.gameObject);
            _guest = null;
            if (Passersby) Passersby.Guest = null;
            StopFollowing();
            if (Surveillance) Destroy(Surveillance.gameObject);
        }

        bool _changing; // between visiting and being in a break-in, while the house goes up

        /// <summary>Somebody's broken into the crewmate's house you're in, and you're still in it. (docs/plan-seamless.md, step 1)</summary>
        async void StayInIt()
        {
            var lot = _robbing;
            _changing = true;
            await GoInShop(lot, guest: true);
            (_changing, _stayAgain) = (false, Time.time + 2); // or it'll be tried again
        }

        float _stayAgain;

        /// <summary>It's over, and you're still round at theirs.</summary>
        async void VisitAgain()
        {
            var (lot, at) = (_robbing, _crossing);
            _changing = true;
            bool back = false;
            try
            {
                await _job.LeaveNow();
                if (!Moved(at)) back = await BeginVisiting(lot, stay: true);
            }
            finally
            {
                _changing = false;
            }
            if (!back && !Moved(at) && _shopping) EndShopping(new StreetPlayer.Pose { At = lot.Doorstep, Yaw = lot.Yaw });
        }

        /// <summary>You came in to shop, and you're robbing the place now. From here on it's a job like any other, from where you're standing.</summary>
        void NowRobbing()
        {
            _shopping = false;
            if (_counter)
            {
                Destroy(_counter.gameObject);
                _counter = null;
                Player.enabled = true;
                SetPaused(false);
            }
            if (Passersby) Passersby.Shopper = null;
            if (!BreakIn.Me.OnFoot)
            {
                // It's right where they left it, if that's outside. Otherwise the server's put it where a van goes on a job, too.
                if (BreakIn.Me.DrivesAway && _parked is { } left && BreakIn.CanStay(View.Frame.InHouse(Street.transform.TransformPoint(left.At)), Mathf.Repeat(View.Frame.HouseYaw(left.Yaw + Street.Turn), 360)) is { } stays) BreakIn.HearVanAt(stays);
                _parked = null;
                ParkVan();
                _jobVan?.Show();
            }
            ArmPlayer();
        }

        /// <summary>Outside the house you're robbing, with its doors open, and nowhere else.</summary>
        void ParkVan()
        {
            if (Street && Street.Van) Street.Van.PutAway();
            View.ParkVan(Passersby && Passersby.Leader is { } leader && !string.IsNullOrEmpty(leader.van) ? leader.van : Skins.YourVan); // the crew's is the leader's
        }

        /// <summary>What you can only do on a job.</summary>
        void ArmPlayer()
        {
            if (Street && Street.Murals && (_robbing != null && !_shopping || BreakIn.Living)) (Player.Paint, Player.PaintOn) = (Street.Murals.Can, _robbing);
            Player.StreetLife = _robbing != null && !_shopping && _home != null && Street ? Street.Life : null;
            Player.CanWalkOff = _robbing != null && !_shopping && !OnFirstJob && !BreakIn.Living && !BreakIn.Proving; // a real job, not a visit (Step 4)
        }

        /// <summary>Says what's happened to your money, under anything else there is to say.</summary>
        void TellNews()
        {
            if (string.IsNullOrEmpty(_home?.News) || _home.News == _told) return;
            _told = _home.News;
            // The server runs its news together, a few spaces apart. One to a line, so it never runs off the screen.
            string news = string.Join("\n", _told.Split(new[] { "    " }, System.StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()));
            Notify(_noticeLeft > 0 ? _notice + "\n" + news : news);
            _noticeLeft = 9;
        }

        string _told;
        int _wereOutside;

        /// <summary>The server's moved your van: home when you join a crew, or to where the crew's is when you start leading it.</summary>
        void PutVan(StreetPlayer.Pose to, bool crews)
        {
            if (_jobVan != null && (crews || BreakIn.Me.Seat == 0)) return; // you're at the wheel of it, and the job knows where it is
            if (Walker) Walker.PutVan(to, crews);
            else _parked = to;
            if (!Walker && Street && Street.Van && Street.Van.gameObject.activeSelf) Street.ParkVan(to);
            if (_atHome) _atHome.PutVan(to);
            if (_guest) _guest.PutVan(to);
        }

        int _leash;

        /// <summary>The leader's driven off with the van, and the rest of the crew's still on a job. (Crews)</summary>
        void DrawLeash(float w)
        {
            int left = Passersby ? Passersby.Leash : 0;
            if (left < 0 && _leash >= 0)
            {
                Notify("The job's off. Nobody gets anything.", Tone.Bad);
                Sounds.PlayFlat("job_off");
            }
            if (left > 0 && _leash != left) Sounds.PlayFlat(_leash <= 0 ? "left_behind" : "left_behind_tick");
            _leash = left;
            if (left <= 0) return;
            Gui.Text(new Rect(0, 176, w, 40), Passersby.Leader == null ? "Go back for your crew" : $"{Passersby.Leader.name}'s leaving without you", 30, Gui.Bad, TextAnchor.MiddleCenter, true);
            Gui.Text(new Rect(0, 214, w, 36), $"{left}", 28, Gui.Ink, TextAnchor.MiddleCenter, true);
        }

        int _paid;

        /// <summary>After a robbery, or when a crewmate's unloaded the van, finds out what it made you or cost you.</summary>
        async void CountMoney()
        {
            if (_home == null) return;
            try
            {
                _told = null;
                await _home.RefreshPurse();
                if (this && (Walker || _atHome)) TellNews();
            }
            catch (System.Exception e) when (IsOnlineTrouble(e))
            {
                // It'll still be there next time.
            }
        }

        bool _askingToRob, _onScreen;
        readonly CrewHud _crew = new CrewHud();
        readonly CrewFinder _finder = new CrewFinder();
        readonly TalkWheel _talk = new TalkWheel();

        /// <summary>Out and about, at home, or on a job, with nothing else on the screen.</summary>
        bool SeesCompass => SeesInvites && !Tapes && !Builder && (Walker ? !Walker.Aiming && !Walker.Flying : Player && !BreakIn.Over) && !(_album && _album.Open);

        /// <summary>The same, but not while proving your own house, which nobody else is in on.</summary>
        bool SeesCrew => SeesCompass && (Walker || _atHome || _guest || !BreakIn.Proving);

        /// <summary>The wheel's there to be used. It needs somebody who could hear it, so not offline.</summary>
        bool CanTalk => SeesCrew && !SelfView.IsEmoting && !PhoneBook.IsUp && _home != null && Passersby && Controls == null && Cursor.lockState == CursorLockMode.Locked;
        Camera CrewEyes => Walker ? Walker.Eyes : Player ? Player.Eyes : null;

        /// <summary>Your van, or the leader's when you're in somebody's crew. Null while you're in it, or if nobody's said where it is.</summary>
        Vector3? WhereVan()
        {
            if (!Street || Walker && (Walker.Driving || Walker.Riding)) return null;
            var leader = Passersby ? Passersby.Leader : null;
            if (_robbing != null && Player && View && !BreakIn.Me.OnFoot && !(_shopping && _job != null))
            {
                if (BreakIn.Me.Seat >= 0) return null;
                if (leader == null || !BreakIn.IsAway(BreakIn.VanOf(BreakIn.Me))) 
                {
                    var here = _jobVan != null ? _jobVan.Drawn : View.Van;
                    return here ? here.position : (Vector3?)null;
                }
            }
            if (leader != null)
                return Passersby.CrewVan is { } theirs && theirs ? theirs.position : string.IsNullOrEmpty(leader.how) ? (Vector3?)null : Street.transform.TransformPoint(Neighborhood.OnStreet(leader.vanX, 0, leader.vanZ));
            return Street.Van && Street.Van.gameObject.activeSelf ? Street.Van.transform.position : (Vector3?)null;
        }

        /// <summary>How far down the top of the screen has to start, to be under the compass.</summary>
        float UnderCompass => Street && CrewEyes && SeesCompass ? CrewFinder.Under : 0;

        /// <summary>An invite reaches you wherever you are, as long as nothing else has the screen: out, at home, on a job, building, or at your tapes.</summary>
        bool SeesInvites => !_paused && !_waitingEyes && !_settings && !_report && !_bug && !_outfits && !_wall && !_start && !UpClose && !Lookout && !(Walker && Walker.HasScreen) && !(Builder && Builder.HasScreen);
        Tips _tips;
        FirstPick _pick; // null unless he's got a first house for them

        /// <summary>Good news is green, trouble red, and anything else just said.</summary>
        enum Tone { Info, Good, Bad }

        Tone _tone;

        void Notify(string notice, Tone tone = Tone.Info)
        {
            (_notice, _tone) = (notice, tone);
            _noticeLeft = 5;
        }

        /// <summary>A box near the top, in the color of the news. It fades for its last half second.</summary>
        void DrawNotice(float w)
        {
            var lines = _notice.Split('\n');
            float wide = Mathf.Min(w - 80, lines.Max(l => Gui.Measure(l, 19, true).x) + 48), high = lines.Length * 26 + 22;
            var box = new Rect((w - wide) / 2, 86, wide, high);
            float fade = Mathf.Clamp01(_noticeLeft / 0.5f);
            var color = _tone == Tone.Good ? Gui.Palette.Green : _tone == Tone.Bad ? Gui.Palette.Red : Gui.Palette.Ink;
            var face = Gui.Palette.Panel;
            (color.a, face.a) = (color.a * fade, 0.95f * fade);
            if (fade >= 1) Gui.Shadow(box);
            Gui.Bevel(box, face);
            Gui.Fill(new Rect(box.x, box.y, 6, box.height), color); // a stripe of it down the side
            Gui.Text(new Rect(box.x + 14, box.y, box.width - 20, box.height), _notice, 19, color, TextAnchor.MiddleCenter, true);
        }

        // Walking into a shop that's open, to buy something

        bool _shopping, _shopIn;
        StoreCounter _counter;

        /// <summary>In the front door like anybody else, offline, where there's nobody else. (Issue 17, and 27 and 28)</summary>
        async System.Threading.Tasks.Task BeginShopping(Neighborhood.Lot lot)
        {
            var (walker, at, house, before) = (Walker, _crossing, lot.House, lot.House);
            _askingToRob = true;
            bool up = false;
            try
            {
                house.WalkIn();
                up = await Street.GetReady(lot, house, shopping: true); // the street's own stays up in the meantime
                up = up && await Opens(walker, at) && Street.GoIn(lot, house);
            }
            finally
            {
                _askingToRob = false;
            }
            if (Moved(at))
            {
                house.Start = HouseLayout.Curb;
                if (this && Street) Street.NeverMind(lot, house);
                return;
            }
            if (!up)
            {
                house.Start = HouseLayout.Curb;
                walker.NeverMind();
                return;
            }
            var van = walker.Parked;
            _outside = before;
            (_resident, _cased, _shopping, _shopIn) = (null, false, true, false);
            BeginRobbery(lot, null, new StreetPlayer.Pose { At = lot.FromStreet(Walker.Feet) });
            LookAround(van);
        }

        Company _guest; // while you're in a crewmate's house

        /// <summary>In a crewmate's front door. It's the same as shopping, with nothing for sale: it isn't a job, and nothing in there's yours to take. (Crews)</summary>
        async System.Threading.Tasks.Task<bool> BeginVisiting(Neighborhood.Lot lot, bool stay = false)
        {
            // Staying is once somebody who broke in has gone, and you're still in there.
            var (walker, you, at, before) = (Walker, Player, _crossing, stay ? _outside : lot.House);
            _askingToRob = true;
            bool went = false, up = false;
            Dictionary<string, EntityState> damage = null;
            HouseLayout house = null;
            try
            {
                (house, damage) = await _home.GoVisiting(Street.NumberOf(lot));
                went = true;
                up = !Moved(at) && await Street.GetReady(lot, house, shopping: true);
                up = up && (stay ? !Moved(at) : await Opens(walker, at)) && Street.GoIn(lot, house);
            }
            catch (System.Exception e) when (IsOnlineTrouble(e))
            {
                if (!Moved(at)) Notify(Explain(e), Tone.Bad);
            }
            finally
            {
                _askingToRob = false;
            }
            if (!up || Moved(at))
            {
                if (went) StopVisiting();
                if (went && this && Street) Street.NeverMind(lot, house);
                if (!Moved(at)) walker.NeverMind(); // or it'd be the next door they've got hold of
                return false;
            }
            var (stood, van) = stay ? (InStreet(you), _parked ?? default) : (walker.Standing, walker.Parked);
            float high = stay ? you.transform.position.y : 0;
            if (stay) LeaveQuietly();
            _outside = before;
            (_resident, _cased, _shopping, _shopIn) = (null, false, true, stay);
            var built = (EntityState[])lot.Job.States.Clone();
            lot.Job.WelcomeIn();
            Leftovers.Show(lot.Job, built, damage);
            var here = lot.FromStreet(stood.At);
            if (stay) here.y = high;
            BeginRobbery(lot, null, new StreetPlayer.Pose { At = here });
            (_parked, _help) = (van, 0);
            if (Passersby) Passersby.Shopper = null;
            Street.ParkVan(van);
            _guest = Company.Open(Street, _home, BreakIn, Player, built, Street.transform, van);
            if (Passersby) Passersby.Guest = _guest;
            Physics.SyncTransforms();
            _lastAt = Player.transform.position;
            return true;
        }

        bool _minding, _mindOpened, _toBuild; // in your own shop, whether it's one you opened, and whether you're about to change it
        float _mindNext;

        /// <summary>
        /// In your own shop's front door, with whoever else is in there. It's the same shop everybody else is in, so somebody can rob it with
        /// you standing there. False if it couldn't be put up. (Issue 72, and docs/plan-seamless.md, step 1)
        /// </summary>
        async System.Threading.Tasks.Task<bool> BeginMinding(Neighborhood.Lot lot, bool opened)
        {
            int at = _crossing;
            await _home.MindShop(true, opened);
            await _home.LeaveShop(); // everything else goes by your own house
            if (Moved(at) || !await GoInShop(lot, mine: true)) return false;
            (_minding, _mindOpened, _toBuild, _mindNext, _help) = (true, opened, false, MindEvery, 8);
            return true;
        }

        const float MindEvery = 10; // the server gives it 50 seconds

        /// <summary>You're still there, so it can be built in.</summary>
        async void SayMinding(bool there)
        {
            try
            {
                await _home.MindShop(there, _mindOpened);
            }
            catch (System.Exception e) when (IsOnlineTrouble(e))
            {
                // It'll be said again soon, or it runs out by itself.
            }
        }

        /// <summary>From walking around your shop to changing it.</summary>
        async void BuildShop()
        {
            _toBuild = true;
            Player.enabled = false;
            int at = _crossing;
            var from = (Street.NumberOf(_robbing), _parked ?? default);
            try
            {
                await _home.GoInShop(_mindOpened);
                if (Moved(at) || !_minding) return;
                _fromShop = from;
                GoBuild();
            }
            catch (System.Exception e) when (IsOnlineTrouble(e))
            {
                if (Moved(at) || !_minding) return;
                Notify(Explain(e), Tone.Bad);
                if (!_home.AtShop)
                {
                    _toBuild = false;
                    Player.enabled = true;
                    return;
                }
                _fromShop = from; // it got as far as the plans
                LeaveStreet();
                GoOutside();
            }
        }

        void SayGoodbye()
        {
            Destroy(_guest.gameObject);
            _guest = null;
            if (Passersby) Passersby.Guest = null;
            StopVisiting();
        }

        async void StopVisiting()
        {
            try
            {
                await _home.StopVisiting();
            }
            catch (System.Exception e) when (IsOnlineTrouble(e))
            {
                // They'll be counted out in a moment anyway.
            }
        }

        /// <summary>At the counter, or walking around. True once they're back out of the door.</summary>
        bool RunShopping()
        {
            if (_changing) return true;
            if (_toBuild && _minding) return false;
            if (_job != null)
            {
                // It ended without you: the server's gone, or it put you out.
                if (BreakIn.Over)
                {
                    var here = _robbing;
                    string cut = _job.WasCut ? BreakIn.CauseOfDeath : null;
                    EndShopping(new StreetPlayer.Pose { At = here.Doorstep, Yaw = here.Yaw });
                    if (cut != null) Notify(cut + ", so you're back outside.", Tone.Bad);
                    return true;
                }
                if (_job.JustCalmed())
                {
                    if (_police) Destroy(_police.gameObject);
                    _wasCalled = _clerkKnew = _clerkDialed = false;
                    if (BreakIn.House.Business == null)
                    {
                        VisitAgain();
                        return true;
                    }
                }
                if (!BreakIn.Me.Customer)
                {
                    if (!_job.NowRobbing) return false; // till the server's heard about it
                    NowRobbing();
                    return false;
                }
                if (_counter && !BreakIn.ClerkServes) _counter.Back(); // they've got other things on their mind
            }
            if (_guest && Time.time >= _stayAgain && Passersby && Passersby.Visit?.robbed == true)
            {
                StayInIt();
                return true;
            }
            if (_minding && Keys.Down(Act.Build) && Controls == null)
            {
                BuildShop();
                return false;
            }
            if (_minding && _living.Idle >= IdleLimit)
            {
                _living.Idle = 0;
                var mine = _robbing;
                EndShopping(new StreetPlayer.Pose { At = mine.Doorstep, Yaw = mine.Yaw });
                Notify("You nodded off, so you went out for some air.");
                return true;
            }
            if (_counter)
            {
                if (!_counter.Done) return false;
                Destroy(_counter.gameObject);
                _counter = null;
                Player.enabled = true;
                SetPaused(false);
                return false;
            }
            if (Player.WantsCounter)
            {
                Player.WantsCounter = false;
                if (_home == null) Notify("You're offline. Nobody here will take your money.");
                else
                {
                    _counter = StoreCounter.Open(_home, _house.Business, Street.NumberOf(_robbing));
                    Player.enabled = false;
                    SetPaused(false);
                }
                return false;
            }
            if (_guest && _guest.PutOut is { } why)
            {
                var lot = _robbing;
                EndShopping(new StreetPlayer.Pose { At = lot.Doorstep, Yaw = lot.Yaw });
                Notify(why, Tone.Bad);
                return true;
            }
            var at = Player.transform.position;
            bool inside = _house.IsInside(Player.Spot);
            _shopIn |= inside;
            bool running = Vector3.ProjectOnPlane(at - _lastAt, Vector3.up).magnitude > 3.2f * Time.deltaTime;
            _lastAt = at;
            if (!_house.TryGetFrontDoor(out var door, out _)) return false;
            MindTheDoor(door, running, false);
            if (inside || at.y > 0.5f || !Player.Motor.Grounded) return false;
            if (Vector3.ProjectOnPlane(at - View.Frame.InWorld(door.Center), Vector3.up).magnitude < (_shopIn ? 0.9f : 3.5f)) return false;
            MindTheDoor(door, running, true);
            Sounds.Play("door_close", View.Frame.InWorld(door.Center));
            EndShopping();
            return true;
        }

        void EndShopping(StreetPlayer.Pose? to = null)
        {
            HangUp();
            var lot = _robbing;
            if (_guest) SayGoodbye();
            if (_minding) SayMinding(_minding = false);
            var here = to ?? InStreet(Player);
            var job = _job != null ? BreakIn : null;
            if (_counter)
            {
                Destroy(_counter.gameObject);
                _counter = null;
                SetPaused(false);
            }
            if (Passersby) Passersby.Shopper = null;
            (_shopping, _robbing) = (false, null);
            StopFollowing();
            if (Surveillance) Destroy(Surveillance.gameObject);
            View = null;
            Street.Enter(null);
            lot.House = _outside;
            _outside.Start = HouseLayout.Curb;
            if (job != null) Street.Mark(lot, job); // somebody might have robbed it while you were in there
            Street.SwapBehind(lot);
            if (job != null && job.PoliceAt < float.MaxValue && lot.View) PoliceCar.Follow(job, lot.View.transform);
            bool lit = Player.LightOn;
            GoWalking(null, here);
            Walker.LightOn = lit;
        }

        void BeginRobbery(Neighborhood.Lot lot, string id, StreetPlayer.Pose? from = null, Vector3? asked = null)
        {
            var walked = asked is { } stood && from != null && Walker ? (stood.ToRules(), Walker.Steps) : ((System.Numerics.Vector3, Footsteps)?)null;
            HangUp(); // if they were in there already
            // They could look around while it was getting ready, so which way they're facing is as of now.
            var (looking, light, reaching) = Walker ? (Walker.Standing, Walker.LightOn, Walker.Reaching) : (InStreet(Player), Player.LightOn, false);
            Walker = null;
            if (!_shopping || id != null) Street.Mark(lot, null); // what happened last time is the house they're getting now
            _robbing = lot;
            _parked = null;
            _house = lot.House;
            _help = 14;
            Street.Enter(lot);
            BreakIn = lot.Job;
            BreakIn.StartHour ??= Hour;
            BreakIn.StartedAt = TownTime.AddSeconds(-BreakIn.Time); // it can have been going for hours
            BreakIn.StartShift();
            if (Passersby && Passersby.IsClerkOnPhone(Street.NumberOf(lot))) BreakIn.ClerkWasOnPhone();
            if (!OnFirstJob) BreakIn.PutOnBeat(Street.NumberOf(lot), Street.Life.Patrols); // the same ones, which hear about whatever changes out there
            View = lot.View;
            if (!_shopping)
            {
                ParkVan();
                if (from == null) Sounds.PlayFlat("van_door");
            }
            BeginPlaying(id, from != null);
            BreakIn.Me.DrivesAway = !OnFirstJob && (id == null || _home.DrivesAway);
            if (BreakIn.Me.DrivesAway && id != null && _home.VanAt is { } stays) BreakIn.HearVanAt(stays); // it doesn't hop to the usual spot
            Player.Van = _jobVan = BreakIn.Me.DrivesAway ? new VanOnJob(BreakIn, View, Street, Passersby) : null;
            _jobVan?.Show();
            if (from is { } here) Player.CarryOn(lot.ToStreet(new Vector3(here.At.x, Mathf.Max(0, here.At.y), here.At.z)), looking.Yaw, looking.Pitch, light, reaching, walked);
        }

        /// <summary>Where on the lot they were when they walked off it, in the lot's own terms.</summary>
        StreetPlayer.Pose? _walkedFrom;

        void EndRobbery()
        {
            HangUp();
            var lot = _robbing;
            bool drivesOn = DrivesOn;
            bool cuffed = GoesOn && GoesDowntown; // they stay right where that was, and go from there
            if ((BreakIn.WalkedOff || cuffed) && Player) _walkedFrom = new StreetPlayer.Pose { At = Player.Spot.ToUnity(), Yaw = Player.Frame.HouseYaw(Player.Yaw), Pitch = Player.Pitch };
            if (!BreakIn.WalkedOff && !BreakIn.DroveOff && !cuffed || OnFirstJob) _curtain = 1; // that one has an end screen however it went
            bool lit = BreakIn.WalkedOff && Player && Player.LightOn;
            _shopping = false;
            if (_guest) SayGoodbye();
            if (_minding) SayMinding(_minding = false);
            if (_counter) Destroy(_counter.gameObject);
            bool gotAway = BreakIn.Outcome == Outcome.Escaped;
            if (gotAway && BreakIn.StolenValue > 0)
            {
                if (_pick != null) _home?.Reached("robbed");
                _pick?.End();
                _pick = null;
            }
            lot.Filmed.Clear();
            bool ours = lot.Neighbor == null || lot.Neighbor.IsOurs || lot.House.Business != null; // shops open again sooner, whoever owns them
            bool leftBehind = _job != null && _job.WasLeft, back = _job != null && _job.ComesBack; // dead, and going back in with the crew
            if (_home != null && BreakIn.Outcome == Outcome.Died && !leftBehind && !back) lot.Close(true, ours ? StandIns.ReopensAfter : 0); // cleaning it out doesn't close it any more (Issue 34)
            if (BreakIn.HasDog && BreakIn.IsDogHere) Street.LeaveDog(lot, BreakIn.Dog);
            _robbing = null;
            StopFollowing();
            _jobVan?.End();
            _jobVan = null;
            if (Surveillance) Destroy(Surveillance.gameObject);
            if (View) View.LeaveResident();
            View = null;
            if (_police) _police.LeaveOfficers();
            HushHouse();
            Street.Enter(null);
            lot.House = _outside;
            _outside.Start = HouseLayout.Curb; // in case they walked in
            var job = BreakIn;
            // The street carries on from the break-in: the windows and doors as they left them, and the police wherever they'd got to. (Issue 13)
            if (!job.Proving) Street.Mark(lot, job);
            // Losing the server ends it the same way, but nothing's left in there.
            if (job.Body is { } body && !(_job is { WasCut: true })) _finder.LeaveBody(Street.NumberOf(lot), body, _home);
            Street.Life.HeldUp(job.Lateness);
            Street.SwapBehind(lot, cuffed ? () => Walker && Walker.InCuffs : (System.Func<bool>)null);
            // The police were called, and they don't stop coming because you've gone. (Issue 7)
            // If they're after the van, that's the same car, and the server has it.
            if (job.PoliceAt < float.MaxValue && !job.Proving && lot.View && !drivesOn && !(job.DroveOff && job.Pursued && _home != null)) PoliceCar.Follow(job, lot.View.transform);
            bool rides = Passersby && Passersby.Leader != null; // whoever isn't leading a crew has no van here, so they're left standing by the crew's
            // Somebody who walked to the shop they robbed has their van wherever they left it.
            bool farVan = job.Me.OnFoot && _parked != null;
            var van = farVan ? _parked.Value : new StreetPlayer.Pose { At = lot.ToStreet(job.VanOf(job.Me).At.ToUnity()), Yaw = lot.Yaw + job.VanOf(job.Me).Yaw };
            if (job.DroveOff) GoOut(null, null, job.Me.Seat); // still in it, and still going
            else if (back && !rides)
            {
                // The leader, whose van it is, and it hasn't gone anywhere.
                _parked = van;
                GoWalking(null, new StreetPlayer.Pose { At = lot.ToStreet(HouseLayout.Curb.ToUnity()), Yaw = lot.Yaw + 180 });
            }
            else if (rides && (job.WalkedOff || gotAway || leftBehind || back))
            {
                var stand = job.WalkedOff && _walkedFrom is { } left ? left : new StreetPlayer.Pose { At = HouseLayout.Curb.ToUnity(), Yaw = 180 };
                GoWalking(null, new StreetPlayer.Pose { At = lot.ToStreet(stand.At), Yaw = lot.Yaw + stand.Yaw, Pitch = stand.Pitch });
            }
            else if (job.WalkedOff && _walkedFrom is { } foot)
            {
                // On foot, where they stepped off the lot, and the van's still parked outside it. (Issue 34, step 4)
                _parked = van;
                GoWalking(null, new StreetPlayer.Pose { At = lot.ToStreet(foot.At), Yaw = lot.Yaw + foot.Yaw, Pitch = foot.Pitch });
            }
            else
            {
                // A leader who's been arrested leaves the van for the crew that's still in there.
                if (farVan) _parked = van;
                if (job.Outcome == Outcome.Busted && !rides && Passersby && Passersby.Mates != null && Passersby.Mates.Any(m => m.job == Street.NumberOf(lot) + 1)) _parked = van;
                if (cuffed && !rides) _parked = van; // it's still outside, until the server's had it brought to the jail
                if (cuffed && _walkedFrom is { } there) GoWalking(null, new StreetPlayer.Pose { At = lot.ToStreet(there.At), Yaw = lot.Yaw + there.Yaw, Pitch = there.Pitch });
                else GoWalking(gotAway && !farVan ? lot : null);
            }
            _walkedFrom = null;
            Walker.LightOn = lit;
            // Whoever's crew is still in there keeps the van, and going back in for your things isn't the end of it.
            if (job.Outcome == Outcome.Died && !job.Proving && _home != null && !rides && !leftBehind && !back && _job is not { WasCut: true }) _tips?.Died();
            if (job.Outcome == Outcome.Busted && _home != null && Passersby && _job is not { WasCut: true }) Walker.AwaitCell(cuffed); // straight from the cuffs to the car
            CountMoney();
        }

        readonly List<Vector3> _standing = new List<Vector3>(); // in the grass

        void SetSky()
        {
            float hour = Hour;
            var eyes = Lookout ? Lookout.Eyes : Walker ? Walker.Eyes : Player.Eyes;
            bool dark = Sky.IsDark(hour);
            float fall = FixedRain ?? Weather.FallAt(TownTime);
            bool snows = Season.IsSnowy(TownTime);
            Sky.Set(hour, _moon, eyes, Street.Turn, fall);
            if (!_rain) _rain = Rain.Make(transform);
            _rain.Run(eyes.transform.position, snows ? 0 : fall, snows ? 0 : FixedRain ?? Weather.WetAt(TownTime), Sky.Light(hour), snows ? fall : 0);
            Winter.LookFrom(eyes.transform.position);
            Street.Blinds.Moon = _moon;
            Street.Traffic.Run(Walker, Time.deltaTime);
            Street.Crews.Run(TownTime, Walker, Time.deltaTime);
            Street.Life.PeopleAhead = _streetAhead;
            Street.Life.Run(TownTime, _robbing != null && (!_shopping || _job != null) ? BreakIn : null, dark, Time.deltaTime);
            _standing.Clear();
            if (Walker && !Walker.InVan) _standing.Add(Walker.Feet);
            else if (Player) _standing.Add(Player.transform.position);
            if (Passersby) Passersby.AddFeet(_standing);
            Street.Meadow.Run(eyes, _standing);
            if (Walker && Walker.InVan) _standing.Add(Walker.VanAt); // it flattens no grass, but he sees it coming
            Street.Prowling.Run(TownTime, eyes.transform.position, _standing, Time.deltaTime);
            Street.Wildlife.Run(eyes, Walker, hour, snows ? 0 : fall, Time.deltaTime);
            HousePet.LookFrom(eyes.transform.position, _robbing != null && !BreakIn.Living, dark, TownTime);
            if (Street.Murals) Street.Murals.Eyes = eyes;
            Street.KeepNear(eyes.transform.position);
            Street.Guess(_home != null && Walker && !Walker.InVan && !Walker.InUnit && !Walker.LockedUp ? Walker.Feet : (Vector3?)null); // offline, the whole house is up already
            Street.Look(eyes.transform.position, dark);
            Street.StaffShops(hour, TownClock.DayAt(TownTime), eyes.transform.position, Time.deltaTime, Lives.Clock(TownTime + _streetAhead));
            if (Passersby) Passersby.Dark = dark;
            if (Walker) (Walker.Dark, Walker.Hour) = (dark, hour);
            else if (Player) Player.Dark = dark;
        }

        /// <summary>Building, and anything else that isn't out on the street, is always dry.</summary>
        void StayDry()
        {
            if (_rain) _rain.Stop();
        }

        /// <summary>Building happens in plain daylight, and robbing at night.</summary>
        void SetDaylight(bool day)
        {
            RenderSettings.fog = !day;
            RenderSettings.fogColor = new Color(0.02f, 0.03f, 0.06f);
            RenderSettings.fogStartDistance = 16;
            RenderSettings.fogEndDistance = 48;
            _moon.transform.rotation = Quaternion.Euler(48, 35, 0);
            RenderSettings.ambientLight = day ? new Color(0.5f, 0.52f, 0.56f) : new Color(0.13f, 0.15f, 0.2f);
            _moon.color = day ? new Color(1f, 0.96f, 0.88f) : new Color(0.55f, 0.65f, 0.9f);
            _moon.intensity = day ? 1.1f : 0.35f;
        }

        void SetMood()
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.skybox = null;
            RenderSettings.reflectionIntensity = 0.2f;
            RenderSettings.fogMode = FogMode.Linear;
            _moon = new GameObject("Moon").AddComponent<Light>();
            _moon.transform.SetParent(transform);
            _moon.type = LightType.Directional;
            _moon.shadows = LightShadows.Soft;
            SetDaylight(false);
        }

        void BeginBreakIn(bool proving, string id = null)
        {
            BreakIn = new BreakIn(_house, proving) { PoliceTake = proving ? (float?)null : Police.Response(0, Random.value) };
            _cased = false;
            View = HouseView.Build(BreakIn, burglar: Skins.OnJob);
            BeginPlaying(id);
        }

        void StopFollowing()
        {
            _job?.Dispose();
            _job = null;
        }

        /// <summary>Puts the burglar outside the house that's been set up. With an id, the server follows along.</summary>
        void BeginPlaying(string id = null, bool walksIn = false)
        {
            // Nothing carried over on screen from the last one.
            foreach (var p in new[] { _usePrompt, _otherPrompt, _toolPrompt }) p.Clear();
            (_hold, _holdFlash, _take, _takeBumped, _counted, _gained) = (0, -1, 0, -10, 0, 0);
            Jolt.Clear();
            if (id == null && !BreakIn.Proving) Toolbelt.Read("brick 3,saw 1,wire_cutters 2,plank 1,lock_picks 1,doorstop 1,gas_mask 1,drugged_steak 1", BreakIn.Tools); // on the house, when nobody's counting
            _before = (EntityState[])BreakIn.States.Clone();
            // Dressed before they're first shown: a body is built once, in whatever it was given then. Clerks were coming out as burglars.
            if (_robbing != null) View.OtherSkin = _robbing.House.Business is Business staffed ? staffed.ClerkOn(Street.NumberOf(_robbing)) : Outfits.AtHome(_resident, Street.NumberOf(_robbing));
            View.Show(_before);
            View.Robber.gameObject.SetActive(false);
            Player = RobberPlayer.Create(Yourself, BreakIn, View.Frame, BreakIn.Living || BreakIn.Proving || BreakIn.Me.Customer ? Skins.AtHome : BreakIn.Company != null ? Outfits.Uniform(Skins.OnJob, BreakIn.Company) : Skins.OnJob, walksIn);
            if (Controls != null) Player.Controls = Controls;
            ArmPlayer();
            View.PocketsTo = Player.Eyes.transform;
            _rivals.Clear();
            (View.Cans, View.OnPhones) = (BreakIn.Cans, BreakIn.OnPhones);
            View.Wearing = BreakIn.Wearing; // rivals in their own clothes (Issue 34 gaps)
            if (id == null && !BreakIn.Living) Surveillance = Surveillance.Watch(BreakIn);
            else if (id != null)
            {
                _job = _home.Follow(id, BreakIn);
                _job.PutBack += at => Player.PutBack(View.Frame.InWorld(at.ToRules()));
                BreakIn.PutBack = at => Player.PutBack(View.Frame.InWorld(at));
                _job.Revealed += loot => View.Refit(BreakIn.Id(EntityKind.Loot, loot), BreakIn);
            }
            _buzz = BreakIn.House.ElectricFloors.Select(f => Sounds.Loop("electric_hum", View.transform, f.Center.ToUnity())).ToArray();
            _struggle = Sounds.Loop("struggle", View.transform, Vector3.zero);
            (_wasHeld, _otherWasDown, _gaspAt) = (false, false, 0);
            _ended = -1;
            _heard = BreakIn.States.Select(s => s.State).ToArray();
            _logged = BreakIn.Log.Count();
            _nextBeep = 0;
            _wasCalled = _wasSpotted = _clerkKnew = _clerkDialed = false;
            (_clerkSaid, _clerkTalksTill) = (null, 0);
            (_seenOther, _otherStride, _spottedFor) = (new EntityState { State = (int)RobberFlags.Absent }, 0, 0);
            SetPaused(false);
        }

        /// <summary>The alarm panel counting down, and then the police.</summary>
        void RunAlarm()
        {
            // Through the open front door: the tape across it comes down here too, as it does for everybody else. (Issue 34 gaps)
            if (View && Player && BreakIn.Doors.FindIndex(d => d.Kind == EdgeKind.FrontDoor) is int front and >= 0 && BreakIn.IsOpen(front)
                && Vector3.ProjectOnPlane(Player.transform.position - View.Frame.InWorld(BreakIn.Doors[front].Center), Vector3.up).magnitude < 0.8f) View.ShowTape(false);
            var panel = View.Frame.InWorld(BreakIn.House.AlarmPanel);
            bool called = BreakIn.HasCalled;
            if (called && !_wasCalled && !BreakIn.HasClerk) Sounds.Play("alarm_called", panel);
            _wasCalled = called;
            if (BreakIn.AlarmAt >= 0 && !called && BreakIn.Time >= _nextBeep)
            {
                Sounds.Play("alarm_beep", panel);
                _nextBeep = BreakIn.Time + (BreakIn.Time - BreakIn.AlarmAt > Police.CallDelay - 6 ? 0.45f : 1);
            }
            if (!_police && BreakIn.PoliceAt - BreakIn.Time < BreakIn.CarDrives) _police = PoliceCar.Send(BreakIn, View.transform);
        }

        /// <summary>Esc puts away whatever's open before it pauses. False if there's nothing to.</summary>
        bool CloseWhatsOpen()
        {
            if (_waitingEyes) return false;
            if (_finder.Back()) return true;
            if (Builder) return Builder.Back();
            if (Tapes) return Tapes.Back();
            if (Lookout) Lookout.Back();
            else if (Walker) return Walker.Back();
            else if (_close) return _close.Back();
            else if (_counter) _counter.Back();
            else return false;
            return true;
        }

        void SetPaused(bool paused)
        {
            (_paused, _sure) = (paused, false);
            Replay.Held = paused; // a bug report wants what came before the menu
            if (!paused && _admin != null) _admin.Open = false; // it's only ever up while it's paused
            if ((_close ? _close as PhoneBook : Walker ? Walker.Phone : null) is { } call && call) call.Paused = paused;
            bool playing = !paused && !_serverGone && !UpClose && !(Walker && Walker.HasScreen) && Tapes == null && Builder == null && _ended < 0;
            if (Builder) Builder.enabled = !paused && !_serverGone;
            // The server's clock doesn't stop, and neither does anybody else out on the street. The admin panel's there to watch things happen.
            bool outOnline = _home != null && Walker && !Walker.HasScreen;
            bool frozen = _serverGone || paused && _job == null && _visit == null && !outOnline && _admin?.Open != true;
            Time.timeScale = frozen ? 0 : 1;
            AudioListener.pause = frozen;
            Cursor.lockState = playing && Controls == null ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !playing;
        }

        void ShowAdmin(bool byKey)
        {
            _admin.Show(byKey);
            SetPaused(true);
        }

        /// <summary>Back to the game, or to the pause screen if that's where it was opened from.</summary>
        void ShutAdmin()
        {
            _admin.Open = false;
            SetPaused(!_admin.ByKey);
        }

        /// <summary>The admin panel's changed what they're carrying. The belt's only said for a job.</summary>
        public void HearBelt(string belt)
        {
            if (belt == null) CountMoney();
            else if (_robbing != null && !BreakIn.Over) Toolbelt.Read(belt, BreakIn.Tools);
        }

        /// <summary>
        /// For whoever runs a server that's set to let them: houses come whole, break-ins show as they happen, and the wall of
        /// screens goes up and comes down. The switches are in the admin options. The server's the one that decides.
        /// </summary>
        void KeepWatch()
        {
            if (_admin == null || _home == null) return;
            if (_wall && (_wall.Done || !Walker || !Street))
            {
                Destroy(_wall.gameObject);
                _wall = null;
                if (Street) Street.ShowAll = false;
                if (Walker) Walker.Watching = false;
                SetPaused(false);
            }
            if (!Street) return;
            if (_home.SeesAll != _admin.SeesIn)
            {
                _home.SeesAll = _admin.SeesIn;
                Street.MarkAllStale();
            }
            if (_admin.SeesIn && !_watcher) _watcher = Watcher.Open(Street, _home);
            else if (!_admin.SeesIn && _watcher) Destroy(_watcher.gameObject);
            if (!_admin.WantsWall) return;
            _admin.WantsWall = false;
            _admin.Open = false;
            if (!Walker || _wall) return;
            _wall = ScreenWall.Open(Street);
            (Street.ShowAll, Walker.Watching) = (true, true);
            SetPaused(false);
        }

        /// <summary>Picks the music for what's happening, and plays a sting when it turns.</summary>
        void LateUpdate()
        {
            _curtain = Mathf.Max(0, _curtain - Mathf.Min(Time.unscaledDeltaTime, 0.05f) / CurtainTakes); // a slow frame is what it's there to hide
            if (!_score) return;
            var job = BreakIn;
            if (job != _scored) (_scored, _scoreSpotted, _wasOutcome) = (job, job?.Spotted == true, job?.Outcome ?? Outcome.InProgress);
            else if (job != null)
            {
                if (job.Spotted && !_scoreSpotted) Score.Sting("music_spotted");
                if (job.Outcome != _wasOutcome)
                    switch (job.Outcome)
                    {
                        case Outcome.Busted: Score.Sting("music_busted"); break;
                        case Outcome.Died: Score.Sting("music_dead"); break;
                        case Outcome.Proved: Score.Sting("music_proved"); break;
                    }
                (_scoreSpotted, _wasOutcome) = (job.Spotted, job.Outcome);
            }
            if (_waitingEyes) return;
            var mood = Mood(job);
            if (mood == Score.Mood.Street && _mood is Score.Mood.Alarm or Score.Mood.Chase) Score.Sting("music_sirens_gone");
            _score.Hear(_mood = mood);
        }

        Score.Mood Mood(BreakIn job)
        {
            if (_start || Tapes) return Score.Mood.Off;
            if (_visit != null) return Score.Mood.Chase;
            if (Builder) return Score.Mood.Home;
            if (_atHome || _guest) return ApplianceView.AnyPlaying ? Score.Mood.Off : Score.Mood.Home;
            if (Walker && Passersby && Passersby.Wanted) return Score.Mood.Chase;
            if (Walker) return Walker.InVan ? Score.Mood.Off : Walker.Aiming || Walker.Flying ? Score.Mood.Casing : Score.Mood.Street;
            if (job == null || job.Over) return _mood;
            if (job.Me.Customer) return job.ClerkKnows || job.PoliceHere ? Score.Mood.Alarm : Score.Mood.Inside; // it's somebody else's problem
            if (job.Chasing || job.LetGoBy != null && !job.LooseDogSleeps || job.DogThinks is BreakIn.DogMind.Chase or BreakIn.DogMind.Bite
                || job.OtherIn && job.Spotted && !job.HasClerk || job.ClerkKnows) return Score.Mood.Chase;
            if (job.AlarmAt >= 0 || (job.HasCalled || job.PoliceAt < float.MaxValue) && (!job.QuietPolice || job.PoliceHere) || job.DogThinks == BreakIn.DogMind.Warn
                || job.Officers.Any(o => o.Listening)) return Score.Mood.Alarm;
            return job.Me.Seat >= 0 ? Score.Mood.Off : Score.Mood.Inside; // there's the radio
        }

        void Update()
        {
            CrashReports.Doing = _start ? "First screen" : _visit != null ? "Walking in on a burglar" : _guest ? "In a crewmate's house" : _robbing != null ? "Robbing a house" : Builder ? "Building" : Tapes ? "Watching tapes" : _atHome ? "At home" : Walker ? "On the street" : "In a break-in";
            if (_start)
            {
                if (!_start.Done) return;
                if (_start.SignedIn != null)
                {
                    _who = _start.SignedIn.Name;
                    _home = new OnlineHouse(_start.SignedIn);
                    PictureFrame.Source = _home.FramedPhoto;
                    Skins.Wear(_home.Outfits.home, _home.Outfits.job, _home.Outfits.van, _home.Outfits.voice);
                    if (Keys.IsOperator = _home.IsOperator) _admin = new AdminOptions(this, _home);
                }
                _start.Close();
                _start = null;
                Replay.Held = false;
                Begin();
                return;
            }

            // Everything out here goes through the server, so nothing carries on without it. A break-in has its own way of losing the connection. (Issue 117)
            bool gone = _home != null && _job == null && _visit == null && !_waitingEyes && ConnectionNote.IsServerGone;
            if (gone != _serverGone)
            {
                ConnectionNote.Waiting = _serverGone = gone;
                SetPaused(_paused);
            }

            if (Builder) Builder.HasNote = _first?.HasNote == true;
            if (_first != null && !_waitingEyes)
            {
                if (!_paused) _first.Talk(Time.unscaledDeltaTime);
                if (_first.At == FirstNight.Stage.Done && !_first.IsTalking) (_first, _pick) = (null, FirstPick.For(_home));
            }
            // One man, one mouth: a tip waits until he's done with the rest.
            if (_tips != null && !_waitingEyes && !_paused && _first?.IsTalking != true) _tips.Talk(Time.unscaledDeltaTime);
            if (_tips != null && _home != null && Walker && !_waitingEyes && !_paused)
            {
                if (Walker.InCell is { } held)
                {
                    _tips.InCell(held.first);
                    if (held.cell == Jail.Solitary) _tips.Solitary();
                    else if (Vents.Has(held.cell)) _tips.Poster();
                }
                else if (_home.Bounty > 0 && !Walker.LockedUp) _tips.Wanted();
            }
            if (_first?.Teaches != true && _tips != null && !_waitingEyes && !_paused)
            {
                if (Tapes) _tips.OnTape(Tapes.HasBestBits);
                if (Tapes && _home != null && Tapes.HasInsured) _tips.Insured();
                if (_atHome && !Builder && _robbing == null && !Tapes) _tips.AtHome(_home, Time.unscaledDeltaTime);
                else _tips.LeftHome();
            }
            KeepHouse();
            if (!_waitingEyes) _noticeLeft -= Time.unscaledDeltaTime;
            if (Walker) (Walker.Flies, Walker.Ghost) = (_admin?.Flies == true, _admin?.SeesIn == true);
            KeepWatch();
            if (Passersby)
            {
                Passersby.OnJob = _robbing != null && !_shopping && Player;
                Passersby.JobVan = _robbing != null && Player && !BreakIn.Me.OnFoot && !(_shopping && _job != null) ? _jobVan?.At ?? new StreetPlayer.Pose { At = _robbing.ToStreet(BreakIn.House.Van.ToUnity()), Yaw = _robbing.Yaw + 270 } : (StreetPlayer.Pose?)null;
            }
            _crew.Run(Passersby, _home, SeesInvites && Controls == null, !Tapes, (line, bad) => Notify(line, bad ? Tone.Bad : Tone.Good));
            if (Passersby && Passersby.Paid != _paid && (Walker || _atHome)) // on a job it waits until they're out
            {
                _paid = Passersby.Paid;
                CountMoney();
            }
            _finder.Run(Street, Passersby, _home, CrewEyes, SeesCrew && Controls == null, SeesCrew && Controls == null && Walker, (line, bad) => Notify(line, bad ? Tone.Bad : Tone.Good));
            _talk.Emoted ??= what => Walker ? Walker.Emote(what) : Player && Player.Emote(what);
            _talk.Run(_home, CanTalk, (line, bad) => Notify(line, bad ? Tone.Bad : Tone.Good));
            if (_settings)
            {
                // It has the screen, and Esc is its own until it's done.
                if (!_settings.Done) return;
                Destroy(_settings.gameObject);
                _settings = null;
                if (Player) Player.Eyes.fieldOfView = Settings.FieldOfView; // out on the street it's looked at every frame
                return;
            }
            if (_report)
            {
                if (!_report.Done) return;
                Destroy(_report.gameObject);
                _report = null;
                return;
            }
            if (_bug)
            {
                if (!_bug.Done) return;
                Destroy(_bug.gameObject);
                _bug = null;
                return;
            }
            if (_outfits)
            {
                if (!_outfits.Done) return;
                Destroy(_outfits.gameObject);
                _outfits = null;
                StreetPlayer.Repaint();
                if (Player && _robbing == null) Player.Wear(BreakIn.Living || BreakIn.Proving ? Skins.AtHome : Skins.OnJob);
                return;
            }
            if (_admin != null && !_wall && !_waitingEyes && Controls == null && !Keys.WantsText && Keys.Down(Act.Admin))
            {
                Sounds.PlayFlat(_admin.Open ? "ui_back" : "ui_click");
                if (_admin.Open) ShutAdmin();
                else ShowAdmin(!_paused);
                return;
            }
            if (Keys.Pause)
            {
                if (_admin?.Open == true)
                {
                    _admin.Leave();
                    if (!_admin.Open) ShutAdmin();
                }
                else if (_wall) _wall.Leave();
                else if (!_paused && CloseWhatsOpen()) Sounds.PlayFlat("ui_back");
                else
                {
                    Sounds.PlayFlat(_paused ? "ui_back" : "ui_click");
                    SetPaused(!_paused);
                }
            }
            if (_paused && _admin?.Open == true)
            {
                if (Keys.Click && !_admin.Click(Gui.Width)) ShutAdmin();
                else _admin.Run(Gui.Width);
                if (Street && !Builder && !Tapes && (Lookout || Walker || Player)) SetSky();
                return;
            }
            if (_paused)
            {
                if (Walker && Street && Time.timeScale > 0) SetSky();
                if (Keys.Click && PauseButtons().Find(b => b.area.Contains(Gui.Pointer)).act is { } chosen)
                {
                    chosen();
                }
                return;
            }
            if (_serverGone) return;

            if (_waitingEyes)
            {
                if (_retry == null || !Keys.Click) return;
                if (WaitingAt(0).Contains(Gui.Pointer)) _retry();
                else if (WaitingAt(1).Contains(Gui.Pointer)) GoOffline();
                return;
            }

            if (Builder)
            {
                if (Builder.Wants != Builder.Wish.None) CloseBuilder();
                return;
            }

            if (Tapes)
            {
                if (Tapes.PartDone) NextInReel(Tapes.HandOver());
                else if (Tapes.WantsWhich is int which && which >= 0 && which < _tapes.Count) PlayTape(_tapes[which]);
                else if (Tapes.WantsOut)
                {
                    _first?.Watched();
                    LeaveStreet();
                    GoOutside(_backTo != null);
                }
                else if (Tapes.WantsToBuild && Controls == null) GoBuild();
                else if (Tapes.WantsAnotherGo) StartOver();
                return;
            }

            if (Street) SetSky();
            if (Lookout)
            {
                if (!Lookout.Done) return;
                Destroy(Lookout.gameObject);
                Lookout = null;
                Player.gameObject.SetActive(true);
                return;
            }
            _help -= Time.deltaTime;
            if (Walker)
            {
                if (_home != null && _first?.Teaches != true) _tips?.Selling(_home.Purse);
                _first?.Outside(Walker.Eyes.transform.position, Street.Mine.Doorstep, Time.deltaTime);
                if (!Walker.HasScreen) _first?.Selling();
                if (_first?.Teaches != true && _tips != null && !Walker.HasScreen) _pick?.Run(Street, Walker.Eyes.transform.position, TownClock.DayAt(TownTime), Hour, _tips);
                bool onScreen = Walker.HasScreen;
                if (_onScreen != onScreen)
                {
                    _onScreen = onScreen;
                    SetPaused(false); // the phone needs the pointer
                }
                if (Walker.Wants == StreetPlayer.Wish.Home && !_goingHome)
                {
                    _goingHome = true;
                    AtDoor(GoHome);
                }
                else if (Walker.Wants == StreetPlayer.Wish.Shop && !_goingHome)
                {
                    _goingHome = true;
                    AtDoor(GoToShop);
                }
                else if (_first?.Teaches != true && _tips != null) _tips.OnStreet(Street && Street.Lots.Any(l => l.Neighbor?.Even > 0), Passersby && Passersby.Loner);
                if (Walker.Wants == StreetPlayer.Wish.Visit && !_askingToRob && !_goingHome) AtDoor(() => BeginVisiting(Walker.Target));
                else if (Walker.Wants == StreetPlayer.Wish.Rob && !_askingToRob && !_goingHome)
                {
                    Settings.Set("told.street", "yes");
                    AtDoor(() => BeginRobbing(Walker.Target));
                }
                return;
            }

            if (!View) return; // between one place and the next

            // Somebody's got you, or something has, so the phone's on the floor.
            if (_close is PhoneBook phone && (BreakIn.Over || BreakIn.Grabbed || BreakIn.IsDown))
            {
                phone.Drop();
                HangUp();
            }
            MindTheCall();
            // Signed back in while they're still locked up. Nobody sits that out at home.
            if (_atHome && _visit == null && !BreakIn.Over && Passersby && Passersby.Cell != null)
            {
                EndLiving();
                return;
            }
            if (BreakIn.Proving && Passersby && Passersby.Rings(Street.NumberOf(_robbing ?? Street.Mine))) BreakIn.PhoneRings(); // on a job, the server says what the dog does
            if (_atHome && !BreakIn.Over && RunHome()) return;
            // There's no job on the server for shopping, so nobody else says it.
            if (_shopping && _job == null && Passersby) BreakIn.HearClerkPhone(Passersby.Rings(Street.NumberOf(_robbing)) || Passersby.IsClerkOnPhone(Street.NumberOf(_robbing)));
            if (_shopping && (!BreakIn.Over || _job != null || _changing) && RunShopping()) return;
            if (_job?.Cased == true) _cased = true;
            if (_job != null && _robbing != null && !_shopping)
            {
                // The crew screen, where the leader ends the job. The rest of them carry on meanwhile, the same as when you're paused.
                Player.PhoneRings = Passersby && Passersby.Rings(Street.NumberOf(_robbing)) && _home != null;
                Player.HasPhones = _home != null && Passersby;
                if (_close && (_close.Done || BreakIn.Over)) HangUp();
                else if (_close && !OnCall) return;
                else if (_close) { } // and everything else carries on around you
                else if (!BreakIn.Over && Player.WantsPhone)
                {
                    PickUp();
                    return;
                }
                else if (!BreakIn.Over && Controls == null && Cursor.lockState == CursorLockMode.Locked && Passersby && Passersby.Mates?.Length > 0 && Keys.Down(Act.Crew))
                {
                    OpenCrewAtHome();
                    return;
                }
            }
            if (_first?.At == FirstNight.Stage.Job) _first.OnJob(BreakIn);
            if (!OnFirstJob && _robbing != null && !_shopping)
            {
                _first?.WentToWork();
                _tips?.OnJob(BreakIn);
            }
            RunAlarm();
            if (_album && _robbing != null) _album.Hold(Player.WantsAlbum, _home?.Id ?? "offline", Street.NumberOf(_robbing), _robbing.Label, Player.AlbumTurn);

            _jobVan?.Roll(Time.deltaTime);
            for (int id = 1; id < BreakIn.States.Length; id++)
                if (BreakIn.Entities[id].Kind == EntityKind.Robber) ShowRival(id);
                else if (id != BreakIn.OtherId && id != BreakIn.DogId) View.Show(id, BreakIn.States[id]);
            ShowOther();
            ShowDog();
            BreakIn.Me.RidesAlong = _job?.MayDrive is { } may ? !may : Passersby && Passersby.Leader != null;
            _jobVan?.Show();

            View.ShowLog(BreakIn.Log, BreakIn.Time);

            int logged = BreakIn.Log.Count();
            if (logged > _logged && !BreakIn.Disarmed) Sounds.Play("panel_beep", View.Frame.InWorld(BreakIn.House.AlarmPanel));
            _logged = logged;

            bool spilled = false;
            for (int id = 1; id < _heard.Length; id++)
            {
                int now = BreakIn.States[id].State;
                if (now == _heard[id]) continue;
                spilled |= BreakIn.Entities[id].Kind == EntityKind.Loot && _heard[id] == LootState.Pocketed && now == LootState.Loose;
                bool theirs = BreakIn.TheirDoing.Remove(id);
                string sound = id == BreakIn.OtherId || id == BreakIn.DogId ? null : HouseSounds.ByItself(BreakIn, BreakIn.Entities[id], _heard[id], now) ?? (theirs ? HouseSounds.ByHand(BreakIn, BreakIn.Entities[id], _heard[id], now) : null);
                if (sound != null)
                {
                    Sounds.Play(sound, View.BodyOf(id).position);
                    Fog.Heard(sound, View.BodyOf(id).position);
                }
                // A fake safe's glove, and what's on its shelf. (Issue 38)
                if (BreakIn.Entities[id].Kind == EntityKind.SafeDoor && now == 1 && BreakIn.House.Loot[BreakIn.Entities[id].Index] is { } safe && Catalog.IsFakeId(safe.Id))
                {
                    View.Punch(BreakIn.Entities[id].Index, safe.Id == Catalog.FakeSafeMousetrap);
                    Sounds.Play(safe.Id == Catalog.FakeSafeMousetrap ? "mousetrap_snap" : "glitter_bomb_pop", View.BodyOf(id).position);
                }
                _heard[id] = now;
            }
            if (spilled) Sounds.Play("spill", (BreakIn.Visiting ? View.Frame.InWorld(_seenOther.Position) : Player.transform.position) + Vector3.up * 0.1f);
            for (int i = 0; i < _buzz.Length; i++)
            {
                bool live = BreakIn.StateOf(EntityKind.ElectricFloor, i) == 1;
                if (live && !_buzz[i].isPlaying && !BreakIn.Over) _buzz[i].Play();
                else if (!live && _buzz[i].isPlaying) _buzz[i].Stop();
            }

            if (!BreakIn.Over)
            {
                _ended = -1;
                return;
            }
            if (_ended < 0)
            {
                _ended = 0;
                _ticked = 0;
                if (BreakIn.Outcome == Outcome.Busted) Sounds.PlayFlat("busted");
                else if (BreakIn.Outcome == Outcome.Died)
                {
                    string last = BreakIn.CauseOfDeath switch { "Electrocuted" => "zap", "Gassed" => "gassed", "Hit by a piano" => null, _ => "pit_fall" }; // the piano has made its own noise
                    if (last != null) Sounds.Play(last, Player.transform.position);
                }
                else if (!BreakIn.Proving)
                {
                    if (!BreakIn.Me.DrivesAway) Sounds.PlayFlat("van_door");
                    if (!BreakIn.Me.DrivesAway) Sounds.PlayFlat("van_drive_off", 0.6f);
                    if (BreakIn.Outcome == Outcome.Escaped && BreakIn.StolenValue > 0 && !DrivesOn) Sounds.PlayFlat("music_job", EndBeats.Music);
                }
            }
            _ended += Time.deltaTime;
            // Walked off their property: no fade, no screen. You're just on the street, and the haul's a line. (Issue 34, step 4)
            if (BreakIn.WalkedOff && _robbing != null && !OnFirstJob)
            {
                if (_job != null && !_job.Settled) return;
                SayHaul();
                return;
            }
            // Or drove off it, still at the wheel, or the crew's leader called it off.
            if (GoesOn && BreakIn.Outcome == Outcome.Escaped && !DrivesOn)
            {
                if (_job == null || _job.Settled) SayHaul();
                return;
            }
            // The same with the police behind them, except that they're at the wheel.
            if (DrivesOn)
            {
                if (_job == null || _job.Settled) EndRobbery();
                return;
            }
            if (BreakIn.CaughtBy is { } cop) LookAtThem(cop);
            else if (BreakIn.CauseOfDeath == BreakIn.Cuffed && View) LookAt(View.transform.TransformPoint(BreakIn.Cops.Where((_, i) => BreakIn.IsCopOut(i)).DefaultIfEmpty(BreakIn.Cops[0]).OrderBy(c => (c.Position - BreakIn.States[BreakIn.Me.Id].Position).LengthSquared()).First().Position.ToUnity() + Vector3.up * 1.5f));
            if (GoesOn && GoesDowntown)
            {
                if (EndDark < 0 || !_job.Settled) return;
                bool crews = Passersby.Mates is { Length: > 0 };
                EndRobbery();
                Notify(crews ? "The crew keeps what's in the van." : "Everything you took goes back.", Tone.Bad);
                return;
            }
            if (BreakIn.Outcome == Outcome.Escaped && !BreakIn.Proving && BreakIn.StolenValue > 0)
            {
                // A tick for each bit of the total as it counts up.
                int ticks = Mathf.FloorToInt(Mathf.Clamp01((EndDark - EndBeats.Detail) / EndBeats.Count) * EndBeats.Ticks);
                if (ticks > _ticked) Sounds.PlayFlat("ui_click");
                _ticked = Mathf.Max(_ticked, ticks);
            }
            if (EndDark < EndBeats.Done || _job != null && (!_job.Settled || _job.BackIn > 0)) return;
            if (_atHome) WakeUpOutside();
            else if (_robbing != null && _first?.At == FirstNight.Stage.Job) EndFirstJob();
            else if (_robbing != null) EndRobbery();
            else if (!BreakIn.Proving) OpenTapes();
            else
            {
                bool proved = BreakIn.Outcome == Outcome.Proved;
                GoBuild();
                if (proved)
                {
                    Builder.MarkProved();
                    if (_first != null) _first.Proved(Builder.House);
                    else _tips?.Proved();
                    Sounds.PlayFlat("proved");
                }
                else _first?.NotProved();
            }
        }


        /// <summary>Back out on the street, with what they got as a line.</summary>
        void SayHaul()
        {
            int haul = BreakIn.StolenValue;
            bool over = _job is { WasEnded: true };
            string went = over ? $"The job's over. ${haul:n0} in the van." : haul > 0 ? $"Got away with ${haul:n0}." : BreakIn.LeftItAlone ? "You left it alone." : "Got away.";
            if (haul > 0 && _home is { RobbedNewcomer: true }) went += " They've only just moved in, so whatever's insured goes back.";
            went += InTheSafe() + Missed();
            EndRobbery();
            Notify(went, haul > 0 ? Tone.Good : Tone.Info);
        }

        /// <summary>What was in a safe they took without opening, or the drawer of something.</summary>
        string InTheSafe()
        {
            bool safe = BreakIn.LockedSafes.Any(i => BreakIn.House.Loot[i].IsSafe);
            if (!safe) return BreakIn.LockedValue <= 0 ? "" : $" There was ${BreakIn.LockedValue:n0} in the {Arranging.NameOf(BreakIn.House.Loot[BreakIn.LockedSafes.First(i => BreakIn.Contents(i).Any(c => BreakIn.House.Loot[c].Value > 0))])}.";
            return BreakIn.LockedValue > 0 ? $" The safe had ${BreakIn.LockedValue:n0} in it." : " The safe was empty.";
        }

        /// <summary>Whoever caught you gets a moment of your attention before it goes dark.</summary>
        void LookAtThem(Officer cop)
        {
            LookAt(BreakIn.CauseOfDeath == BreakIn.CaughtByDog ? View.Frame.InWorld(BreakIn.LooseDog.Position) + Vector3.up * 0.5f : Street.transform.TransformPoint(new Vector3(cop.X, 1.35f, cop.Z)));
        }

        void LookAt(Vector3 point)
        {
            var eyes = Player.Eyes;
            var them = point - eyes.transform.position;
            float part = 1 - Mathf.Exp(-5 * Time.deltaTime);
            eyes.transform.rotation = Quaternion.Slerp(eyes.transform.rotation, Quaternion.LookRotation(them), part);
            float wide = Mathf.Clamp(2 * Mathf.Atan2(2.2f, them.magnitude) * Mathf.Rad2Deg, 8, Settings.FieldOfView);
            eyes.fieldOfView = Mathf.Lerp(eyes.fieldOfView, wide, part);
        }

        bool _wasMade;
        EntityState _seenDog;
        BreakIn _dogOf;
        BreakIn.DogMind _dogThought;
        float _looseFor;

        void ShowDog()
        {
            if (_dogOf != BreakIn) (_dogOf, _seenDog, _dogThought, _looseFor) = (BreakIn, BreakIn.Dog, BreakIn.DogThinks, 0);
            if (BreakIn.LetGoBy != null) _looseFor += Time.deltaTime;
            if (!BreakIn.HasDog) return;
            var now = BreakIn.Dog;
            float far = (now.Position - _seenDog.Position).Length();
            // It moves by itself here, so there's only something to smooth over when somebody else has had a say.
            float ease = far > 2.5f ? 1 : 1 - Mathf.Exp(-(BreakIn.Visiting ? 10 : 18) * Time.deltaTime);
            _seenDog = new EntityState { Position = _seenDog.Position + (now.Position - _seenDog.Position) * ease, Yaw = Mathf.LerpAngle(_seenDog.Yaw, now.Yaw, ease), State = now.State };
            var mind = BreakIn.DogThinks;
            View.ShowDog(_seenDog, Time.deltaTime, mind == BreakIn.DogMind.Greet || mind == BreakIn.DogMind.Pet, mind == BreakIn.DogMind.Pet);
            if (mind == _dogThought) return;
            var at = View.Frame.InWorld(now.Position) + Vector3.up * 0.4f;
            if (mind == BreakIn.DogMind.Check && _dogThought != BreakIn.DogMind.Look) Sounds.Play("dog_growl", at);
            else if (mind == BreakIn.DogMind.Look && (_dogThought == BreakIn.DogMind.Chase || _dogThought == BreakIn.DogMind.Edge)) Sounds.Play("dog_whine", at);
            else if (mind == BreakIn.DogMind.Greet) Sounds.Play("dog_happy", at);
            _dogThought = mind;
        }

        /// <summary>
        /// Another burglar in here. The server says where they are several times a second, so in between they're on their way from where they
        /// were shown last, for about as long as it's been taking to hear again.
        /// </summary>
        void ShowRival(int id)
        {
            const int absent = (int)RobberFlags.Absent;
            const float longest = 0.5f; // any longer and they were standing still
            var now = BreakIn.States[id];
            int mate = BreakIn.Entities[id].Index;
            _rivals.TryGetValue(id, out var r);
            if (_jobVan != null && _jobVan.Climbs(mate, r?.Shown, now, Time.deltaTime, out var climbing, out bool slid))
            {
                _rivals[id] = new Rival { From = climbing, To = climbing, Shown = climbing, Gap = r?.Gap ?? 0.15f };
                View.ShowRival(id, climbing, Time.deltaTime);
                if (View.RivalBody(id) is { } body && _jobVan.Drawn is { } van && van) Passersby.KeepUnder(body, van, false, slid);
                return;
            }
            if (BreakIn.SeatOf(mate) >= 0) now.State |= absent; // they're drawn sitting in it
            if (r == null || ((now.State | r.To.State) & absent) != 0 || (now.Position - r.Shown.Position).Length() > 2)
                _rivals[id] = r = new Rival { From = now, To = now, Shown = now, Gap = r?.Gap ?? 0.15f };
            else if (now.Position != r.To.Position || now.Yaw != r.To.Yaw || now.Pitch != r.To.Pitch)
            {
                if (r.Since < longest) r.Gap = Mathf.Lerp(r.Gap, r.Since, 0.3f);
                (r.From, r.To, r.Since) = (r.Shown, now, 0);
            }
            r.Since += Time.deltaTime;
            float t = Mathf.Clamp01(r.Since / Mathf.Max(r.Gap * 1.3f, 0.05f)); // a little slower than that, so they don't stop and start when one's late
            r.Shown = new EntityState
            {
                Position = r.From.Position + (r.To.Position - r.From.Position) * t, State = now.State,
                Yaw = Mathf.LerpAngle(r.From.Yaw, r.To.Yaw, t), Pitch = Mathf.LerpAngle(r.From.Pitch, r.To.Pitch, t),
            };
            View.ShowRival(id, r.Shown, Time.deltaTime);
        }

        sealed class Rival
        {
            public EntityState From, To, Shown;
            public float Since, Gap;
        }

        readonly Dictionary<int, Rival> _rivals = new Dictionary<int, Rival>();

        /// <summary>The other person in the house, if you can see them, and their footsteps if you can't.</summary>
        void ShowOther()
        {
            var now = BreakIn.Other;
            bool seen = BreakIn.OtherIn && BreakIn.OtherSeen, dead = (now.State & (int)RobberFlags.Dead) != 0;
            if (BreakIn.OtherIn)
            {
                float far = (now.Position - _seenOther.Position).Length();
                bool jumped = far > 2 || (_seenOther.State & (int)RobberFlags.Absent) != 0;
                float ease = jumped ? 1 : 1 - Mathf.Exp(-14 * Time.deltaTime);
                var was = _seenOther.Position;
                _seenOther = new EntityState
                {
                    Position = was + (now.Position - was) * ease, State = now.State,
                    Yaw = Mathf.LerpAngle(_seenOther.Yaw, now.Yaw, ease), Pitch = Mathf.Lerp(_seenOther.Pitch, now.Pitch, ease),
                };
                if (!jumped) _otherStride += (_seenOther.Position - was).Length();
                if (_otherStride > 1.5f && (now.State & (int)(RobberFlags.Airborne | RobberFlags.Down | RobberFlags.Dead)) == 0)
                {
                    _otherStride = 0;
                    var at = View.Frame.InWorld(_seenOther.Position);
                    Sounds.Play(RobberPlayer.Underfoot(at), at, (now.State & (int)RobberFlags.Crouched) != 0 ? 0.3f : 1);
                }
            }
            else _seenOther.State = (int)RobberFlags.Absent;
            // Going down with them right there means they shoved you.
            if (BreakIn.IsDown && !_wasDown && seen && Vector3.Distance(Player.transform.position, View.Frame.InWorld(now.Position)) < 2.2f) _shoving = 0.5f;
            _wasDown = BreakIn.IsDown;
            HearOther(now, seen);
            _shoving -= Time.deltaTime;
            string doing = _shoving > 0 ? "shove" : !BreakIn.Grabbed ? null : BreakIn.Visiting ? "held" : "grab_hold";
            View.OtherOnPhone = BreakIn.ClerkIsOnPhone || BreakIn.ResidentIsOnPhone;
            View.ShowOther(BreakIn.OtherId, seen || dead ? _seenOther : new EntityState { State = (int)RobberFlags.Absent }, Time.deltaTime, doing);
            if (BreakIn.Spotted && !_wasSpotted || BreakIn.WasMade && !_wasMade) _spottedFor = 3;
            _wasMade = BreakIn.WasMade;
            _wasSpotted = BreakIn.Spotted;
            _spottedFor -= Time.deltaTime;
        }

        /// <summary>Two people in one house, running into each other, getting hold of each other, and one of them ending up on the floor.</summary>
        void HearOther(EntityState now, bool seen)
        {
            var at = View.Frame.InWorld(_seenOther.Position) + Vector3.up;
            bool held = BreakIn.Grabbed && !BreakIn.Over;
            if (held && !_wasHeld) Sounds.Play("grab", at);
            _wasHeld = held;
            _struggle.transform.position = at;
            if (held != _struggle.isPlaying)
            {
                if (held) _struggle.Play();
                else _struggle.Stop();
            }

            bool down = BreakIn.OtherIn && (now.State & (int)RobberFlags.Down) != 0;
            if (down && !_otherWasDown && !BreakIn.IsAsleep(now)) Sounds.Play("body_fall", at - Vector3.up);
            else if (!down && _otherWasDown && BreakIn.OtherIn && (now.State & (int)RobberFlags.Dead) == 0 && !Player.JustHelped) Sounds.Play("get_up", at - Vector3.up);
            _otherWasDown = down;

            HearClerk(View.Frame.InWorld(now.Position) + Vector3.up);

            // Only when they turn up out of nowhere, and close. Losing sight of them for a moment doesn't count.
            if (!seen || BreakIn.Over) return;
            if (BreakIn.HasClerk)
            {
                // Here it's the clerk who gets the fright.
                if (BreakIn.ClerkKnows && !_clerkKnew) Sounds.Play("gasp", at);
                if (BreakIn.ClerkIsDialing && !_clerkDialed) Sounds.Play("phone_dial", at);
                (_clerkKnew, _clerkDialed) = (BreakIn.ClerkKnows, BreakIn.ClerkIsDialing);
                return;
            }
            if (Time.time > _gaspAt && Vector3.Distance(at, Player.transform.position + Vector3.up) < 4) Sounds.Play("gasp", Player.Eyes.transform.position);
            _gaspAt = Time.time + 15;
        }

        /// <summary>What the clerk has to say when the lights go out, in the dark too, one line at a time.</summary>
        void HearClerk(Vector3 at)
        {
            if (!BreakIn.HasClerk || BreakIn.Over || BreakIn.ClerkSays == _clerkSaid || Time.time < _clerkTalksTill) return;
            _clerkSaid = BreakIn.ClerkSays;
            if (_clerkSaid == null) return;
            // The same voice as on the phone, which goes by the lot.
            string line = _clerkSaid + "_" + "abc"[Mathf.Max(0, Street && _robbing != null ? Street.NumberOf(_robbing) : 0) % 3];
            if (!Sounds.IsRecorded(line)) return;
            Sounds.Play(line, at);
            _clerkTalksTill = Time.time + Sounds.Length(line);
        }

        void OpenTapes()
        {
            Player.gameObject.SetActive(false);
            foreach (var buzz in _buzz) buzz.Stop();

            // From here on, only what a server would send the owner.
            var tapes = Surveillance.Tapes;
            bool died = BreakIn.Outcome == Outcome.Died;
            string headline = BreakIn.Outcome == Outcome.Busted ? "The police got one." : died ? "Your house got one." : BreakIn.StolenValue > 0 ? "Someone's been here." : "Someone had a look around.";
            Tapes = TapeScreen.Open(View, BreakIn.House, _before, tapes, BreakIn.Log.ToList(), BreakIn.Stolen.ToList(), headline);
            Tapes.FilmedAt = BreakIn.StartedAt;
            Tapes.Address = _robbing?.Address;

            SetPaused(false);
        }

        void StartOver()
        {
            LeaveStreet();
            _help = 5;
            BeginBreakIn(false);
        }

        void GoBuild()
        {
            LeaveStreet();
            _ended = -1;
            _curtain = 1;
            OpenBuilder();
        }

        bool _goingHome;

        /// <summary>On the street, your house is somewhere you have to go. Offline it's only ever a key away.</summary>
        bool CanGoBuild => !Builder && _visit == null && !_waitingEyes && Controls == null && (_home == null || _robbing == null && !Walker && !(Tapes && Street == null && _job == null && Surveillance == null));

        /// <summary>Takes down whatever's up, and the street with it.</summary>
        void ClearAway() => PutAway(false);

        /// <summary>The same, but the street's only hidden, for when they're back.</summary>
        void LeaveStreet() => PutAway(true);

        void PutAway(bool keepStreet)
        {
            StayDry(); // until there's a street again
            _bringing = null;
            HangUp();
            if (_minding) (_minding, _shopping, _toBuild) = (false, false, false);
            if (_atHome) (_backTo, _offlineDisarmed) = (InTheHouse(), BreakIn.Disarmed);
            _atHome = null; // it goes with the street
            _alarmLog = null;
            StopFollowing();
            _visit?.Dispose();
            _visit = null;
            _goingHome = false;
            if (Tapes) Destroy(Tapes.gameObject);
            if (View) Destroy(View.gameObject);
            if (_you) Destroy(_you.gameObject);
            _you = null;
            if (Surveillance) Destroy(Surveillance.gameObject);
            if (Lookout) Destroy(Lookout.gameObject);
            Lookout = null;
            if (!keepStreet) ForgetStreet();
            if (Street && keepStreet && Street.Stays)
            {
                ForgetStreet(); // there's never more than the one
                (_kept, _keptPassersby, _keptWhole) = (Street, Passersby, _home != null && _home.SeesAll);
                Street.Hide();
            }
            else if (Street) Destroy(Street.gameObject);
            Passersby = null;
            Tapes = null;
            _crossing++; // even if you were indoors
            Walker = null;
            Street = null;
            _robbing = null;
        }

        public static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void OnDestroy()
        {
            ConnectionNote.Waiting = false;
            ForgetStreet();
            StopFollowing();
            _visit?.Dispose();
            _home?.Dispose();
            Time.timeScale = 1;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        /// <summary>What's on the pause screen, top to bottom. Each has a picture's name, for when there are pictures.</summary>
        List<(Rect area, string label, string icon, System.Action act)> PauseButtons()
        {
            var all = new List<(Rect, string, string, System.Action)>();
            void Add(string label, string icon, System.Action act) => all.Add((new Rect(Gui.Width / 2 - 150, 292 + all.Count * 54, 300, 46), label, icon, act));
            Add("Back to it", "resume", () => SetPaused(false));
            Add("Settings", "settings", () => _settings = SettingsScreen.Open());
            Add(BugScreen.Label, null, () => _bug = BugScreen.Open("The pause screen", false));
            // Nobody gets changed halfway through a job.
            if (_robbing == null && !Tapes) Add("Outfits", "outfits", () => _outfits = OutfitScreen.Open(_home));
            if (CanGoBuild) Add("Build", "build", GoBuild);
            if (!OnFirstJob && _home != null && (Walker ? Walker.CanOpenCrew : _atHome && _visit == null && !Busy)) Add("Crew", "crew", () =>
            {
                SetPaused(false);
                if (Walker) Walker.OpenCrew();
                else OpenCrewAtHome();
            });
            if (_first != null && _first.At is not (FirstNight.Stage.Done or FirstNight.Stage.Note)) Add("Skip the intro", null, SkipFirstNight);
            if (_home != null && !OnFirstJob) Add("Report a player", null, () => _report = ReportScreen.Open(_home, Passersby, Walker ? Street : null, CrewEyes, LotInside));
            if (_admin != null) Add("Admin options", "admin", () => ShowAdmin(false));
            if (_robbing == null || _job == null) Add("Main menu", "go_out", BackToStart); // on a job, that's giving up
            // Walking out on a robbery is dying in there, so it asks twice.
            if (_robbing != null && _job != null && !_sure) Add("Give up (counts as dying)", "quit", () => _sure = true);
            else Add(_sure ? "Give up, and die in there" : "Quit", "quit", Quit);
            // Closer together when there are a lot of them, so the last one's never off the bottom.
            float apart = Mathf.Min(54, (672 - 292) / (float)all.Count);
            for (int i = 0; i < all.Count; i++) all[i] = (new Rect(Gui.Width / 2 - 150, 292 + i * apart, 300, Mathf.Min(46, apart - 4)), all[i].Item2, all[i].Item3, all[i].Item4);
            return all;
        }

        /// <summary>
        /// Back to the first screen, to go online, sign in as somebody else, or pick another server. It's a new game in place of this one,
        /// so there's nothing left over from whoever was playing. To the server it's the same as quitting.
        /// </summary>
        void BackToStart()
        {
            SetPaused(false); // or the sound stays off
            Replay.Held = true; // the last of the game can still be sent from the first screen
            ClearAway();
            if (Builder) Destroy(Builder.gameObject);
            Builder = null;
            Keys.IsOperator = false;
            PictureFrame.Source = null;
            Skins.Wear("", "", "", "");
            Destroy(gameObject);
            new GameObject("Prototype").AddComponent<Prototype>();
        }

        /// <summary>
        /// The same from anywhere, whatever's open: everything goes, and the game's scene starts over. It's for when the server has stopped. (ClosingBanner)
        /// </summary>
        public static void BackToMenu()
        {
            Time.timeScale = 1;
            AudioListener.pause = false;
            Replay.Held = true;
            Keys.IsOperator = false;
            PictureFrame.Source = null;
            Skins.Wear("", "", "", "");
#if UNITY_EDITOR
            var usual = new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single);
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode("Assets/WhileYouWereOut/Prototype.unity", usual); // the editor's own list has another one first
#else
            UnityEngine.SceneManagement.SceneManager.LoadScene(0);
#endif
        }

        static Rect WaitingAt(int which) => new Rect(Gui.Width / 2 - 215 + which * 220, 366, 210, 44);

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || _start || _wall || _settings || _report || _bug || _outfits) return; // the last five have the whole screen
            GUI.depth = -1;
            Gui.Begin();
            float w = Gui.Width;
            if (!_waitingEyes) Jolt.Draw(w);
            if (_waitingEyes) DrawWaiting(w);
            else if (Walker) DrawStreet(w);
            else if (_atHome && !Lookout) DrawHome(w);
            else if (!Tapes && !Builder && !Lookout) DrawPlaying(w);
            Rect? talk = Builder && !Builder.HasScreen ? Builder.TalkSpot : (Rect?)null; // out of the way of what's there to click
            if (_first != null && !_waitingEyes && !_paused)
            {
                if (Builder && !Builder.HasScreen) _first.DrawNote(Builder.House, Builder.NoteSpot);
                _first.Draw(w, talk);
            }
            if (_tips != null && !_waitingEyes && !_paused && _first?.IsTalking != true) _tips.Draw(w, talk);
            if (_noticeLeft > 0 && !_waitingEyes && _notice != null) DrawNotice(w);
            if (SeesInvites && (Walker ? !Walker.Aiming && !Walker.Flying : _atHome || _guest)) _crew.DrawMates(Passersby, CrewEyes ? CrewEyes.transform.position : Vector3.zero);
            if (Walker || Player) DrawLeash(w);
            if (Walker && Passersby && Passersby.Wanted && !Passersby.InTheirSight) Gui.Text(new Rect(0, 140, w, 36), "Out of sight", 26, Gui.Ink, TextAnchor.MiddleCenter, true);
            _finder.Pick = _pick?.On(Street);
            if (SeesCompass) _finder.Draw(w, Street, SeesCrew ? Passersby : null, CrewEyes, WhereVan());
            if (SeesCrew)
            {
                TalkWheel.DrawSaid(w, Passersby, CrewEyes);
                _talk.Draw(w, CanTalk);
            }
            if (SeesInvites) _crew.Draw(Tapes ? 374 : w / 2, Tapes ? 376 : _noticeLeft > 0 ? 190 : 86, !Tapes); // at the tapes, low on the TV
            if (!_paused && !_waitingEyes && (Walker || _atHome && !Lookout)) _admin?.DrawNames(w, Walker ? Walker.Eyes : Player.Eyes);
            DrawCurtain(w);
            if (!_paused) return;
            if (_admin?.Open == true)
            {
                _admin.Draw(w);
                return;
            }
            Gui.Fill(new Rect(0, 0, w, 720), new Color(0, 0, 0, 0.7f));
            Gui.Text(new Rect(0, 206, w, 50), "Paused", 36, Gui.Ink, TextAnchor.MiddleCenter, true);
            if (_robbing != null && _job != null) Gui.Text(new Rect(0, 254, w, 26), "They won't wait for you. Quitting counts as dying in there.", 17, Gui.Bad, TextAnchor.MiddleCenter, _sure);
            foreach (var (area, label, icon, _) in PauseButtons()) Gui.Button(area, label, 19, icon: icon, main: label == BugScreen.Label);
            Gui.Text(new Rect(24, 680, 600, 24), _who != null ? "Signed in as " + _who : "Offline", 15, Gui.Dim);
            Gui.Text(new Rect(0, 680, w - 24, 24), "Version " + Application.version, 15, Gui.Dim, TextAnchor.UpperRight);
        }

        void DrawWaiting(float w)
        {
            if (_retry == null && Time.unscaledTime < _quietTill) return;
            Gui.Text(new Rect(0, 320, w, 34), _waitingFor, 22, Gui.Ink, TextAnchor.MiddleCenter, true);
            if (_retry == null) return;
            Gui.Button(WaitingAt(0), "Try again", 18);
            Gui.Button(WaitingAt(1), "Play offline", 18);
        }

        void DrawStreet(float w)
        {
            if (_album && _album.Open)
            {
                _album.Draw(w);
                if (_album.Count > 1) Hints.Row(w, 1, Act.LastTool, "back", Act.NextTool, "next");
                return;
            }
            if (Walker.Shade > 0) Gui.Fill(new Rect(0, 0, w, 720), new Color(0, 0, 0, Walker.Shade));
            if (Walker.Shade >= 1) return;
            if (Walker.InCell is { } cell)
            {
                Gui.Text(new Rect(0, 40, w, 44), $"{cell.seconds / 60}:{cell.seconds % 60:00}", 34, Gui.Ink, TextAnchor.MiddleCenter, true);
                Gui.Text(new Rect(0, 82, w, 28), $"${cell.less:n0} if you wait", 18, Gui.Dim, TextAnchor.MiddleCenter, true);
            }
            if (Walker.Flying) DrawDrone(w);
            if (Walker.Aiming)
            {
                DrawViewfinder(w);
                if (!Walker.Flying) Hints.Row(w, 1, Act.Swing, "snap", Act.Light, Walker.Dark ? Walker.FlashOn ? "flash off" : "flash on" : null, Act.Photos, "roll");
                return;
            }
            if (Walker.Flying || Walker.Board || Walker.Paper || Walker.Phone) return; // these have the whole screen
            Gui.Text(new Rect(w - 328, 22, 300, 30), TownClock.Show(Hour), 22, Gui.Ink, TextAnchor.UpperRight, true);
            if (Walker.Nearby != null) Gui.Text(new Rect(w - 628, 52, 600, 26), Walker.Nearby.Taped ? $"{Walker.Nearby.Label}, taped off by the police" : Walker.Nearby.IsMine ? Walker.Nearby.Label : Walker.Nearby.IsMyShop ? $"{Walker.Nearby.Label}, {Walker.Nearby.House.Business?.Hours(Hour) ?? "nothing built yet"}" : Walker.Nearby.Closed != null ? $"{Walker.Nearby.Label}, {Walker.Nearby.Closed}" : Walker.Nearby.CanRob ? $"{Walker.Nearby.Label}, {(Walker.Nearby.House.Business is { } shop ? shop.Hours(Hour) + ", " : "")}police in about {Minutes(Mathf.RoundToInt(Police.Average(Street.NumberOf(Walker.Nearby), Walker.Nearby.House.Business != null) * (_home?.Police ?? 1)) + (Walker.Nearby.Filmed.Count > 0 ? Walker.Nearby.Casing.Seconds(Walker.Nearby.Filmed) : 0))}{(Walker.Nearby.Insured ? ", just moved in, mostly insured" : "")}" : Walker.Nearby.Label + ", nothing to rob yet", 17, Gui.Dim, TextAnchor.UpperRight);
            if (_home != null) Gui.Text(new Rect(w - 328, 78, 300, 26), _home.Purse.CashText + (_home.Purse.Debt > 0 ? $"   owe ${_home.Purse.Debt:n0}" : ""), 17, Gui.Accent, TextAnchor.UpperRight, true);
            if (Walker.AtStorage && _home != null) Gui.Text(new Rect(w - 628, 52, 600, 26), !Street.Storage.IsMine ? "Self storage" : Street.YardAt(Walker.Feet) == Street.Storage ? $"Self storage, yours is number {Street.Storage.Number}" : "Self storage, yours is at the other lot", 17, Gui.Dim, TextAnchor.UpperRight);
            int inVan = _home == null ? 0 : _home.Purse.InVan + _home.CrewHaul;
            if (inVan > 0) Gui.Text(new Rect(w - 328, 104, 300, 26), $"{inVan} in the van", 17, Gui.Dim, TextAnchor.UpperRight);
            if (_home?.Bounty > 0) Gui.Text(new Rect(28, 680, 400, 24), $"${_home.Bounty:n0} on your head", 16, Gui.Bad);
            if (Walker.HasScreen || SelfView.IsEmoting) return;
            if (Walker.Looking != null)
            {
                Gui.Text(new Rect(0, 400, w, 30), Walker.Looking, 20, Gui.Ink, TextAnchor.MiddleCenter, true);
                KeyCaps.Line(new Rect(0, 428, w, 30), Walker.LookingDetail, 17, Gui.Accent, TextAnchor.MiddleCenter);
            }
            if (!Walker.InVan && !SelfView.IsUp) Gui.Fill(new Rect(w / 2 - 2, 358, 4, 4), new Color(1, 1, 1, 0.75f));
            // Under whatever they're looking at, which now and then has something to press as well, like a shop's door.
            float y = Walker.InVan ? 600 : Walker.Looking == null ? 400 : string.IsNullOrEmpty(Walker.LookingDetail) ? 430 : 458;
            if (Walker.Prompt != null) KeyCaps.Line(new Rect(0, y, w, 30), KeyCaps.Of(Act.Use) + Walker.Prompt, 20, Gui.Ink, TextAnchor.MiddleCenter, true);
            if (Walker.OtherPrompt != null) KeyCaps.Line(new Rect(0, y + 28, w, 30), KeyCaps.Of(Act.Other) + Walker.OtherPrompt, 20, Gui.Accent, TextAnchor.MiddleCenter, true);
            if (Walker.ToolPrompt != null) KeyCaps.Line(new Rect(0, y + 56, w, 30), WithSwing(Walker.ToolPrompt), 20, Gui.Ink, TextAnchor.MiddleCenter, true);
            if (Walker.HoldProgress > 0)
            {
                Gui.Fill(new Rect(w / 2 - 80, y + 92, 160, 5), new Color(0, 0, 0, 0.5f));
                Gui.Fill(new Rect(w / 2 - 80, y + 92, 160 * Walker.HoldProgress, 5), Gui.Accent);
            }
            bool casable = Walker.Nearby != null && !Walker.Nearby.IsMine && !Walker.Nearby.IsMyShop && !Walker.InVan;
            if (casable) Hints.Row(w, 1, Act.Camera, "case it", Act.Photos, "photos");
            else if (_help > 0 && !Walker.InVan) Hints.Row(w, Mathf.Clamp01(_help / 2), Act.Camera, "camera", Act.Photos, "photos", Act.Light, "headlamp", Act.Drone, Walker.HasDrone ? "drone" : null);
            if (_help <= 0) return;
            var ink = Gui.Ink;
            ink.a = Mathf.Clamp01(_help / 2);
            KeyCaps.Line(new Rect(28, 26, 900, 44), $"{KeyCaps.Move}move    {KeyCaps.Of(Act.Run)}run    {KeyCaps.Of(Act.Jump)}jump    {KeyCaps.Of(Act.Use)}use", 16, ink);
        }

        /// <summary>What's on the belt, with the one in hand lit up. Just a crowbar isn't worth mentioning.</summary>
        void DrawBelt(float w)
        {
            var belt = Player.Belt;
            if (belt.Count < 2 || BreakIn.HasBothHandsFull || Player.EmptyHanded) return;
            const float size = 66, apart = 6, top = 636;
            float x = w / 2 - (belt.Count * (size + apart) - apart) / 2;
            for (int i = 0; i < belt.Count; i++, x += size + apart)
            {
                bool held = belt[i] == Player.Tool;
                var area = new Rect(x, top, size, size);
                Gui.Fill(area, held ? Gui.Accent : new Color(0, 0, 0, 0.45f));
                Gui.Fill(new Rect(x + 2, top + 2, size - 4, size - 4), held ? new Color(0.36f, 0.3f, 0.22f) : new Color(0.3f, 0.29f, 0.27f, 0.8f));
                ToolPictures.Draw(new Rect(x + 6, top + 6, size - 12, size - 12), belt[i], held ? 1 : 0.8f);
                Gui.Text(new Rect(x + 6, top + 3, 20, 18), (i + 1).ToString(), 13, held ? Gui.Accent : Gui.Ink, TextAnchor.UpperLeft, held);
                int count = Toolbelt.Count(BreakIn.Tools, belt[i]);
                if (count > 1) Gui.Text(new Rect(x, top + size - 22, size - 6, 18), "x" + count, 14, Gui.Ink, TextAnchor.LowerRight, true);
                if (held) Gui.Text(new Rect(x - 60, top - 24, size + 120, 20), Toolbelt.Find(belt[i])?.Name ?? "Crowbar", 15, Gui.Ink, TextAnchor.MiddleCenter, true);
            }
        }

        static readonly (Buff buff, string name)[] BuffNames =
        {
            (Buff.Fast, "Fast"), (Buff.Loaded, "Strong"), (Buff.Handy, "Handy"), (Buff.Quiet, "Quiet"), (Buff.NightEyes, "Night eyes"),
            (Buff.Lungs, "Lungs"), (Buff.BreathBack, "Breath"), (Buff.Unseen, "Low profile"), (Buff.QuickUp, "Tough"),
        };

        /// <summary>The snack the eat key's on, to the right of the belt, and what's working on you now and for how long. (Issue 26)</summary>
        void DrawSnack(float w)
        {
            const float size = 66, top = 636;
            float x = w - 28 - size;
            if (Player.Snack is { } snack && !BreakIn.HasBothHandsFull)
            {
                Gui.Fill(new Rect(x, top, size, size), new Color(0, 0, 0, 0.45f));
                Gui.Fill(new Rect(x + 2, top + 2, size - 4, size - 4), new Color(0.3f, 0.29f, 0.27f, 0.8f));
                ToolPictures.Draw(new Rect(x + 6, top + 6, size - 12, size - 12), snack);
                KeyCaps.Draw(new Vector2(x + 4, top + 14), 20, Keys.Name(Act.Eat), Color.white);
                int count = Toolbelt.Count(BreakIn.Tools, snack);
                if (count > 1) Gui.Text(new Rect(x, top + size - 22, size - 6, 18), "x" + count, 14, Gui.Ink, TextAnchor.LowerRight, true);
                if (Player.Pocket.Count > 1) KeyCaps.Line(new Rect(x - 70, top + size - 20, 64, 18), KeyCaps.Of(Act.NextSnack) + "next", 12, Gui.Dim, TextAnchor.LowerRight);
            }
            float y = top - 24;
            foreach (var (buff, name) in BuffNames)
            {
                if (!BreakIn.Fed(buff)) continue;
                Gui.Text(new Rect(w - 228, y, 200, 20), $"{name}  {Mathf.CeilToInt(BreakIn.FedFor(buff))}", 15, Gui.Accent, TextAnchor.MiddleRight, true);
                y -= 22;
            }
        }

        /// <summary>What gas does to you, what a mask does to your view, and how long you've got either way.</summary>
        void DrawBreath(float w)
        {
            if (BreakIn.InGas) Gui.Fill(new Rect(0, 0, w, 720), new Color(0.45f, 0.6f, 0.12f, BreakIn.MaskLeft > 0 ? 0.12f : 0.2f + 0.45f * (1 - BreakIn.Breath)));
            if (BreakIn.IsDown) Gui.Fill(new Rect(0, 0, w, 720), new Color(0, 0, 0, 0.35f));
            if (BreakIn.MaskLeft > 0)
            {
                var rubber = new Color(0.03f, 0.035f, 0.03f, 0.94f);
                const float side = 90, edge = 54, bridge = 34;
                Gui.Fill(new Rect(0, 0, w, edge), rubber);
                Gui.Fill(new Rect(0, 720 - edge / 2, w, edge / 2), rubber);
                Gui.Fill(new Rect(0, 0, side, 720), rubber);
                Gui.Fill(new Rect(w - side, 0, side, 720), rubber);
                for (int i = 0; i < 6; i++) Gui.Fill(new Rect(w / 2 - bridge * (6 - i) / 4, 720 - edge / 2 - (i + 1) * 22, bridge * (6 - i) / 2, 22), rubber); // the nose
                Gui.Text(new Rect(0, UnderCompass > 0 ? UnderCompass - 2 : 14, w, 30), $"Mask  {Mathf.CeilToInt(BreakIn.MaskLeft)}", 20, BreakIn.MaskLeft < 10 ? Gui.Bad : Gui.Ink, TextAnchor.MiddleCenter, true);
            }
            else if (BreakIn.Breath < 1)
            {
                Gui.Text(new Rect(0, 246, w, 30), BreakIn.InGas ? "Can't breathe" : "Catching your breath", 22, BreakIn.InGas ? Gui.Bad : Gui.Ink, TextAnchor.MiddleCenter, true);
                Gui.Fill(new Rect(w / 2 - 102, 282, 204, 12), new Color(0, 0, 0, 0.5f));
                Gui.Fill(new Rect(w / 2 - 100, 284, 200 * BreakIn.Breath, 8), BreakIn.InGas ? Gui.Bad : Gui.Accent);
            }
        }

        /// <summary>What they saw and left behind, to go after how they got away.</summary>
        string Missed() => Player && BreakIn.MissedValue(Player.Seen) is > 0 and var missed ? $" You saw ${missed:n0} more." : "";

        static string Minutes(float seconds) => $"{(int)seconds / 60}:{(int)seconds % 60:00}";

        /// <summary>Everyone can hear the panel counting, and when it stops, they've been called. Only someone who's cased the place knows how long they'll be.</summary>
        void DrawAlarm(float w)
        {
            if (BreakIn.AlarmAt < 0) return;
            var line = new Rect(0, Mathf.Max(UnderCompass > 0 && _help > 0 ? 110 : UnderCompass, _help > 0 ? 96 : BreakIn.MaskLeft > 0 ? 58 : 18), w, 36);
            float left = BreakIn.PoliceAt - BreakIn.Time;
            if (!BreakIn.HasCalled) Gui.Text(line, "Alarm  " + Mathf.CeilToInt(BreakIn.AlarmAt + Police.CallDelay - BreakIn.Time), 26, Gui.Accent, TextAnchor.MiddleCenter, true);
            else if (_cased && left < 3600) Gui.Text(line, "Police  " + Minutes(Mathf.Max(0, left)), 26, left < Police.SirensFor ? Gui.Bad : Gui.Ink, TextAnchor.MiddleCenter, true);
            else if (!BreakIn.HasClerk && !BreakIn.PoliceHere) Gui.Text(line, "Police called", 26, Gui.Ink, TextAnchor.MiddleCenter, true); // a clerk's call isn't one you'd hear
        }

        /// <summary>What comes back from the drone: a cheap picture, how long it's got, and how far it is.</summary>
        void DrawDrone(float w)
        {
            float lost = Mathf.Clamp01(1 - Walker.Signal * 4); // it only breaks up near the end
            for (int i = 0; i < 36; i++) Gui.Fill(new Rect(0, i * 20, w, 2), new Color(0, 0, 0, 0.1f));
            for (int i = 0; i < (int)(lost * 26); i++) Gui.Fill(new Rect(0, Random.value * 720, w, 2 + Random.value * 12), new Color(0.8f, 0.8f, 0.8f, 0.1f + lost * 0.3f));
            var low = Walker.Battery < 0.2f;
            if (!low || Time.time % 0.6f < 0.4f)
            {
                var box = new Rect(w - 120, 26, 80, 24);
                var ink = low ? Gui.Bad : Gui.Ink;
                foreach (var side in new[] { new Rect(box.x, box.y, box.width, 2), new Rect(box.x, box.yMax - 2, box.width, 2), new Rect(box.x, box.y, 2, box.height), new Rect(box.xMax - 2, box.y, 2, box.height), new Rect(box.xMax, box.y + 7, 4, 10) }) Gui.Fill(side, ink);
                Gui.Fill(new Rect(box.x + 4, box.y + 4, (box.width - 8) * Walker.Battery, box.height - 8), ink);
            }
            if (Walker.Aiming) return;
            Gui.Text(new Rect(40, 24, 400, 28), Walker.Nearby != null && !Walker.Nearby.IsMine ? Walker.Nearby.Label : "", 20, Gui.Ink, TextAnchor.UpperLeft, true);
            Hints.Row(w, 1, Act.Jump, "up", Act.Crouch, "down", Act.Camera, "camera", Act.Drone, "home");
        }

        /// <summary>Through the camera: what's worth having is marked, until you have it.</summary>
        void DrawViewfinder(float w)
        {
            void Corners(Rect r, float arm, float thick, Color color)
            {
                foreach (float x in new[] { r.xMin, r.xMax - arm })
                    foreach (float y in new[] { r.yMin, r.yMax - thick }) Gui.Fill(new Rect(x, y, arm, thick), color);
                foreach (float x in new[] { r.xMin, r.xMax - thick })
                    foreach (float y in new[] { r.yMin, r.yMax - arm }) Gui.Fill(new Rect(x, y, thick, arm), color);
            }
            float wide = Mathf.Min(w, 720 * Casing.Aspect);
            Corners(new Rect(w / 2 - wide / 2 + 50, 40, wide - 100, 640), 46, 3, Gui.Ink);
            Corners(new Rect(w / 2 - 22, 338, 44, 44), 10, 2, Gui.Dim);
            var lot = Walker.Framed;
            if (lot != null)
            {
                foreach (var subject in Walker.InFrame)
                {
                    var at = Walker.Eyes.WorldToViewportPoint(lot.ToStreet(subject.At.ToUnity()));
                    bool had = lot.Filmed.Contains(subject.Id);
                    Corners(new Rect(at.x * w - 18, (1 - at.y) * 720 - 18, 36, 36), had ? 6 : 12, had ? 1 : 3, had ? Gui.Dim : Gui.Accent);
                }
                Gui.Text(new Rect(0, 52, w, 30), $"{lot.Label}     +{Minutes(lot.Casing.Seconds(lot.Filmed))} of {Minutes(Casing.MostSeconds)}", 18, Gui.Ink, TextAnchor.MiddleCenter, true);
            }
            if (Walker.Wet > 0 && !Walker.Flying) Gui.Text(new Rect(0, 400, w, 30), $"Lens is wet  {Mathf.CeilToInt(Walker.Wet)}", 19, Gui.Bad, TextAnchor.MiddleCenter, true);
            if (Walker.PhotoNote != null && Walker.PhotoAge < 4) Gui.Text(new Rect(0, 636, w, 30), Walker.PhotoNote, 19, Gui.Ink, TextAnchor.MiddleCenter, true);
            if (Walker.PhotoAge < 0.25f) Gui.Fill(new Rect(0, 0, w, 720), new Color(1, 1, 1, 0.7f * (1 - Walker.PhotoAge / 0.25f)));
        }

        void DrawHome(float w)
        {
            if (BreakIn.Over)
            {
                Gui.Fill(new Rect(0, 0, w, 720), new Color(0, 0, 0, Mathf.Clamp01(EndDark / EndBeats.DarkDied) * 0.92f));
                DrawEnd(w, BreakIn.CauseOfDeath, BreakIn.HowItHappened ?? "By your own house.", Gui.Bad);
                return;
            }
            DrawBreath(w);
            if (Busy) return;
            if (_visit != null && _spottedFor > 0 && BreakIn.WasMade && !BreakIn.Grabbed) Gui.Text(new Rect(0, 246, w, 30), "They're robbing you! Grab them", 22, Gui.Bad, TextAnchor.MiddleCenter, true);
            if (_visit != null && BreakIn.Grabbed) Gui.Text(new Rect(0, 246, w, 30), "You've got them", 22, Gui.Accent, TextAnchor.MiddleCenter, true);
            if (!SelfView.IsUp) Gui.Fill(new Rect(w / 2 - 2, 358, 4, 4), new Color(1, 1, 1, 0.75f));
            var said = Gui.Ink;
            said.a *= Mathf.Clamp01(3 - Player.WatchingFor); // they'd be in the way of the show
            if (Player.Prompt != null) KeyCaps.Line(new Rect(0, 400, w, 30), KeyCaps.Of(Act.Use) + Player.Prompt, 20, said, TextAnchor.MiddleCenter, true);
            if (Player.Warning != null) Gui.Text(new Rect(0, 372, w, 30), Player.Warning, 20, Gui.Bad, TextAnchor.MiddleCenter, true);
            if (Player.OtherPrompt != null) KeyCaps.Line(new Rect(0, 428, w, 30), KeyCaps.Of(Act.Other) + Player.OtherPrompt, 20, said, TextAnchor.MiddleCenter, true);
            if (Player.LiftPrompt != null) KeyCaps.Line(new Rect(0, Player.OtherPrompt != null ? 456 : Player.Prompt != null ? 428 : 400, w, 30), KeyCaps.Of(Act.Lift) + Player.LiftPrompt, 20, said, TextAnchor.MiddleCenter, true);
            int lines = Player.OtherPrompt != null ? 2 : 1;
            DrawHold(w, 406 + 28 * (Player.LiftPrompt != null ? lines + 1 : lines), Time.unscaledDeltaTime);
            if (Player.WatchingPhotos && _atHome && _atHome.Photos && _atHome.Photos.Caption != null)
            {
                // On the photos channel: where and when, small, and how to flip.
                var dim = Gui.Dim;
                Gui.Text(new Rect(0, 640, w, 24), _atHome.Photos.Caption + (_atHome.Photos.Counter is string n ? "     " + n : ""), 15, dim, TextAnchor.MiddleCenter, true);
                Hints.Row(w, 1, Act.LastTool, "back", Act.NextTool, "next");
            }
            if (Player.Note != null && Player.Prompt == null)
            {
                var dim = Gui.Dim;
                dim.a *= said.a;
                Gui.Text(new Rect(0, 400, w, 30), Player.Note, 18, dim, TextAnchor.MiddleCenter);
            }
            if (_alarmLog != null)
            {
                const int most = 16;
                int from = Mathf.Max(0, _alarmLog.Count - most), shown = _alarmLog.Count - from;
                Gui.Fill(new Rect(w / 2 - 260, 60, 520, 46 + shown * 24), new Color(0.03f, 0.07f, 0.04f, 0.93f));
                for (int i = 0; i < shown; i++) Gui.Text(new Rect(w / 2 - 238, 82 + i * 24, 480, 24), _alarmLog[from + i], 17, new Color(0.45f, 1f, 0.55f));
            }
            if (_help <= 0) return;
            var ink = Gui.Ink;
            ink.a = Mathf.Clamp01(_help / 2);
            KeyCaps.Line(new Rect(0, 676, w, 26), $"{KeyCaps.Of(Act.Build)}build    {KeyCaps.Of(Act.Light)}headlamp    {KeyCaps.Pause}pause", 16, ink, TextAnchor.MiddleCenter, true);
        }

        /// <summary>The words over the dark at the end: the title, then what it means, each fading in and coming up a little.</summary>
        void DrawEnd(float w, string title, string detail, Color color)
        {
            float a = Beat(EndBeats.Title), b = Beat(EndBeats.Detail);
            color.a *= a;
            var ink = Gui.Ink;
            ink.a *= b;
            Gui.Text(new Rect(0, 300 + 12 * (1 - a), w, 60), title, 46, color, TextAnchor.MiddleCenter, true);
            Gui.Text(new Rect(0, 362 + 12 * (1 - b), w, 30), detail, 20, ink, TextAnchor.MiddleCenter);
        }

        /// <summary>The van's total, counting up.</summary>
        int Counted(int total) => Mathf.RoundToInt(total * Mathf.SmoothStep(0, 1, (EndDark - EndBeats.Detail) / EndBeats.Count));

        /// <summary>What the tool in hand would do, with the button that does it in front. The rest of what it says isn't something to press.</summary>
        static string WithSwing(string says)
        {
            string named = Keys.Name(Act.Swing) + " to ";
            if (says != null && says.StartsWith(named)) return KeyCaps.Of(Act.Swing) + char.ToUpperInvariant(says[named.Length]) + says.Substring(named.Length + 1);
            return says != null && says.StartsWith("Hold to ") ? KeyCaps.Of(Act.Swing) + says : says;
        }

        /// <summary>
        /// A line under the crosshair that fades in and out, so it doesn't flicker at the edge of reach. It waits a moment before it
        /// goes, and keeps saying what it said while it does.
        /// </summary>
        sealed class Prompt
        {
            const float In = 12, Out = 6, Waits = 0.1f;
            string _text;
            float _seen, _gone;

            public void Run(string now, float dt)
            {
                if (now != null) (_text, _gone, _seen) = (now, 0, Mathf.MoveTowards(_seen, 1, In * dt));
                else if ((_gone += dt) > Waits) _seen = Mathf.MoveTowards(_seen, 0, Out * dt);
            }

            public void Clear() => (_text, _seen, _gone) = (null, 0, 0);

            /// <summary>Draws the ones that are showing, one under another. Says where the next line would go.</summary>
            public static float Stack(float w, float y, params Prompt[] prompts)
            {
                foreach (var p in prompts)
                {
                    if (p._seen <= 0 || p._text == null) continue;
                    var ink = Gui.Ink;
                    ink.a *= p._seen;
                    KeyCaps.Line(new Rect(0, y, w, 30), p._text, 20, ink, TextAnchor.MiddleCenter, true);
                    y += 28;
                }
                return y;
            }
        }

        readonly Prompt _usePrompt = new Prompt(), _otherPrompt = new Prompt(), _toolPrompt = new Prompt();
        float _hold, _holdFlash = -1, _take, _takeBumped = -10, _counted;
        int _gained;

        /// <summary>How far through something that takes holding the key: a track, a fill that drains when you let go, and a flash when it's done.</summary>
        void DrawHold(float w, float y, float dt)
        {
            float now = Player.HoldProgress;
            if (now >= 0.999f && _hold < 0.999f)
            {
                _holdFlash = 0.12f;
                Sounds.PlayFlat("ui_click");
            }
            _hold = now > 0 ? now : Mathf.MoveTowards(_hold, 0, 4 * dt);
            _holdFlash -= dt;
            if (_hold <= 0 && _holdFlash <= 0) return;
            var track = new Rect(w / 2 - 80, y, 160, 5);
            Gui.Fill(track, new Color(0, 0, 0, 0.5f));
            Gui.Fill(new Rect(track.x, track.y, track.width * _hold, track.height), _holdFlash > 0 ? Color.white : Gui.Accent);
        }

        /// <summary>What you know you've taken, easing up to it, and swelling white for a moment when it goes up.</summary>
        void DrawTake(float w, float dt)
        {
            float known = BreakIn.KnownValue;
            if (known > _counted)
            {
                (_takeBumped, _gained) = (Time.unscaledTime, Mathf.RoundToInt(known - _counted));
            }
            _counted = known;
            _take = known < _take ? known : Mathf.Lerp(_take, known, 1 - Mathf.Exp(-8 * dt));
            if (known - _take < 0.5f) _take = known;
            if (_take <= 0) return;
            float up = Time.unscaledTime - _takeBumped;
            if (up < 0.8f && _gained > 0)
            {
                // What that was worth, rising off the crosshair.
                var gain = Gui.Accent;
                gain.a *= 1 - up / 0.8f;
                Gui.Text(new Rect(w / 2 - 100, 330 - 30 * up / 0.8f, 200, 26), $"+${_gained:n0}", 20, gain, TextAnchor.MiddleCenter, true);
            }
            float bump = Mathf.Clamp01(1 - (Time.unscaledTime - _takeBumped) / 0.2f);
            int size = Mathf.RoundToInt(24 * (1 + 0.25f * bump));
            int take = Mathf.RoundToInt(_take);
            if (take != _takeSaid) (_takeSaid, _takeWords) = (take, $"${take:n0}");
            Gui.Text(new Rect(w - 328, 676 - (size - 24), 300, size + 2), _takeWords, size, Color.Lerp(Gui.Accent, Color.white, bump), TextAnchor.UpperRight, true);
        }

        BreakIn _pocketsOf;
        int _pocketsSum;
        string _pockets;

        /// <summary>What's in your pockets, in words, or null. They're only put together again when that changes.</summary>
        string Pocketed()
        {
            int sum = 0;
            for (int i = 0; i < BreakIn.House.Loot.Count; i++)
                if (BreakIn.StateOf(EntityKind.Loot, i) == LootState.Pocketed) sum = unchecked((sum * 31 + i + 1) * 31 + BreakIn.House.Loot[i].Name.GetHashCode()); // it can turn out to be something else
            if (_pocketsOf == BreakIn && _pocketsSum == sum) return _pockets;
            (_pocketsOf, _pocketsSum) = (BreakIn, sum);
            return _pockets = sum == 0 ? null : "Pockets: " + string.Join(", ", BreakIn.House.Loot.Where((_, i) => BreakIn.StateOf(EntityKind.Loot, i) == LootState.Pocketed).Select(l => l.Name));
        }

        int _takeSaid = -1;
        string _takeWords;

        /// <summary>What one of the police just said, if you're near enough to make it out. (docs/plan-cops.md)</summary>
        string CopTalk()
        {
            var (cop, line, at) = BreakIn.Said;
            if (BreakIn.TimesSaid == 0 || BreakIn.Over || BreakIn.Time - at > 2.5f || cop < 0 || cop >= Rules.BreakIn.MostCops || !BreakIn.IsCopOut(cop)) return null;
            string words = Rules.BreakIn.Words(line);
            return words != "" && (BreakIn.Cops[cop].Position - BreakIn.States[BreakIn.Me.Id].Position).Length() < Rules.BreakIn.CopsHeardFrom ? "\"" + words + "\"" : null;
        }

        void DrawPlaying(float w)
        {
            if (BreakIn.Over)
            {
                if (GoesOn) return;
                bool busted = BreakIn.Outcome == Outcome.Busted, died = BreakIn.Outcome == Outcome.Died || busted;
                float dark = EndDark;
                Gui.Fill(new Rect(0, 0, w, 720), new Color(0, 0, 0, Mathf.Clamp01(dark / (died ? EndBeats.DarkDied : EndBeats.DarkAway)) * 0.92f));
                if (dark < 0) return;
                bool known = _job == null || _job.Settled, cut = _job != null && _job.WasCut;
                string title = died ? BreakIn.CauseOfDeath : BreakIn.Proving ? "Proved" : _job is { WasEnded: true } ? "The job's over" : "Got away";
                string detail = _job is { ComesBack: true } ? $"Back at the van in {Mathf.CeilToInt(_job.BackIn)}." : cut && _job.WasLeft ? "Nobody gets anything." : cut ? "You lost touch with the server. It may count that as walking out." : BreakIn.Proving ? died ? (BreakIn.HowItHappened ?? "Your house beat you.") + " Change it or try again." : "Your house can go live." : busted ? Passersby && Passersby.Mates is { Length: > 0 } ? (_job != null ? "The crew keeps what's in the van. You're going downtown." : "The crew keeps what's in the van, and you get a fine.") : _job != null ? "Everything you took goes back, and you're going downtown." : "Everything you took goes back, and you get a fine." : died ? (BreakIn.HowItHappened != null ? BreakIn.HowItHappened + " Everything you took goes back." : "They found your van. Everything you took goes back.") : $"${Counted(BreakIn.StolenValue):n0} in the van." + (BreakIn.StolenValue > 0 && _home is { RobbedNewcomer: true } ? " They've only just moved in, so whatever's insured goes back." : "");
                if (_job != null && !cut && !BreakIn.Proving && BreakIn.Outcome == Outcome.Died && BreakIn.Tools.Count > 0) detail += " Your tools are on the floor in there.";
                if (known && BreakIn.Outcome == Outcome.Escaped) detail += InTheSafe();
                if (known && !cut && !BreakIn.Proving && BreakIn.Outcome == Outcome.Escaped) detail += Missed();
                DrawEnd(w, title, detail, died ? Gui.Bad : Gui.Accent);
                return;
            }

            if (UpClose) return;
            DrawBreath(w);
            DrawAlarm(w);
            if (Busy) return;
            if (!BreakIn.Proving)
            {
                bool hidden = BreakIn.IsHidden && !BreakIn.Me.Customer;
                string how = BreakIn.LetGoBy != null && _looseFor < 4 ? "A cop let the dog go. Get to the van" : BreakIn.BeatOut && BreakIn.Time - BreakIn.ChasedAt < 4 ? "\"Police. Stay where you are.\"" : BreakIn.CopHasHold && !BreakIn.Over ? "They've got you" : CopTalk() is { } talk ? talk : BreakIn.Grabbed ? "They've got you" : BreakIn.Undercover ? BreakIn.LooksBad && BreakIn.OtherIn && BreakIn.OtherSeen ? "They can see you" : "They think you're from the " + BreakIn.Company + " company" : _spottedFor > 0 && BreakIn.WasMade ? "They saw that. Run" : _spottedFor > 0 ? "They've seen you" : hidden ? "Hidden" : null;
                if (BreakIn.Undercover && how != "They can see you")
                    how = BreakIn.Checking ? "Checking. They think you're working" : BreakIn.Doubting ? "They're wondering what you're doing in here" : how;
                if (how != null) Gui.Text(new Rect(0, 210, w, 30), how, 20, how == "Hidden" || BreakIn.Undercover && how != "They can see you" && !BreakIn.Doubting ? Gui.Dim : Gui.Bad, TextAnchor.MiddleCenter, true);
                if (BreakIn.Undercover)
                {
                    KeyCaps.Line(new Rect(0, 238, w, 24), $"Work order: {BreakIn.WorkOrder}     {KeyCaps.Of(Act.Camera)}clipboard", 15, Gui.Dim, TextAnchor.MiddleCenter, true);
                    if (BreakIn.Doubt > 0.01f)
                    {
                        var bar = new Rect(w / 2 - 100, 266, 200, 6);
                        Gui.Fill(bar, new Color(0, 0, 0, 0.5f));
                        Gui.Fill(new Rect(bar.x, bar.y, bar.width * BreakIn.Doubt, bar.height), Color.Lerp(Gui.Accent, Gui.Bad, BreakIn.Doubt));
                    }
                }
            }
            if (_album && _album.Open)
            {
                _album.Draw(w);
                if (_album.Count > 1) Hints.Row(w, 1, Act.LastTool, "back", Act.NextTool, "next");
                return;
            }
            bool sits = BreakIn.Me.Seat >= 0;
            if (!SelfView.IsUp && !sits) Gui.Fill(new Rect(w / 2 - 2, 358, 4, 4), new Color(1, 1, 1, 0.75f));
            float dt = Time.unscaledDeltaTime;
            _usePrompt.Run(Player.Prompt == null ? null : KeyCaps.Of(Act.Use) + Player.Prompt, dt);
            _otherPrompt.Run(Player.OtherPrompt == null ? null : KeyCaps.Of(Act.Other) + Player.OtherPrompt, dt);
            _toolPrompt.Run(BreakIn.Proving ? null : WithSwing(Player.ToolPrompt), dt);
            float below = Prompt.Stack(w, 400, _usePrompt, _otherPrompt, _toolPrompt);
            DrawHold(w, below + 6, dt);
            if ((Player.Warning ?? Player.Leaving) is { } leaving) Gui.Text(new Rect(0, 372, w, 28), leaving, 20, Player.Warning != null ? Gui.Bad : Gui.Ink, TextAnchor.MiddleCenter, true);

            if (BreakIn.Proving && !BreakIn.Shopping)
                Gui.Text(new Rect(w - 428, 676, 400, 26), BreakIn.Checked < BreakIn.House.Loot.Count ? $"{BreakIn.Checked} of {BreakIn.House.Loot.Count} reached" : "Now get out", 24, Gui.Accent, TextAnchor.UpperRight, true);

            if (!BreakIn.Proving && !sits)
            {
                DrawBelt(w);
                DrawSnack(w);
            }

            float y = 676;
            if (BreakIn.Held >= 0)
            {
                KeyCaps.Line(new Rect(28, y, 600, 26), $"{BreakIn.House.Loot[BreakIn.Held].Name}     {KeyCaps.Of(Act.Lift)}put down", 18, Gui.Ink);
                y -= 26;
            }
            if (Pocketed() is { } pockets) Gui.Text(new Rect(28, y, 700, 26), pockets, 18, Gui.Ink);
            DrawTake(w, dt);

            if (_help <= 0) return;
            var ink = Gui.Ink;
            ink.a = Mathf.Clamp01(_help / 2);
            if (_minding)
            {
                KeyCaps.Line(new Rect(0, 676, w, 26), $"{KeyCaps.Of(Act.Build)}build", 16, ink, TextAnchor.MiddleCenter, true);
                return;
            }
            if (BreakIn.Proving) Gui.Text(new Rect(28, 72, 600, 34), "Touch everything, then get out", 22, ink, bold: true);
            string tools = Keys.OnPad ? KeyCaps.Of(Act.LastTool) + KeyCaps.Of(Act.NextTool) : KeyCaps.Of("1-8");
            KeyCaps.Line(new Rect(28, 26 + UnderCompass, 1200, 44), $"{KeyCaps.Move}move    {KeyCaps.Of(Act.Run)}run    {KeyCaps.Of(Act.Jump)}jump    {KeyCaps.Of(Act.Crouch)}crouch    {KeyCaps.Of(Act.Use)}use    {KeyCaps.Of(Act.Swing)}swing    "
                + $"{tools}tools    {KeyCaps.Of(Act.Light)}headlamp", 16, ink);
        }
    }
}
