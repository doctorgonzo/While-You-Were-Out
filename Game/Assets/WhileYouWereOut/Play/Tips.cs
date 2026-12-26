using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// After the first night, the man on the phone keeps teaching: one line, the first time something new happens, and never
    /// again. Nothing stops for it. It looks and sounds the way the first night does. (The tutorial, for 0.8)
    /// </summary>
    public sealed class Tips
    {
        readonly string _id;
        readonly Queue<string> _toSay = new Queue<string>();
        string _line;
        float _lineLeft, _gap;

        public Tips(OnlineHouse home) => _id = home?.Id ?? "offline";

        /// <summary>Says this the first time it comes up for this player, ever.</summary>
        public void Once(string key, string line)
        {
            string saved = $"Tip.{_id}.{key}";
            if (PlayerPrefs.GetInt(saved, 0) == 1) return;
            PlayerPrefs.SetInt(saved, 1);
            PlayerPrefs.Save();
            _toSay.Enqueue(line);
        }

        bool HasSaid(string key) => PlayerPrefs.GetInt($"Tip.{_id}.{key}", 0) == 1;

        /// <summary>They got out of their own house, and it's open to burglars.</summary>
        public void Proved() => Once("test", "It's live. Want to know if it stops anybody? Press Test it, and rob it yourself.");

        public void Talk(float dt)
        {
            if (_line != null)
            {
                if ((_lineLeft -= dt) <= 0) (_line, _gap) = (null, 0);
                return;
            }
            if (_toSay.Count == 0 || (_gap += dt) < Gap) return;
            _line = _toSay.Dequeue();
            _lineLeft = 2.2f + _line.Length * 0.052f;
            Sounds.PlayFlat("fence_mumble_0" + Random.Range(1, 4));
        }

        const float Gap = 0.3f;

        public void Draw(float w, Rect? room = null)
        {
            if (_line != null) FirstNight.DrawLine(w, _line, Mathf.Clamp01(_lineLeft * 3), room);
        }

        // What there is to say, and when

        /// <summary>Out on the street, after the first night.</summary>
        public void OnStreet(bool marked, bool loner)
        {
            Once("street", "Everybody out here does what you do. Lights on, car out front: somebody's home. Not that it stops anyone.");
            if (marked) Once("even", "See the red X? Somebody robbed you without a mask, and that's where they live. Rob them back, and you get half again.");
            if (loner) Once("crew", "Still working alone? There's a board at the storage place, for finding a crew.");
        }

        int _loaded, _stored;

        /// <summary>The first sale: out of the van, into the unit, and then a call. Every frame, out on the street. (Issue 53)</summary>
        public void Selling(Purse purse)
        {
            int loaded = purse.InVan, stored = purse.Storage.Values.Sum();
            if (loaded > 0) Once("sale.van", "What you took is no good to us in the van. Drive it to the storage lot, past the west end.");
            // Emptied into the unit, and not by the police.
            else if (_loaded > 0 && stored > _stored) Once("sale.call", "It's in your unit. There's a phone in there. Call me, and I'll take it off your hands.");
            (_loaded, _stored) = (loaded, stored);
        }

        /// <summary>Every frame of somebody else's house, or your own with somebody in it.</summary>
        public void OnJob(BreakIn job)
        {
            if (job.Proving || job.Over) return;
            if (job.Living) return;
            Once("job", "Locked? Picks or a sledgehammer. Or put your crowbar through a window.");
            if (job.Spotted) Once("seen", "Somebody saw you. Cameras, neighbors, whoever. A mask helps, next time.");
            if (job.AlarmAt >= 0 && !job.HasCalled) Once("alarm", "That beeping's the alarm panel. When it stops, they've called the police.");
            if (job.PoliceHere) Once("police", "Police. Break their line of sight and lose them, then get off the property.");
            if (job.Chasing) Once("chase", "They're on you. Run, round the back if you can. They don't do backyards.");
            if (job.Robbers.Count(r => !r.Left) > 1) Once("rival", "You're not alone in there. Whoever grabs it first keeps it.");
            if (job.OtherIn) Once("owner", "Somebody's home. Keep your head down, or go.");
        }

        // Losses: the first time each happens, what it cost them and what to do about it, since that's when people give up.

        /// <summary>They died in somebody else's house, and they've had the bill.</summary>
        public void Died() => Once("lost.died", $"Dying costs you a tenth of your cash, and ${Shop.ImpoundFee:n0} to get the van back. Anything in it's gone, so sell what you've got before the next job.");

        /// <summary>In a cell, with the clock going.</summary>
        public void InCell(bool first) => Once("lost.jail", (first ? "First one's cheap. " : "") + $"The next one costs more, until you've kept clean for {Shop.RecordFades} days. They've got your tools too, in the evidence room, for a day.");

        /// <summary>In one of the cells with a poster.</summary>
        public void Poster() => Once("jail.poster", "Psst. Look behind the poster. Then find the laundry, and stay out of sight.");

        /// <summary>In the one out in the yard, on their own.</summary>
        public void Solitary() => Once("jail.solitary", "Psst. Somebody's dug here before you. Stop when you hear footsteps.");

        /// <summary>There's a price on their head.</summary>
        public void Wanted() => Once("lost.bounty", "There's a price on your head now. Die or get arrested, and it comes out of your cash. Keep robbing people, and it goes up.");

        /// <summary>Watching a tape where some of what was taken came back.</summary>
        public void Insured() => Once("lost.insured", $"See what came back? New players are insured for {Shop.InsuredDays} days. After that, whatever they take is gone, so get your traps in now.");

        // Nudges: at home, he points out what you've got and aren't using. One at a time, each once. (0.8)

        const int LotsAtHome = 3000; // in the vault and not insured, before he brings up the bank
        const float BetweenNudges = 120; // seconds
        float _home, _nextNudge;

        public void AtHome(OnlineHouse home, float dt)
        {
            if (home == null || (_home += dt) < 4 || IsTalking) return;
            _home = 3; // once a second's plenty
            var (purse, house) = (home.Purse, home.House);
            int nice = NiceThings.Value(house);
            if (home.BeenRobbed && !HasSaid("lost.robbed"))
                Once("lost.robbed", "You've been robbed, and what they took is gone. Check your tapes for who it was, then put the good stuff further in, behind something nasty.");
            else if (Time.unscaledTime < _nextNudge) return; // or he'd go through all of them in a row
            else if (home.VaultAtRisk >= LotsAtHome && !HasSaid("nudge.bank"))
                Once("nudge.bank", $"That's a lot of cash to keep in the house. Anybody who gets to your vault takes all of it. The bank keeps {Shop.BankFeePercent}%, but nobody can rob it. Press Money while you're building.");
            else if (purse.Belt.Count + purse.Bench.Count == 0 && purse.Cash >= 100 && !HasSaid("nudge.tools"))
                Once("nudge.tools", "All you've got is a crowbar. The hardware store's got picks, bricks, and masks.");
            else if (purse.Cash >= 3000 && nice < purse.Cash / 2 && !HasSaid("nudge.spend"))
                Once("nudge.spend", "Cash just sits there. Nice things in the house pay you every real day nobody robs you.");
            else if (!house.Cameras.Any(c => c.Smashable) && !HasSaid("nudge.camera"))
                Once("nudge.camera", "No camera? Then you'll never know who it was.");
            else if (house.Pits.Count + house.ElectricFloors.Count + house.Trapdoors.Count + house.Hangings.Count == 0 && !HasSaid("nudge.traps"))
                Once("nudge.traps", "Nothing in there to stop anybody. Put a trap between the door and the good stuff.");
            else if (home.BeenRobbed && !HasSaid("nudge.test"))
                Once("nudge.test", "Somebody got in here. Next time you're building, press Test it, and rob the place yourself. You'll see what they saw.");
            else if (Toolbelt.Count(purse.Belt, Toolbelt.SkiMask) + Toolbelt.Count(purse.Bench, Toolbelt.SkiMask) == 0 && purse.Cash >= 100 && !HasSaid("nudge.mask"))
                Once("nudge.mask", "Get a ski mask. Without one, whoever you rob sees your face, and they can come for you.");
            else if (PlayerPrefs.GetInt("Tips.HadBestBits", 0) == 1 && PlayerPrefs.GetInt("Tips.SavedVideo", 0) == 0 && !HasSaid("nudge.video"))
                Once("nudge.video", "You never saved that tape. Best bits does it for you. People love watching somebody fall in a hole.");
            else if (purse.Cash < 200 && home.ShiftsLeft > 0 && !HasSaid("nudge.work"))
                Once("nudge.work", "Broke? There's a day job. It's honest, and it's boring, and it pays.");
            if (IsTalking) _nextNudge = Time.unscaledTime + BetweenNudges;
        }

        public void LeftHome() => _home = 0;

        /// <summary>Watching a tape with something good on it.</summary>
        public void OnTape(bool bestBits)
        {
            if (!bestBits || PlayerPrefs.GetInt("Tips.SavedVideo", 0) == 1) return;
            PlayerPrefs.SetInt("Tips.HadBestBits", 1);
            Once("bestbits", "That's a keeper. Hit Best bits and save it. Show your friends.");
        }

        public bool IsTalking => _line != null || _toSay.Count > 0;
    }
}
