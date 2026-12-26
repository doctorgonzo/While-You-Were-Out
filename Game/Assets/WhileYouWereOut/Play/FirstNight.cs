using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Somebody's first ten minutes: rob an easy house, build one, go out, come home to a tape of one of ours robbing it,
    /// and sell what you took from the first one.
    /// Nothing stops to explain. The man on the phone talks while you get on with it, and there's a note on the fridge.
    /// </summary>
    public sealed class FirstNight
    {
        public enum Stage { Job = 0, Build = 1, Out = 2, Tape = 3, Done = 4, Sell = 5, Note = 6 } // Sell comes before Done, but Done was already saved on everybody's PC as 4. Note is only for whoever skipped the rest

        /// <summary>The hour of the first job. It's always night for that.</summary>
        public const float Hour = 22.5f;
        const float LongEnough = 40, FarEnough = 34;

        readonly string _key;
        readonly Queue<(string line, float wait)> _toSay = new Queue<(string, float)>();
        readonly HashSet<string> _said = new HashSet<string>();
        string _line;
        float _lineLeft, _gap, _away;
        Amateur _amateur;
        int _ticked = -1;
        bool _toldToBuild;

        public Stage At { get; private set; }

        OnlineHouse _home; // null offline, where there's nobody to call
        bool _online => _home != null;

        FirstNight(string key, Stage at) => (_key, At) = (key, at);

        /// <summary>Null for anybody who's been here before. A new player is one with nothing on their lot.</summary>
        public static FirstNight For(OnlineHouse home)
        {
            string key = "FirstNight." + (home?.Id ?? "offline");
            int at = PlayerPrefs.GetInt(key, -1);
            if (at < 0)
            {
                bool isNew = home != null ? home.House.Floors.Count == 0 && home.House.Edges.Count == 0 : Builder.NothingSaved;
                at = isNew ? 0 : (int)Stage.Done;
                PlayerPrefs.SetInt(key, at);
                if (isNew) home?.Reached("start");
            }
            return at == (int)Stage.Done || at > (int)Stage.Note ? null : new FirstNight(key, (Stage)at) { _home = home };
        }

        public void MoveOn(Stage to)
        {
            At = to;
            PlayerPrefs.SetInt(_key, (int)to);
            PlayerPrefs.Save();
        }

        /// <summary>There's a note on the fridge, whether or not he's teaching them.</summary>
        public bool HasNote => At is Stage.Build or Stage.Note;

        /// <summary>He's walking them through it, so anything else he'd have to say can wait.</summary>
        public bool Teaches => At is not (Stage.Note or Stage.Done) || IsTalking;

        /// <summary>
        /// No lessons, then. They still get a house, the note, and somewhere good to rob, or they'd be out on the street with an empty
        /// lot and no idea. True if they haven't been given the house yet.
        /// </summary>
        public bool Skip()
        {
            bool needsHouse = At == Stage.Job, needsNote = needsHouse || At == Stage.Build;
            MoveOn(needsNote ? Stage.Note : Stage.Done);
            FirstPick.Begin(_home);
            _home?.Reached("skip");
            _toSay.Clear();
            (_line, _lineLeft, _gap) = (null, 0, 0);
            if (needsNote) Say("Suit yourself. You've got a house, and what it needs is on the fridge.", 0.5f);
            return needsHouse;
        }

        // The man on the phone

        /// <summary>Says this once, however often it comes up.</summary>
        void Say(string line, float wait = 0.4f)
        {
            if (_said.Add(line)) _toSay.Enqueue((line, wait));
        }

        /// <summary>Drops whatever he was going on about, because something's happened.</summary>
        void Interrupt(string line)
        {
            if (_said.Contains(line)) return;
            _toSay.Clear();
            (_lineLeft, _line) = (0, null);
            Say(line, 0.2f);
        }

        public void Talk(float dt)
        {
            if (_line != null)
            {
                if ((_lineLeft -= dt) <= 0) (_line, _gap) = (null, 0);
                return;
            }
            if (_toSay.Count == 0) return;
            if ((_gap += dt) < _toSay.Peek().wait) return;
            _line = _toSay.Dequeue().line;
            _lineLeft = 2.2f + _line.Length * 0.052f;
            Sounds.PlayFlat("fence_mumble_0" + UnityEngine.Random.Range(1, 4));
        }

        public bool IsTalking => _line != null || _toSay.Count > 0;

        public void Draw(float w, Rect? room = null)
        {
            if (_line != null) DrawLine(w, _line, Mathf.Clamp01(_lineLeft * 3), room);
        }

        /// <summary>What he's saying, along the bottom. With room given it keeps to that, on as many lines as it takes.</summary>
        internal static void DrawLine(float w, string line, float shown, Rect? room)
        {
            float wide = Mathf.Min(w - 80, 860);
            var box = new Rect((w - wide) / 2, 536, wide, 62);
            float words = 30, needs = Gui.TallnessOf(line, wide - 36, 18) + 2;
            bool wraps = room != null || needs > words;
            if (room == null && wraps) (words, box) = (needs, new Rect(box.x, box.yMax - needs - 32, wide, needs + 32));
            if (room is { } r)
            {
                wide = Mathf.Min(r.width, 860);
                words = Gui.TallnessOf(line, wide - 36, 18) + 2;
                box = new Rect(r.center.x - wide / 2, r.yMax - words - 32, wide, words + 32);
            }
            Gui.Fill(box, new Color(0.03f, 0.03f, 0.05f, 0.72f * shown));
            var (name, ink) = (Gui.Accent, Gui.Ink);
            (name.a, ink.a) = (shown, shown);
            Gui.Text(new Rect(box.x + 18, box.y + 5, 300, 20), "On the phone", 13, name, bold: true);
            var at = new Rect(box.x + 18, box.y + 24, wide - 36, words);
            if (!wraps) Gui.Text(at, line, 18, ink);
            else Gui.Plain(at, line, 18, ink, wrap: true);
        }

        // Robbing somebody

        public void StartJob(bool again)
        {
            if (again) return;
            Say("You the new one? Good. See that house? Nobody's home until morning.", 1.5f);
            Say("They never lock the front door. Go on in and bring me something nice.");
        }

        public void OnJob(BreakIn job)
        {
            var at = job.States[job.Me.Id].Position;
            if (!job.House.IsInside(at)) return;
            Say("Pit in the middle of the floor. That's the one he wants you to see. Walk around it.", 0.1f);
            if (job.House.Plates.Count > 0 && job.StateOf(EntityKind.Plate, 0) != 0)
                Interrupt("And that's the one he didn't. Remember that when it's your house.");
            if (job.Held >= 0 || job.States.Where((s, i) => job.Entities[i].Kind == EntityKind.Loot && s.State == LootState.Pocketed).Any())
                Say(job.Held >= 0 ? "That'll do. Put it in the van, and then get in and drive." : "That'll do. Get back to the van and drive.");
        }

        /// <summary>True if that was good enough, and it's time for a house of your own.</summary>
        public bool FinishJob(BreakIn job)
        {
            if (job.Outcome != Outcome.Escaped)
            {
                Interrupt(job.CauseOfDeath == "Fell in the pit" ? "You walked into the hole. We'll call that a rehearsal. Again." : "We'll call that a rehearsal. Again.");
                _said.Remove("You walked into the hole. We'll call that a rehearsal. Again.");
                _said.Remove("We'll call that a rehearsal. Again.");
                return false;
            }
            if (job.StolenValue == 0)
            {
                Interrupt("There's nothing in the van. That's not a robbery, that's a visit. Again.");
                _said.Remove("There's nothing in the van. That's not a robbery, that's a visit. Again.");
                return false;
            }
            MoveOn(Stage.Build);
            _home?.Reached("job");
            return true;
        }

        // A house of your own

        public void StartBuilding(OnlineHouse home)
        {
            _said.Remove(Unfinished); // and he'll say it again, if they go out again
            if (_toldToBuild || At != Stage.Build) return;
            _toldToBuild = true;
            Say((home != null ? $"Nice work. There's ${home.Purse.Cash:n0} with your name on it, and a house to go with it." : "Nice work. Now you get a house of your own."), 1);
            if (HasTv) Say($"That TV you took is yours now. Put it in your own place, and you've saved ${Shop.PriceOf(Tv):n0}.");
            if (home != null && InVan > 0) Say((HasTv ? "The rest" : "What you took") + " is still in the van. It'll keep. I'll show you what to do with it later.");
            Say("Here's the thing, though. Everybody else on your street does what you just did.");
            Say("So I left you a note on the fridge.");
        }

        /// <summary>What they took is theirs, and it's waiting in storage, so the builder doesn't charge for it. The rest is in the van, to sell.</summary>
        bool HasTv => _home?.Purse != null && Tv != null && _home.Purse.Stored(Tv) > 0;

        static readonly string Tv = StandIns.FirstJob().Loot.Select(l => l.Id).FirstOrDefault(id => Appliance.Of(id) is { IsTv: true });

        (string what, string tab, string why, bool done)[] Wanted(HouseLayout h) => new[]
        {
            (HasTv ? "The TV you took" : "A TV", "Valuables", HasTv ? "It's free. No TV, no tapes" : "No TV, no tapes", h.Loot.Any(l => Appliance.Of(l.Id) is { IsTv: true })),
            ("A camera", "Security", "Aimed at the good stuff", h.Cameras.Any(c => c.Smashable)),
            ("Something worth stealing", "Valuables", "They'll head straight for it", h.Loot.Any(l => !Catalog.IsPhone(l.Id) && l.Inside == null && !l.InVault && Appliance.Of(l.Id)?.IsTv != true)),
            ("A trap they won't see", "Traps", "Between the door and the loot. A kit does it in one click", LooseWires.HasHiddenTrap(h)),
            ("An alarm panel", "Security", "Calls the police", h.HasAlarmPanel),
            ("Your phone", "Decor", "Call me to sell things", !_online || h.Loot.Any(l => Catalog.IsPhone(l.Id))), // everyone has one in storage
        }.Take(_online ? 6 : 5).ToArray(); // the phone's last

        /// <summary>The note on the fridge, with which tab to look in and what's done crossed off. Why comes up when it's pointed at.</summary>
        public void DrawNote(HouseLayout house, Rect paper)
        {
            if (!HasNote) return;
            var wanted = Wanted(house);
            int done = wanted.Count(i => i.done);
            if (_ticked >= 0 && done > _ticked) Sounds.PlayFlat("pen_write");
            _ticked = done;
            if (done == wanted.Length) Say("Now prove it. Touch everything you own, and get out alive. If you can't, it doesn't count.");
            float row = Mathf.Min(24, (paper.height - 32) / wanted.Length), y = paper.y + 26;
            paper.height = 32 + row * wanted.Length;
            int size = row < 18 ? 13 : 15;
            Gui.Fill(new Rect(paper.x + 3, paper.y + 4, paper.width, paper.height), new Color(0, 0, 0, 0.3f));
            Gui.Fill(paper, new Color(0.97f, 0.9f, 0.55f));
            Gui.Print(new Rect(paper.x + 12, paper.y + 4, paper.width - 24, 22), done == wanted.Length ? "Now press Prove it" : (_online ? "Six" : "Five") + " things, before you go:", 15, TextAnchor.MiddleLeft);
            for (int i = 0; i < wanted.Length; i++)
            {
                var (what, tab, why, isDone) = wanted[i];
                var line = new Rect(paper.x + 12, y, paper.width - 24, row);
                string said = (isDone ? "x  " : "-  ") + what;
                Gui.Print(line, said, size, TextAnchor.MiddleLeft);
                if (isDone) Gui.Fill(new Rect(line.x - 2, line.center.y, Gui.Measure(said, size).x + 6, 2), new Color(0.12f, 0.12f, 0.16f, 0.8f));
                else
                {
                    Gui.Print(line, tab, size - 2, TextAnchor.MiddleRight);
                    if (line.Contains(Gui.Pointer)) Gui.TipFor(line, why);
                }
                y += row;
            }
            Gui.Tip();
        }

        /// <summary>The house has been proved. It's only time to go out if there'll be something to see afterwards.</summary>
        public void Proved(HouseLayout house)
        {
            if (!HasNote) return;
            if (Wanted(house).FirstOrDefault(i => !i.done) is { what: { } missing })
            {
                Say($"You got out, fine. You're still missing something, though. {missing}.");
                return;
            }
            _home?.Reached("proved");
            if (At == Stage.Note)
            {
                MoveOn(Stage.Done);
                return;
            }
            MoveOn(Stage.Out);
            Say("You got out of your own house. You'd be surprised how many don't.", 1);
            Say("Now go out for a bit. Being home won't stop anybody, but there's nothing on a tape you watched happen.");
        }

        /// <summary>Their own house got them. It's back to the builder, and he says why.</summary>
        public void NotProved()
        {
            if (!HasNote) return;
            const string line = "Your own house got you. Leave yourself a way through, and prove it again.";
            Interrupt(line);
            _said.Remove(line);
        }

        // Going out, and coming home

        const string Unfinished = "Your house isn't finished. Go home. The note's still on the fridge.";
        const string BeenRobbed = "Word is somebody was just in your house. Go home and look at your tape. It's on the TV.";

        public void Outside(Vector3 at, Vector3 doorstep, float dt)
        {
            if (At == Stage.Build) Say(Unfinished, 1.5f);
            if (At == Stage.Tape) Say(BeenRobbed, 1.5f); // for whoever quit before going home to it
            if (At != Stage.Out) return;
            Say("Take the van around the block. See what the neighbors have got.");
            _away += dt;
            if (_away < LongEnough && (at - doorstep).magnitude < FarEnough) return;
            MoveOn(Stage.Tape);
            Interrupt(BeenRobbed);
        }

        public bool HasTape => At == Stage.Tape;

        /// <summary>The same house gets the same visit, so it's worked out when somebody asks.</summary>
        public Amateur WhoCame(HouseLayout house, float hour) => _amateur ??= Amateur.Rob(house, (hour + 23.5f) % 24); // a while ago

        public void BackHome(HouseLayout house)
        {
            if (At != Stage.Tape) return;
            if (house.Loot.Any(l => Appliance.Of(l.Id) is { IsTv: true })) Say("The TV. Play your tapes.", 1.5f);
            else AfterTape("There'd be a tape of it, if you still had a TV.");
        }

        public void Watched()
        {
            if (At != Stage.Tape) return;
            _home?.Reached("tape");
            AfterTape(_amateur?.Caught == true ? "Your house got one. He never looks where he's going, though. The next one will."
                : _amateur != null && TrapLog.Read(_amateur.Job.Log).Any(t => t.Hit) ? "You flattened him, and he still walked out. Put something worse right after it."
                : _amateur?.GotThere == true ? "He lost his nerve, so you got lucky. He walked right up to it. Put something in his way."
                : "He couldn't even get to it. The next one will have better tools.");
        }

        // Selling what they took on the first job (Issue 53)

        const string InTheVan = "Now, your first job. It's still in the van. Drive it to the storage lot, past the west end, and unload it from the back.";
        const string InTheUnit = "It's in your unit. Open it up. There's a phone in there. Call me, and I'll buy the lot.";

        static readonly string[] Haul = StandIns.FirstJob().Loot.Select(l => l.Id).Distinct().ToArray();

        int _goods, _cash;

        int InVan => Haul.Sum(id => _home.Purse.Van.TryGetValue(id, out int count) ? count : 0);
        int InUnit => Haul.Sum(id => _home.Purse.Stored(id));

        void AfterTape(string line)
        {
            if (_home?.Purse == null || InVan + InUnit == 0)
            {
                Finish(line);
                return;
            }
            MoveOn(Stage.Sell);
            Interrupt(line);
        }

        /// <summary>Every frame out on the street, unless they're looking at something. He says what's next, and it's over once he's bought any of it.</summary>
        public void Selling()
        {
            if (At != Stage.Sell || _home?.Purse == null) return;
            int goods = InVan + InUnit, cash = _home.Purse.Cash;
            bool sold = goods < _goods && cash > _cash;
            (_goods, _cash) = (goods, cash);
            if (sold)
            {
                _home.Reached("sale");
                Finish("See? You take it, and I buy it. That's the whole business.",
                    "I sell tools, too. The hardware store's cheaper, if it's open.", "Get a ski mask before you do another one, or they'll see your face.");
            }
            else if (goods == 0) Finish("Nothing left to sell? Then go and get something."); // it's gone some other way
            else Say(InVan > 0 ? InTheVan : InTheUnit, 1);
        }

        /// <summary>They've gone and robbed somebody instead, so they know what they're doing.</summary>
        public void WentToWork()
        {
            if (At == Stage.Sell) MoveOn(Stage.Done);
        }

        void Finish(string line, params string[] more)
        {
            FirstPick.Begin(_home);
            MoveOn(Stage.Done);
            Interrupt(line);
            foreach (string next in more) Say(next);
            Say("That's all there is to it. Everybody on this street has something. When you've got it, take it to your unit and call me.");
        }
    }
}
