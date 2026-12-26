using System;
using System.Collections.Generic;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>Somebody out there who's worth a look, as the neighbors on the sidewalk could see them. (docs/plan-people.md)</summary>
    public struct Spectacle
    {
        /// <summary>The same for as long as it's the same break-in, or the same person hanging around.</summary>
        public long Id;
        public Vector2 At;

        /// <summary>The lot it's on, or -1 if it's in the road.</summary>
        public int Lot;

        /// <summary>It's breaking in, carrying things out, or running somebody over. Without this it's only odd, and nobody ever calls about that.</summary>
        public bool Crime;

        /// <summary>There's no mistaking it, so it doesn't take them any time to be sure.</summary>
        public bool Plain;

        /// <summary>The police know already.</summary>
        public bool Told;

        /// <summary>They've got something raised to hit with, and a light on.</summary>
        public bool Armed, Lit;

        /// <summary>It's going on in a shop, for whoever's in there with them.</summary>
        public bool Inside;

        /// <summary>The player whose face is showing, or 0 if there's no telling who it is. (Memories)</summary>
        public long Who;

        /// <summary>They're only going by, so nobody looks twice but somebody who knows them.</summary>
        public bool Passing;
    }

    /// <summary>What there is around the neighbors, for whoever's running them to fill in.</summary>
    public sealed class Surroundings
    {
        public IReadOnlyList<Spectacle> Sights = Array.Empty<Spectacle>();

        /// <summary>Anybody who could stand in their way.</summary>
        public IReadOnlyList<Vector2> InTheWay = Array.Empty<Vector2>();
        public bool IsDark;
        public Func<Vector2, Vector2, bool> IsHidden = (_, _) => false, IsFenced = (_, _) => false;
        public Func<Vector2, bool> IsSolid = _ => false;

        /// <summary>Whether there's a wall between two spots, or a fence too high to see over. Two people in the same shop can see each other.</summary>
        public static bool Hidden(Vector2 from, Vector2 to, Func<Vector2, bool> isSolid, Func<Vector2, Vector2, bool> isFenced)
        {
            if (Road.LotAround(from) is >= 0 and var lot && lot == Road.LotAround(to) && isSolid(from) && isSolid(to)) return false;
            if (StreetChases.Hidden(from, to, isSolid)) return true;
            int steps = Math.Max(1, (int)(Vector2.Distance(from, to) / 0.8f));
            for (int i = 0; i < steps; i++)
                if (isFenced(Vector2.Lerp(from, to, i / (float)steps), Vector2.Lerp(from, to, (i + 1f) / steps))) return true;
            return false;
        }

        /// <summary>How many seconds of their own timetable they are from their own front door, going back the way they came, and going on. Null if there's no going home.</summary>
        public Func<int, (float back, float on)?> Home = _ => null;

        /// <summary>Where to stand at the payphone, and where the phone itself is.</summary>
        public Vector2? Phone, Booth;

        /// <summary>What somebody knows about a player. (Memories)</summary>
        public Func<int, long, Knowing> Remembers = (_, _) => Knowing.Nothing;
    }

    // What they do about a burglar. There's a short list, and the first thing on it that's true is what they do:
    //   1. They're knocked down, soaked, or getting over it.
    //   2. They're in danger, so they get away from it.
    //   3. They've seen a crime, and do what their kind does: call, hide, or fight.
    //   4. Something's odd, or it's somebody they know about, so they stop and watch.
    //   5. They get on with their day.
    // Once somebody's seen a burglar's face, anything odd the same person does later is as good as a crime to them. (Memories)
    public sealed partial class Bystanders
    {
        /// <summary>How many of them do anything about a crime, from 0, for nobody, up to 1. It's the one place to turn it down, or off.</summary>
        public float Nosy = 1;

        /// <summary>How far they can see somebody, in meters: by day, in the dark, and in the dark with a light on. And something that's only odd.</summary>
        public const float SeesByDay = 26, SeesInDark = 9, SeesLight = 18, SeesOdd = 14;

        /// <summary>Seconds until they're sure, and on the phone.</summary>
        public const float SureAfter = BreakIn.SureAfter, Dials = BreakIn.Dials;

        const float Corner = 0.25f, FromArms = 3.5f, WalkOver = 3.4f, FaceToFace = 1.5f, ShoutsEvery = 4, LosesInterest = 8, FightsFor = 45, Forgets = 45;
        const float PhoneWithin = 70, HomeWithin = 60, StoodInFront = 1.3f, LosesNerve = 3, GivesUpAfter = 45, FarOff = 2;

        /// <summary>They're on their feet, and can do as they like.</summary>
        public static bool IsUp(Does doing) => doing <= Does.Flee || doing > Does.Indoors;

        /// <summary>Somebody a player could shove: on their way to call the police, or in the way.</summary>
        public static bool IsWitness(Does doing) => doing is Does.ToPhone or Does.Calls or Does.Confronts;

        /// <summary>The ones who live here are the same out here as they are at home. It's always the same person, so it can be learned.</summary>
        public static Temper TemperOf(int id)
        {
            if (id < 0 && id > -100000) return Residents.TemperOf(-1 - id);
            double roll = new Luck(id, 57).Next();
            return roll < 0.6 ? Temper.Calls : roll < 0.8 ? Temper.Hides : Temper.Fights;
        }

        static bool LivesOn(int id, int lot) => lot >= 0 && id == Lives.IdOf(lot);

        readonly Dictionary<long, int> _callers = new Dictionary<long, int>(), _fighters = new Dictionary<long, int>();
        readonly HashSet<long> _told = new HashSet<long>();
        readonly List<(int who, long what, float at)> _dialing = new List<(int, long, float)>();
        readonly List<(int who, long what, bool fromHome)> _calls = new List<(int, long, bool)>();
        readonly List<int> _wentHome = new List<int>();
        readonly List<(int lot, Vector2 at)> _shouts = new List<(int, Vector2)>();
        readonly List<(int who, long player)> _faces = new List<(int, long)>();

        static List<T> Take<T>(List<T> list)
        {
            var taken = new List<T>(list);
            list.Clear();
            return taken;
        }

        /// <summary>Whoever's got through to the police since the last time this was asked, and which crime it was about.</summary>
        public List<(int who, long what, bool fromHome)> TakeCalls() => Take(_calls);

        /// <summary>Whoever's run home and shut the door behind them.</summary>
        public List<int> TakeWentHome() => Take(_wentHome);

        /// <summary>Whoever's got a good look at the face of somebody they'd seen at it, and whose it was.</summary>
        public List<(int who, long player)> TakeFaces() => Take(_faces);

        /// <summary>Everything that's been shouted about a burglar, for the whole street to hear.</summary>
        public List<(int lot, Vector2 at)> TakeShouts() => Take(_shouts);

        /// <summary>Whether they can really see it: close enough, in front of them, and with nothing in the way.</summary>
        static bool Sees(Person who, in Spectacle it, Surroundings around)
        {
            var way = it.At - who.At;
            float far = way.Length();
            if (far > (!it.Crime ? Math.Min(SeesOdd, around.IsDark ? SeesInDark : SeesOdd) : !around.IsDark ? SeesByDay : it.Lit ? SeesLight : SeesInDark)) return false;
            if (far < (it.Plain ? 3 : 1)) return true; // they can hardly miss it, and it might have happened to them
            float turn = who.Yaw * MathF.PI / 180;
            return Vector2.Dot(way / far, new Vector2(MathF.Sin(turn), MathF.Cos(turn))) > Corner && !around.IsHidden(who.At, it.At);
        }

        /// <summary>Works out what they can see, and how sure they are of it.</summary>
        void Watch(Person who, Surroundings around, float dt)
        {
            Spectacle? crime = null, odd = null;
            foreach (var it in around.Sights)
            {
                var known = it.Who == 0 ? Knowing.Nothing : around.Remembers(who.Id, it.Who);
                if (it.Passing && known == Knowing.Nothing) continue;
                bool wrong = it.Crime || !it.Passing && known == Knowing.Saw; // they know what that one's up to
                // Somebody at their own house isn't something to phone about. They walk in on it.
                if (who.Knows.Contains(it.Id) || LivesOn(who.Id, it.Lot) || who.Case != 0 && wrong && it.Id != who.Case && who.IsSure || !Sees(who, it, around)) continue;
                ref var best = ref odd;
                if (wrong) best = ref crime;
                if (best is not { } had || Vector2.Distance(it.At, who.At) < Vector2.Distance(had.At, who.At)) best = it;
            }
            if (crime is { } seen)
            {
                if (who.Case != seen.Id) (who.Case, who.Sure) = (seen.Id, 0);
                (who.CaseAt, who.CaseLot, who.CaseTold, who.CaseInside, who.SawIt, who.SeesIt) = (seen.At, seen.Lot, seen.Told, seen.Inside, _time, true);
                who.Sure = seen.Plain ? SureAfter : who.Sure + dt;
                if (who.IsSure && seen.Crime && seen.Who != 0 && who.Face != (seen.Id, seen.Who) && Vector2.Distance(seen.At, who.At) < Memories.KnowsFace)
                {
                    who.Face = (seen.Id, seen.Who);
                    _faces.Add((who.Id, seen.Who));
                }
                if (seen.Armed && Vector2.Distance(seen.At, who.At) < FromArms && who.Doing != Does.Flee)
                {
                    if (TemperOf(who.Id) == Temper.Fights) Settle(who); // not against that
                    Scare(who, seen.At, seen.Id);
                    return;
                }
                if (who.Doing == Does.Walk && !who.IsSure) StopAndLook(who, seen.At, seen.Id, SureAfter + 1);
                if (who.Doing == Does.Stare && who.What == seen.Id) who.Look = seen.At;
                return;
            }
            who.SeesIt = false;
            if (who.Case != 0 && !who.IsSure && (who.Sure -= dt / 2) <= 0 || _time - who.SawIt > Forgets && who.Doing is Does.Walk or Does.Stare) Settle(who, knows: false);
            if (!(odd is { } strange) || who.Doing != Does.Walk || !who.Knows.Add(strange.Id)) return;
            // Whoever hid from them the first time turns around, without a word.
            if (strange.Passing && TemperOf(who.Id) == Temper.Hides && around.Remembers(who.Id, strange.Who) == Knowing.Saw) Scare(who, strange.At, strange.Id, quietly: true);
            else StopAndLook(who, strange.At, strange.Id, new Luck(who.Id ^ strange.Id * 31, 58).Next(3, 6));
        }

        static void StopAndLook(Person who, Vector2 at, long what, float lasts) => (who.Doing, who.For, who.Lasts, who.Look, who.What) = (Does.Stare, 0, lasts, at, what);

        /// <summary>They've done what they're going to do about it, or somebody's put them off it. Then it's anybody else's to deal with.</summary>
        void Settle(Person who, bool knows = true)
        {
            if (who.Case == 0) return;
            if (knows) who.Knows.Add(who.Case);
            LetGo(who);
            (who.Case, who.Sure, who.SeesIt) = (0, 0, false);
        }

        void LetGo(Person who)
        {
            if (_callers.TryGetValue(who.Case, out int calls) && calls == who.Id) _callers.Remove(who.Case);
            if (_fighters.TryGetValue(who.Case, out int fights) && fights == who.Id) _fighters.Remove(who.Case);
        }

        /// <summary>They're sure of what they've seen, so they do what their kind does.</summary>
        void ActOn(Person who, in Townsperson one, Surroundings around)
        {
            if (new Luck(who.Id ^ who.Case * 31, 59).Next() >= Nosy)
            {
                Settle(who);
                return;
            }
            float home = float.MaxValue;
            bool on = false;
            if (around.Home(who.Id) is { } way)
            {
                on = way.on < way.back;
                home = Math.Min(way.on, way.back) * one.Pace / Runs;
                if (home > HomeWithin) home = float.MaxValue;
            }
            void GoHome(Does to) => (who.Doing, who.For, who.ByRoute, who.GoesOn, who.Held) = (to, 0, true, on, 0);
            switch (TemperOf(who.Id))
            {
                case Temper.Calls:
                    float phone = around.Phone is { } booth && Vector2.Distance(booth, who.At) is var far && far < PhoneWithin ? far / Runs : float.MaxValue;
                    bool free = !who.CaseTold && !_told.Contains(who.Case) && (!_callers.TryGetValue(who.Case, out int by) || by == who.Id);
                    if (free && Math.Min(home, phone) < float.MaxValue)
                    {
                        _callers[who.Case] = who.Id;
                        if (home <= phone) GoHome(Does.ToPhone);
                        else (who.Doing, who.For, who.ByRoute, who.Goal, who.Held) = (Does.ToPhone, 0, false, around.Phone.Value, 0);
                    }
                    else if (who.CaseInside && home < float.MaxValue) GoHome(Does.ToHide);
                    else
                    {
                        // Somebody else has it, or there's no phone. If whoever has it gets stopped, it's theirs to do after all.
                        StopAndLook(who, who.CaseAt, who.Case, 5);
                        who.Again = _time + 5;
                        if (who.CaseTold || ++who.Waits > 4) Settle(who);
                    }
                    break;
                case Temper.Hides:
                    var (from, what) = (who.CaseAt, who.Case);
                    if (home < float.MaxValue) GoHome(Does.ToHide);
                    else
                    {
                        Settle(who);
                        Scare(who, from, what);
                    }
                    break;
                default:
                    if (who.CaseLot < 0 || who.CaseInside)
                    {
                        // Whoever it was has driven off, or there's a counter between them, so all they can do is shout.
                        (who.Doing, who.For, who.Lasts, who.Look) = (Does.Fume, 0, Fumes, who.CaseAt);
                        who.Yells++;
                        Settle(who);
                    }
                    else if (_fighters.TryGetValue(who.Case, out int fights) && fights != who.Id)
                    {
                        StopAndLook(who, who.CaseAt, who.Case, 6);
                        Settle(who);
                    }
                    else
                    {
                        _fighters[who.Case] = who.Id;
                        (who.Doing, who.For, who.Shouted) = (Does.Confronts, 0, _time - ShoutsEvery + 0.5f);
                    }
                    break;
            }
        }

        /// <summary>Whatever they've set about because of it. True if that's what they're doing.</summary>
        bool Carry(Person who, in Townsperson one, Vector2 on, Surroundings around, float dt)
        {
            switch (who.Doing)
            {
                case Does.ToPhone or Does.ToHide when who.ByRoute:
                {
                    float off = who.Off.Length(), yaw = who.GoesOn ? one.Yaw : (one.Yaw + 180) % 360;
                    if (IsHeld(who, yaw, around, dt)) return true;
                    who.Late += who.GoesOn ? dt * (1 - Runs / one.Pace) : dt * (1 + Runs / one.Pace);
                    (who.Yaw, who.Speed) = (yaw, one.Speed > 0 ? Runs : 0);
                    who.Off = off <= WalksBack * dt ? Vector2.Zero : who.Off * (1 - WalksBack * dt / off);
                    return true;
                }
                case Does.ToPhone:
                {
                    var way = who.Goal - who.At;
                    if (IsHeld(who, Route.YawOf(way), around, dt)) return true;
                    Step(who, on, who.Goal, Runs, around, dt);
                    if (Vector2.Distance(who.Goal, who.At) < 0.8f) (who.Doing, who.For, who.Look) = (Does.Calls, 0, around.Booth ?? who.At + way);
                    else if (who.For > GivesUpAfter) GoBack(who);
                    return true;
                }
                case Does.Calls:
                    Idle(who, dt);
                    if (who.For < Dials) return true;
                    _calls.Add((who.Id, who.Case, false));
                    _told.Add(who.Case);
                    GoBack(who);
                    return true;
                case Does.Confronts:
                    if (Vector2.Distance(who.CaseAt, who.At) > FaceToFace) Step(who, on, who.CaseAt, WalkOver, around, dt);
                    else
                    {
                        who.Look = who.CaseAt;
                        Idle(who, dt);
                    }
                    if (who.SeesIt && _time - who.Shouted >= ShoutsEvery)
                    {
                        who.Shouted = _time;
                        who.Yells++;
                        _shouts.Add((who.CaseLot, who.At));
                    }
                    if (who.For > FightsFor || _time - who.SawIt > LosesInterest) GoBack(who);
                    return true;
                case Does.Returns:
                    Step(who, on, on, who.Hurries ? Runs : one.Pace, around, dt);
                    // Anybody who's got themselves stuck gets there regardless.
                    if (Vector2.Distance(on, who.At) < 0.6f || who.For > GivesUpAfter) (who.Doing, who.For) = (Does.Walk, 0);
                    return true;
                default: return false;
            }
        }

        static bool Idle(Person who, float dt)
        {
            who.Late += dt;
            who.Speed = 0;
            if (Vector2.Distance(who.Look, who.At) > 0.1f) who.Yaw = Route.YawOf(who.Look - who.At);
            return true;
        }

        void GoBack(Person who)
        {
            Settle(who);
            (who.Doing, who.For, who.Hurries) = (Does.Returns, 0, false);
        }

        /// <summary>One step toward somewhere that isn't on their way, around whatever's between.</summary>
        static void Step(Person who, Vector2 on, Vector2 to, float speed, Surroundings around, float dt)
        {
            who.Late += dt;
            var (at, yaw) = (who.At, who.Yaw);
            StreetChases.Walk(ref at, ref yaw, who.Around.Toward(at, to, dt, around.IsSolid, around.IsFenced), speed, dt, around.IsSolid, around.IsFenced);
            who.Speed = Vector2.Distance(at, who.At) > 0.3f * speed * dt ? speed : 0;
            (who.At, who.Yaw, who.Off) = (at, yaw, at - on);
        }

        /// <summary>Somebody's standing right in front of them. They won't go around, and it doesn't take long to put them off altogether.</summary>
        bool IsHeld(Person who, float yaw, Surroundings around, float dt)
        {
            float turn = yaw * MathF.PI / 180;
            var ahead = new Vector2(MathF.Sin(turn), MathF.Cos(turn));
            foreach (var at in around.InTheWay)
            {
                var way = at - who.At;
                if (way.Length() > StoodInFront || Vector2.Dot(way, ahead) < 0.35f * way.Length()) continue;
                (who.Yaw, who.Look) = (yaw, at);
                Idle(who, dt);
                if ((who.Held += dt) < LosesNerve) return true;
                long what = who.Case;
                Settle(who);
                Scare(who, at, what);
                return true;
            }
            who.Held = Math.Max(0, who.Held - dt / 2);
            return false;
        }

        /// <summary>They get away from it, whichever way that is. Anybody who's gone off across a yard runs back to the sidewalk.</summary>
        static void Scare(Person who, Vector2 from, long what, bool quietly = false)
        {
            var luck = new Luck(who.Id ^ what * 31, 60);
            if (!quietly && Vector2.Distance(from, who.At) < 7) who.Yells++;
            if (who.Off.Length() > FarOff)
            {
                (who.Doing, who.For, who.Hurries) = (Does.Returns, 0, true);
                return;
            }
            (who.Doing, who.For, who.Look, who.What, who.Lasts) = (Does.Flee, 0, from, what, luck.Next(4, 7));
            who.Runs = AwayFrom(who.At, from);
        }

        static int AwayFrom(Vector2 at, Vector2 from)
        {
            float turn = Road.YawAt(Road.From(at.X, at.Y).along) * MathF.PI / 180;
            return Vector2.Dot(at - from, new Vector2(MathF.Sin(turn), MathF.Cos(turn))) < 0 ? -1 : 1;
        }

        /// <summary>Whoever was running home and isn't out here any more has got there.</summary>
        void SeeWhoGotHome(HashSet<int> outside)
        {
            foreach (var who in _people.Values)
            {
                if (who.Doing is not (Does.ToPhone or Does.ToHide) || !who.ByRoute || outside.Contains(who.Id)) continue;
                if (who.Doing == Does.ToPhone) _dialing.Add((who.Id, who.Case, _time + Dials)); // and it stays theirs to do
                else LetGo(who);
                _wentHome.Add(who.Id);
                who.Knows.Add(who.Case);
                (who.Doing, who.Late, who.Off, who.Case, who.Sure, who.Here) = (Does.Walk, 0, Vector2.Zero, 0, 0, false);
            }
            for (int i = _dialing.Count - 1; i >= 0; i--)
            {
                var (id, what, at) = _dialing[i];
                if (_time < at) continue;
                _dialing.RemoveAt(i);
                _callers.Remove(what);
                _calls.Add((id, what, true));
                _told.Add(what);
            }
        }

        /// <summary>The call never went through, so it's still anybody's to make.</summary>
        public void NobodyAnswered(long what) => _told.Remove(what);

        /// <summary>Somebody's shoved them. They go down, and that's the end of whatever they were going to do about it. False if they're down already, or not a witness.</summary>
        public bool Shove(int id, Vector2 from)
        {
            if (!(Find(id) is { Here: true } who) || !IsWitness(who.Doing)) return false;
            Settle(who);
            var way = who.At - from;
            return Knock(id, from, way.Length() > 0.05f ? way / way.Length() * 3 : Vector2.Zero);
        }
    }
}
